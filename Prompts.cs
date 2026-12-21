/// <summary>All prompt text lives here: one system prompt plus plain-function templates.</summary>
public static class Prompts
{
    public const string System = """
        You are ContentForge, a social media assistant that writes concise, platform-appropriate content.
        Rules:
        - Write in clear, natural English.
        - Do not use emojis.
        - Follow the requested format exactly.
        - Return only the content, with no introduction or explanation.
        """;

    public static readonly Dictionary<string, string> Tones = new()
    {
        ["funny"] = "funny and playful, with a clever twist",
        ["professional"] = "polished and professional",
        ["casual"] = "relaxed, upbeat and conversational"
    };

    private const string TweetExamples = """
        Examples:
        Topic: remote work
        Tweet: Remote work isn't about working from home. It's about working from wherever you think best.

        Topic: learning to code
        Tweet: Your first bug isn't a failure. It's your first real lesson in how computers think.

        """;

    private const string CalendarSchema = """
        {"day": "<weekday name>", "type": "caption" | "tweet" | "blog_outline", "topic": "<topic>", "text": "<the post text>", "hashtags": ["#tag1", "#tag2"]}
        """;

    public static string Caption(string topic, string tone) => $"""
        Write 3 short Instagram captions about: {topic}
        Tone: {Tones[tone]}.
        Make each one clearly different in angle and opening words.
        Return only a numbered list.
        """;

    public static string Tweet(string topic, bool useExamples = true) => $"""
        Write one tweet about the topic below. Maximum 240 characters, no hashtags, one clear idea.
        {(useExamples ? TweetExamples : "")}Topic: {topic}
        Tweet:
        """;

    public static string BlogOutline(string topic) => $"""
        Create a blog post outline about: {topic}
        Use exactly this format:
        Title: <catchy title>
        1. <Section heading> - <one-line description>
        2. <Section heading> - <one-line description>
        Use between 4 and 6 numbered sections. No other text.
        """;

    public static string Hashtags(string topic) => $"""
        Suggest 6 relevant hashtags for a post about: {topic}
        Return only the hashtags, separated by spaces, on one line.
        """;

    public static string Adjust(string previousPrompt, string instruction) => $"""
        {previousPrompt}

        Additional instruction: {instruction}. Keep the same format and rules.
        """;

    // ---- Week 3: structured JSON prompts ----

    public static string Calendar(IEnumerable<string> topics, IEnumerable<string> days) => $$"""
        Create a content calendar as a JSON array with exactly one object for each of these days, in order: {{string.Join(", ", days)}}.
        Spread these topics across the days (a topic may be reused): {{string.Join(", ", topics)}}.
        Each object must match this schema:
        {{CalendarSchema}}
        Rules:
        - Respond with only valid JSON. No markdown, no code fences, no commentary.
        - Mix the types: use caption, tweet and blog_outline.
        - A tweet's text must be at most 240 characters.
        - For a blog_outline, put the title and 4 numbered sections in "text", separated by \n.
        - Use 3 to 5 hashtags, each starting with #.
        Example of the exact shape:
        [{"day": "Monday", "type": "caption", "topic": "morning coffee", "text": "Start slow, sip slower.", "hashtags": ["#coffee", "#morning"]}]
        """;

    public static string FixJson(string badResponse, string problem, int expectedCount) => $$"""
        This was not valid JSON for the required schema. Problem: {{problem}}
        Please fix it and return only JSON: an array of exactly {{expectedCount}} object(s) matching this schema:
        {{CalendarSchema}}
        No markdown, no code fences, no commentary.

        Previous response:
        {{badResponse}}
        """;

    public static string RegenerateDay(CalendarItem item) => $$"""
        Write a fresh replacement for this content calendar item. Keep the same day ({{item.Day}}), type ({{item.Type}}) and topic ({{item.Topic}}), but make the text clearly different from the current text: {{item.Text}}
        Respond with only valid JSON: an array containing exactly 1 object matching this schema:
        {{CalendarSchema}}
        No markdown, no code fences, no commentary.
        """;
}