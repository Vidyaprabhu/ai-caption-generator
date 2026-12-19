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
var history = ContentHistory.Load(historyPath);
var useExamples = true;
string? lastType = null, lastTopic = null, lastPrompt = null;

Console.WriteLine($"ContentForge ({history.Entries.Count} past items loaded)");

while (true)
{
    Console.WriteLine("\n1) Caption  2) Tweet  3) Blog outline  4) View history  5) Regenerate  6) Toggle tweet examples  7) Quit");
    Console.Write("Choose: ");
    var choice = Console.ReadLine()?.Trim().ToLowerInvariant();
    if (choice is null or "7" or "quit") break;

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
            default:
                Console.WriteLine("Please choose a number from 1 to 7.");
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

static string FriendlyError(Exception ex)
{
    if (ex is InvalidOperationException) return ex.Message;
    if (ex.Message.Contains("API key", StringComparison.OrdinalIgnoreCase))
        return "Your API key was rejected. Check GEMINI_API_KEY in .env.";
    if (ex.Message.Contains("quota", StringComparison.OrdinalIgnoreCase))
        return "Rate limit reached. Wait a minute and try again.";
    return "Request failed. Check your internet connection and model name, then try again.";
}