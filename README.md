# AI Caption Generator (.NET)

A console app that writes 3 social media captions for a topic, in a funny, professional or casual tone, using the Gemini API.

## Get a key
Create one at [Google AI Studio](https://aistudio.google.com/app/apikey). The free tier is rate-limited.

## Run (.NET 10 SDK)
    dotnet restore
    cp .env.example .env     # Windows: copy .env.example .env
    # edit .env and paste your key
    dotnet run

Type `quit` to exit. Never commit `.env`.
