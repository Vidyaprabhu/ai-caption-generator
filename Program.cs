using DotNetEnv;
using Google.GenAI;
using Google.GenAI.Types;
using Environment = System.Environment;

Env.TraversePath().Load();

var apiKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY")?.Trim();
if (string.IsNullOrEmpty(apiKey))
{
    Console.WriteLine("No API key found. Add GEMINI_API_KEY=your_key to a .env file.");
    return;
}

var model = Environment.GetEnvironmentVariable("GEMINI_MODEL") ?? "gemini-3.5-flash-lite";
var client = new Client(apiKey: apiKey);
var config = new GenerateContentConfig
{
    SystemInstruction = new Content { Parts = new List<Part> { new Part { Text = Prompts.System } } }
};

var historyPath = Path.Combine(Directory.GetCurrentDirectory(), "history.json");
var calendarPath = Path.Combine(Directory.GetCurrentDirectory(), "calendar.json");
var history = ContentHistory.Load(historyPath);
var calendar = CalendarService.Load(calendarPath);
var useExamples = true;
string? lastType = null, lastTopic = null, lastPrompt = null;

Console.WriteLine($"ContentForge ({history.Entries.Count} history items, {calendar.Count} calendar items loaded)");

while (true)
{
    Console.WriteLine("\n1) Caption  2) Tweet  3) Blog outline  4) View history  5) Regenerate  6) Toggle tweet examples");
    Console.WriteLine("7) Generate calendar  8) View calendar  9) Regenerate one day  10) Test malformed JSON  11) Quit");
    Console.Write("Choose: ");
    var choice = Console.ReadLine()?.Trim().ToLowerInvariant();
    if (choice is null or "11" or "quit") break;

    try
    {
        switch (choice)
        {
            case "1":
                {
                    var topic = AskTopic();
                    if (topic is null) break;
                    var tone = AskTone();
                    await RunAsync("Caption", topic, Prompts.Caption(topic, tone), addHashtags: true);
                    break;
                }
            case "2":
                {
                    var topic = AskTopic();
                    if (topic is null) break;
                    await RunAsync("Tweet", topic, Prompts.Tweet(topic, useExamples));
                    break;
                }
            case "3":
                {
                    var topic = AskTopic();
                    if (topic is null) break;
                    await RunAsync("Blog outline", topic, Prompts.BlogOutline(topic));
                    break;
                }
            case "4":
                ShowHistory();
                break;
            case "5":
                {
                    if (lastPrompt is null)
                    {
                        Console.WriteLine("Nothing to regenerate yet. Generate something first.");
                        break;
                    }
                    Console.Write("Adjustment [make it shorter]: ");
                    var instruction = Console.ReadLine()?.Trim();
                    if (string.IsNullOrEmpty(instruction)) instruction = "make it shorter";
                    await RunAsync(lastType!, lastTopic!, Prompts.Adjust(lastPrompt, instruction),
                        addHashtags: lastType == "Caption", note: " (adjusted)");
                    break;
                }
            case "6":
                useExamples = !useExamples;
                Console.WriteLine($"Tweet few-shot examples are now {(useExamples ? "ON" : "OFF")}.");
                break;
            case "7":
                {
                    Console.Write("Topics (comma separated): ");
                    var topics = (Console.ReadLine() ?? "")
                        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    if (topics.Length == 0)
                    {
                        Console.WriteLine("Please type at least one topic.");
                        break;
                    }
                    Console.Write("Number of days (1-7) [7]: ");
                    var dayCount = int.TryParse(Console.ReadLine(), out var n) && n is >= 1 and <= 7 ? n : 7;
                    var days = CalendarService.Days.Take(dayCount).ToList();

                    Console.WriteLine("Generating calendar...");
                    calendar = await GetValidatedItemsAsync(Prompts.Calendar(topics, days), days.Count);
                    CalendarService.Save(calendar, calendarPath);
                    Console.WriteLine("Saved to calendar.json");
                    PrintCalendar(calendar);
                    break;
                }
            case "8":
                calendar = CalendarService.Load(calendarPath);
                PrintCalendar(calendar);
                break;
            case "9":
                {
                    if (calendar.Count == 0)
                    {
                        Console.WriteLine("No calendar yet. Choose 7 to generate one.");
                        break;
                    }
                    Console.Write("Day to regenerate (e.g. Tuesday): ");
                    var dayInput = Console.ReadLine()?.Trim() ?? "";
                    var index = calendar.FindIndex(i => i.Day.Equals(dayInput, StringComparison.OrdinalIgnoreCase));
                    if (index < 0)
                    {
                        Console.WriteLine("No calendar item for that day.");
                        break;
                    }
                    var updated = await GetValidatedItemsAsync(Prompts.RegenerateDay(calendar[index]), 1);
                    calendar[index] = updated[0] with { Day = calendar[index].Day };
                    CalendarService.Save(calendar, calendarPath);
                    PrintCalendar(calendar);
                    break;
                }
            case "10":
                {
                    // Deliberately broken first response: the retry logic should ask the model to fix it.
                    const string broken = "Sure! Here is your calendar: [{\"day\": \"Monday\", \"type\": \"caption\", \"topic\": \"test\" ";
                    Console.WriteLine("Feeding malformed JSON into the validator...");
                    var fixedItems = await GetValidatedItemsAsync("", 1, broken);
                    PrintCalendar(fixedItems);
                    break;
                }
            default:
                Console.WriteLine("Please choose a number from 1 to 11.");
                break;
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine(FriendlyError(ex));
    }
}

history.Save(historyPath);
Console.WriteLine("History saved. Goodbye!");

string? AskTopic()
{
    Console.Write("Topic: ");
    var topic = Console.ReadLine()?.Trim();
    if (string.IsNullOrEmpty(topic))
    {
        Console.WriteLine("Please type a topic first.");
        return null;
    }
    return topic;
}

string AskTone()
{
    Console.Write("Tone (funny/professional/casual) [casual]: ");
    var tone = Console.ReadLine()?.Trim().ToLowerInvariant() ?? "";
    if (Prompts.Tones.ContainsKey(tone)) return tone;
    if (tone.Length > 0) Console.WriteLine("Unknown tone, using casual.");
    return "casual";
}

async Task<string> GenerateAsync(string prompt)
{
    var response = await client.Models.GenerateContentAsync(model: model, contents: prompt, config: config);
    var parts = response.Candidates?.FirstOrDefault()?.Content?.Parts;
    var text = string.Concat(parts?.Select(p => p.Text) ?? []).Trim();
    if (text.Length == 0) throw new InvalidOperationException("The model returned no text. Try another topic.");
    return text;
}

// Asks the model for JSON, validates it, and retries up to 2 times with a "please fix it" prompt.
async Task<List<CalendarItem>> GetValidatedItemsAsync(string prompt, int expectedCount, string? firstResponse = null)
{
    const int maxRetries = 2;
    var response = firstResponse ?? await GenerateAsync(prompt);

    for (var attempt = 0; ; attempt++)
    {
        try
        {
            var items = CalendarService.ParseAndValidate(response);
            if (items.Count != expectedCount)
                throw new CalendarFormatException($"Expected {expectedCount} item(s) but got {items.Count}.");

            Console.WriteLine(attempt == 0
                ? "Parsed successfully on the first attempt."
                : $"Parsed successfully after {attempt} retry attempt(s).");
            return items;
        }
        catch (CalendarFormatException ex)
        {
            Console.WriteLine($"Attempt {attempt + 1} failed: {ex.Message}");
            if (attempt >= maxRetries)
                throw new CalendarFormatException("Could not get valid JSON after 2 retries. Please try again.");

            Console.WriteLine("Asking the model to fix it...");
            response = await GenerateAsync(Prompts.FixJson(response, ex.Message, expectedCount));
        }
    }
}

async Task RunAsync(string type, string topic, string prompt, bool addHashtags = false, string note = "")
{
    var output = await GenerateAsync(prompt);
    if (addHashtags) output += "\n\n" + await GenerateAsync(Prompts.Hashtags(topic));

    lastType = type;
    lastTopic = topic;
    lastPrompt = prompt;
    history.Add(type + note, topic, output);
    history.Save(historyPath);
    Console.WriteLine("\n" + output);
}

void ShowHistory()
{
    if (history.Entries.Count == 0)
    {
        Console.WriteLine("No history yet.");
        return;
    }
    var recent = history.Entries.TakeLast(5).ToList();
    Console.WriteLine($"\nShowing last {recent.Count} of {history.Entries.Count}:");
    foreach (var e in recent)
    {
        Console.WriteLine($"\n[{e.Timestamp:yyyy-MM-dd HH:mm}] {e.Type} - {e.Topic}");
        Console.WriteLine(e.Output);
    }
}

void PrintCalendar(List<CalendarItem> items)
{
    if (items.Count == 0)
    {
        Console.WriteLine("No calendar yet. Choose 7 to generate one.");
        return;
    }
    Console.WriteLine();
    Console.WriteLine($"{"Day".PadRight(9)} {"Type".PadRight(12)} {"Topic".PadRight(14)} {"Text".PadRight(40)} Hashtags");
    Console.WriteLine(new string('-', 105));
    foreach (var i in items)
        Console.WriteLine($"{Fit(i.Day, 9)} {Fit(i.Type, 12)} {Fit(i.Topic, 14)} {Fit(i.Text, 40)} {string.Join(" ", i.Hashtags)}");
}

static string Fit(string s, int width)
{
    s = s.Replace("\r", " ").Replace("\n", " ");
    return (s.Length > width ? s[..(width - 3)] + "..." : s).PadRight(width);
}

static string FriendlyError(Exception ex)
{
    if (ex is InvalidOperationException or CalendarFormatException) return ex.Message;
    if (ex.Message.Contains("API key", StringComparison.OrdinalIgnoreCase))
        return "Your API key was rejected. Check GEMINI_API_KEY in .env.";
    if (ex.Message.Contains("quota", StringComparison.OrdinalIgnoreCase))
        return "Rate limit reached. Wait a minute and try again.";
    return "Request failed. Check your internet connection and model name, then try again.";
}