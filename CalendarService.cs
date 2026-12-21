using System.Text.Json;
using System.Text.Json.Serialization;

public record CalendarItem(
    [property: JsonPropertyName("day")] string Day,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("topic")] string Topic,
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("hashtags")] List<string> Hashtags);

public class CalendarFormatException(string message) : Exception(message);

public static class CalendarService
{
    public static readonly string[] RequiredKeys = ["day", "type", "topic", "text", "hashtags"];
    public static readonly string[] Days =
        ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];

    /// <summary>Parses model output into items, or throws CalendarFormatException with a clear reason.</summary>
    public static List<CalendarItem> ParseAndValidate(string responseText)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(StripFences(responseText));
        }
        catch (JsonException ex)
        {
            throw new CalendarFormatException($"Not valid JSON: {ex.Message}");
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                throw new CalendarFormatException("Expected a JSON array at the top level.");

            var items = new List<CalendarItem>();
            var index = 0;
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                index++;
                if (el.ValueKind != JsonValueKind.Object)
                    throw new CalendarFormatException($"Item {index} is not a JSON object.");

                foreach (var key in RequiredKeys)
                    if (!el.TryGetProperty(key, out _))
                        throw new CalendarFormatException($"Item {index} is missing the key '{key}'.");

                string Str(string key)
                {
                    var value = el.GetProperty(key);
                    if (value.ValueKind != JsonValueKind.String)
                        throw new CalendarFormatException($"Item {index}: '{key}' must be a string.");
                    return value.GetString()!;
                }

                var tags = el.GetProperty("hashtags");
                if (tags.ValueKind != JsonValueKind.Array ||
                    tags.EnumerateArray().Any(t => t.ValueKind != JsonValueKind.String))
                    throw new CalendarFormatException($"Item {index}: 'hashtags' must be an array of strings.");

                items.Add(new CalendarItem(
                    Str("day"), Str("type"), Str("topic"), Str("text"),
                    tags.EnumerateArray().Select(t => t.GetString()!).ToList()));
            }

            if (items.Count == 0) throw new CalendarFormatException("The JSON array is empty.");
            return items;
        }
    }

    /// <summary>Removes ```json ... ``` fences that models often wrap around JSON.</summary>
    public static string StripFences(string raw)
    {
        var text = raw.Trim();
        if (text.StartsWith("```"))
        {
            var firstNewline = text.IndexOf('\n');
            if (firstNewline >= 0) text = text[(firstNewline + 1)..];
            var lastFence = text.LastIndexOf("```");
            if (lastFence >= 0) text = text[..lastFence];
        }
        return text.Trim();
    }

    public static void Save(List<CalendarItem> items, string path) =>
        File.WriteAllText(path, JsonSerializer.Serialize(items, new JsonSerializerOptions { WriteIndented = true }));

    public static List<CalendarItem> Load(string path)
    {
        if (!File.Exists(path)) return new List<CalendarItem>();
        try
        {
            return ParseAndValidate(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is CalendarFormatException or IOException)
        {
            Console.WriteLine($"Could not read calendar.json: {ex.Message}");
            return new List<CalendarItem>();
        }
    }
}