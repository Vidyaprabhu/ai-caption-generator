# ContentForge Streamlit UI

A web UI for planning, editing and exporting a social media content calendar with the Gemini API. It reuses the logic from the C# console app (prompt templates, JSON schema, validation and retry) and adds guardrails and an evaluation script.

## Setup (Python 3.10+)
    python -m venv .venv
    .venv\Scripts\activate          # Mac/Linux: source .venv/bin/activate
    pip install -r requirements.txt

Create a `.env` file in this folder (or the repo root) with your key from [Google AI Studio](https://aistudio.google.com/app/apikey):

    GEMINI_API_KEY=your_key_here

## Run
    streamlit run app.py

1. Enter comma-separated topics and choose the number of days, then click **Generate calendar**.
2. Edit any cell in the table. Hashtags are space-separated.
3. Click **Regenerate Mon / Tue / ...** to redo a single day.
4. **Save to calendar.json**, or download as JSON or text.
5. Optional: add a **brand voice** in the sidebar, then use the comparison section to see tweets with and without it.

## Guardrails
- **Before generation:** topics are checked against a banned-word list. A match blocks generation with a clear message.
- **After generation:** every post and its hashtags are scanned. If a banned word appears, the calendar is regenerated once with those words listed as off-limits. Anything still flagged is shown as a warning. Edited text is scanned too.
- Matching is whole-word and case-insensitive. The list is in `contentforge.py`.

## Evaluation
    python evaluate.py

Runs the cases in `eval_prompts.json` and checks: valid JSON with all keys, correct number of days, valid post types, no banned words, tweets within 280 characters, and that unsafe topics are blocked. It prints a pass/fail summary and how often the first response was valid JSON.

### Weak spot found and fixed
The first run flagged the topic "how to kill procrastination": the word-list guardrail blocked a harmless phrase. Fix: `ALLOWED_PHRASES` in `contentforge.py` lists harmless phrases that are ignored by the scan.

## Known limitations
- A banned-word list is simple and explainable, but it has false positives, misses misspellings and synonyms, and is not real moderation.
- The table edits one line per cell, so multi-line blog outlines show on one line.
- Free-tier API limits can slow or fail large evaluation runs.
- No user accounts: the calendar is stored in one local `calendar.json`.
