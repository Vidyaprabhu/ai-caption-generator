using System;
using System.Collections.Generic;
using System.Text;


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

        // Few-shot examples: short, and formatted exactly like the output we want.
        private const string TweetExamples = """
        Examples:
        Topic: remote work
        Tweet: Remote work isn't about working from home. It's about working from wherever you think best.

        Topic: learning to code
        Tweet: Your first bug isn't a failure. It's your first real lesson in how computers think.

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
    }
