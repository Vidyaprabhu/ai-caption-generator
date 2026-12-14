using DotNetEnv;
using Google.GenAI;

Env.TraversePath().Load();

var apiKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY")?.Trim();
if (string.IsNullOrEmpty(apiKey))
{
    Console.WriteLine("No API key found. Add GEMINI_API_KEY=your_key to a .env file.");
    return;
}

var model = Environment.GetEnvironmentVariable("GEMINI_MODEL") ?? "gemini-3.5-flash-lite";
var tones = new Dictionary<string, string>
{
    ["funny"] = "funny and playful, with a clever twist",
    ["professional"] = "polished and professional",
    ["casual"] = "relaxed, upbeat and conversational"
};
var client = new Client(apiKey: apiKey);

Console.WriteLine("Caption generator (type 'quit' to exit)");

while (true)
{
    Console.Write("\nTopic: ");
    var topic = Console.ReadLine()?.Trim();
    if (topic is null || topic.Equals("quit", StringComparison.OrdinalIgnoreCase)) break;
    if (topic.Length == 0)
    {
        Console.WriteLine("Please type a topic first.");
        continue;
    }

    Console.Write("Tone (funny/professional/casual) [casual]: ");
    var tone = Console.ReadLine()?.Trim().ToLowerInvariant();
    if (tone is null or "quit") break;
    if (!tones.ContainsKey(tone))
    {
        if (tone.Length > 0) Console.WriteLine("Unknown tone, using casual.");
        tone = "casual";
    }

    try
    {
        Console.WriteLine("\n" + await GenerateCaptionAsync(topic, tone));
    }
    catch (Exception ex)
    {
        Console.WriteLine(FriendlyError(ex));
    }
}

Console.WriteLine("Goodbye!");

async Task<string> GenerateCaptionAsync(string topic, string tone)
{
    var prompt = $"""
        Write 3 short Instagram captions about: {topic}
        Tone: {tones[tone]}.
        Make each one clearly different in angle and opening words.
        Return only a numbered list. Do not use emojis.
        """;

    var response = await client.Models.GenerateContentAsync(model: model, contents: prompt);
    var parts = response.Candidates?.FirstOrDefault()?.Content?.Parts;
    var text = string.Concat(parts?.Select(p => p.Text) ?? []).Trim();
    return text.Length > 0 ? text : "The model returned no text. Try another topic.";
}

static string FriendlyError(Exception ex)
{
    if (ex.Message.Contains("API key", StringComparison.OrdinalIgnoreCase))
        return "Your API key was rejected. Check GEMINI_API_KEY in .env.";
    if (ex.Message.Contains("quota", StringComparison.OrdinalIgnoreCase))
        return "Rate limit reached. Wait a minute and try again.";
    return "Request failed. Check your internet connection and model name, then try again.";
}
