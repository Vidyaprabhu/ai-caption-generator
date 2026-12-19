# ContentForge (.NET)

A console app that generates social media content with the Gemini API: Instagram captions (with hashtags), tweets and blog outlines. It uses a fixed system prompt, reusable prompt templates, few-shot examples for tweets, and a saved history.

## Get a key
Create one at [Google AI Studio](https://aistudio.google.com/app/apikey). The free tier is rate-limited.

## Run (.NET 10 SDK)
    dotnet restore
    cp .env.example .env     # Windows: copy .env.example .env
    # edit .env and paste your key
    dotnet run

## Menu
1. Caption (choose a tone; hashtags are added automatically)
2. Tweet (uses few-shot examples)
3. Blog outline (title plus 4-6 sections)
4. View history (last 5 items)
5. Regenerate the last request with an adjustment, such as "make it shorter"
6. Toggle tweet few-shot examples on or off, to compare output
7. Quit (history is saved to `history.json` and loaded on the next start)

## Files
- `Prompts.cs`: system prompt and templates
- `ContentHistory.cs`: in-memory history, saved to JSON
- `Program.cs`: menu and API calls

Never commit `.env`. `history.json` is git-ignored.