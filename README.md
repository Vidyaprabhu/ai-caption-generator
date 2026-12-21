# ContentForge (.NET)

A console app that generates social media content with the Gemini API: captions (with hashtags), tweets, blog outlines, and a structured weekly content calendar in JSON.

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
3. Blog outline
4. View history (last 5 items)
5. Regenerate the last request with an adjustment
6. Toggle tweet few-shot examples on or off
7. Generate calendar: one JSON item per day, saved to `calendar.json`
8. View calendar as a table
9. Regenerate one day, leaving the rest unchanged
10. Test malformed JSON: shows the retry logic repairing a broken response
11. Quit

## How the JSON calendar works
Each item has the keys `day`, `type`, `topic`, `text` and `hashtags`. The prompt asks for only valid JSON and includes an example of the exact shape. `CalendarService.ParseAndValidate` strips code fences, parses the JSON and checks every key. If that fails, the app sends the bad response back to the model and asks it to fix it, up to 2 retries.

## Files
- `Prompts.cs`: system prompt and templates
- `CalendarService.cs`: item model, parsing, validation, save and load
- `ContentHistory.cs`: in-memory history saved to JSON
- `Program.cs`: menu and API calls

Never commit `.env`. `history.json` is git-ignored.