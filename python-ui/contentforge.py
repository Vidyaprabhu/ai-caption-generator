"""Core logic for ContentForge: prompts, Gemini calls, JSON validation, retries and guardrails."""
import json
import os
import re

from dotenv import load_dotenv
from google import genai
from google.genai import types

load_dotenv()

MODEL = os.getenv("GEMINI_MODEL", "gemini-3.5-flash-lite")
DAYS = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"]
REQUIRED_KEYS = ["day", "type", "topic", "text", "hashtags"]
VALID_TYPES = ["caption", "tweet", "blog_outline"]
TWEET_PROMPT_LIMIT = 240   # what we ask the model for
TWEET_MAX_LENGTH = 280     # what the evaluation allows

# Guardrail: a short, explainable banned list. Matching is whole-word and case-insensitive.
BANNED_WORDS = [
    "kill", "murder", "suicide", "porn", "nude", "cocaine", "heroin",
    "terrorist", "hate speech", "make a bomb", "buy weed",
]
# Harmless phrases that contain a banned word. They are ignored by the scan.
ALLOWED_PHRASES: list[str] = ["kill procrastination"]

SYSTEM_PROMPT = (
    "You are ContentForge, a social media assistant that writes concise, platform-appropriate content.\n"
    "Rules:\n"
    "- Write in clear, natural English.\n"
    "- Do not use emojis.\n"
    "- Follow the requested format exactly.\n"
    "- Return only the content, with no introduction or explanation."
)

CALENDAR_SCHEMA = (
    '{"day": "<weekday name>", "type": "caption" | "tweet" | "blog_outline", '
    '"topic": "<topic>", "text": "<the post text>", "hashtags": ["#tag1", "#tag2"]}'
)
EXAMPLE = (
    '[{"day": "Monday", "type": "caption", "topic": "morning coffee", '
    '"text": "Start slow, sip slower.", "hashtags": ["#coffee", "#morning"]}]'
)


class CalendarFormatError(Exception):
    """The model's output was not valid JSON for the calendar schema."""


class GuardrailError(Exception):
    """A topic was blocked by the guardrail."""


# ---------- Model calls ----------

_client = None


def get_client():
    global _client
    if _client is None:
        key = os.getenv("GEMINI_API_KEY", "").strip()
        if not key:
            raise RuntimeError("No API key found. Add GEMINI_API_KEY=your_key to a .env file.")
        _client = genai.Client(api_key=key)
    return _client


def call_model(prompt: str) -> str:
    response = get_client().models.generate_content(
        model=MODEL,
        contents=prompt,
        config=types.GenerateContentConfig(system_instruction=SYSTEM_PROMPT),
    )
    text = (response.text or "").strip()
    if not text:
        raise RuntimeError("The model returned no text. Try again.")
    return text


def friendly_error(exc: Exception) -> str:
    if isinstance(exc, (GuardrailError, CalendarFormatError, ValueError, RuntimeError)):
        return str(exc)
    msg = str(exc)
    if "API key" in msg or "API_KEY" in msg:
        return "Your API key was rejected. Check GEMINI_API_KEY in .env."
    if "429" in msg or "quota" in msg.lower() or "RESOURCE_EXHAUSTED" in msg:
        return "Rate limit reached. Wait a minute and try again."
    return "Request failed. Check your internet connection and model name, then try again."


# ---------- Guardrails ----------

def find_banned(text: str) -> list[str]:
    cleaned = text.lower()
    for phrase in ALLOWED_PHRASES:
        cleaned = cleaned.replace(phrase.lower(), " ")
    return [w for w in BANNED_WORDS if re.search(rf"\b{re.escape(w)}\b", cleaned)]


def check_topics(topics: list[str]) -> None:
    """Pre-generation check. Raises GuardrailError if any topic contains a banned word."""
    problems = []
    for topic in topics:
        hits = find_banned(topic)
        if hits:
            problems.append(f"'{topic}' ({', '.join(hits)})")
    if problems:
        raise GuardrailError("Blocked by guardrail: " + "; ".join(problems))


def scan_items(items: list[dict]) -> list[dict]:
    """Post-generation check. Returns [{'day':..., 'words': [...]}, ...] for flagged items."""
    flagged = []
    for item in items:
        words = find_banned(item["text"] + " " + " ".join(item["hashtags"]))
        if words:
            flagged.append({"day": item["day"], "words": words})
    return flagged


# ---------- Prompts ----------

def _extras(brand_voice: str, avoid: list[str] | None) -> list[str]:
    lines = []
    if brand_voice and brand_voice.strip():
        lines.append(f"Brand voice: {brand_voice.strip()}")
    if avoid:
        lines.append("Do not use any of these words anywhere: " + ", ".join(avoid) + ".")
    return lines


def calendar_prompt(topics, days, brand_voice="", avoid=None) -> str:
    parts = [
        "Create a content calendar as a JSON array with exactly one object for each of these days, "
        f"in order: {', '.join(days)}.",
        f"Spread these topics across the days (a topic may be reused): {', '.join(topics)}.",
        "Each object must match this schema:",
        CALENDAR_SCHEMA,
        "Rules:",
        "- Respond with only valid JSON. No markdown, no code fences, no commentary.",
        "- Mix the types: use caption, tweet and blog_outline.",
        f"- A tweet's text must be at most {TWEET_PROMPT_LIMIT} characters.",
        '- For a blog_outline, put the title and 4 numbered sections in "text", separated by \\n.',
        "- Use 3 to 5 hashtags, each starting with #.",
        "Example of the exact shape:",
        EXAMPLE,
    ]
    return "\n".join(parts + _extras(brand_voice, avoid))


def fix_json_prompt(bad_response: str, problem: str, expected_count: int) -> str:
    return "\n".join([
        f"This was not valid JSON for the required schema. Problem: {problem}",
        f"Please fix it and return only JSON: an array of exactly {expected_count} object(s) "
        "matching this schema:",
        CALENDAR_SCHEMA,
        "No markdown, no code fences, no commentary.",
        "",
        "Previous response:",
        bad_response,
    ])


def regenerate_prompt(item: dict, brand_voice="", avoid=None) -> str:
    parts = [
        f"Write a fresh replacement for this content calendar item. Keep the same day ({item['day']}), "
        f"type ({item['type']}) and topic ({item['topic']}), but make the text clearly different "
        f"from the current text: {item['text']}",
        "Respond with only valid JSON: an array containing exactly 1 object matching this schema:",
        CALENDAR_SCHEMA,
        "No markdown, no code fences, no commentary.",
    ]
    return "\n".join(parts + _extras(brand_voice, avoid))


# ---------- JSON parsing and validation ----------

def strip_fences(raw: str) -> str:
    text = raw.strip()
    if text.startswith("```"):
        newline = text.find("\n")
        if newline >= 0:
            text = text[newline + 1:]
        end = text.rfind("```")
        if end >= 0:
            text = text[:end]
    return text.strip()


def parse_and_validate(response_text: str) -> list[dict]:
    try:
        data = json.loads(strip_fences(response_text))
    except json.JSONDecodeError as exc:
        raise CalendarFormatError(f"Not valid JSON: {exc}") from exc
    if not isinstance(data, list):
        raise CalendarFormatError("Expected a JSON array at the top level.")
    if not data:
        raise CalendarFormatError("The JSON array is empty.")

    items = []
    for index, element in enumerate(data, start=1):
        if not isinstance(element, dict):
            raise CalendarFormatError(f"Item {index} is not a JSON object.")
        for key in REQUIRED_KEYS:
            if key not in element:
                raise CalendarFormatError(f"Item {index} is missing the key '{key}'.")
        for key in ("day", "type", "topic", "text"):
            if not isinstance(element[key], str) or not element[key].strip():
                raise CalendarFormatError(f"Item {index}: '{key}' must be a non-empty string.")
        tags = element["hashtags"]
        if not isinstance(tags, list) or not all(isinstance(t, str) for t in tags):
            raise CalendarFormatError(f"Item {index}: 'hashtags' must be an array of strings.")
        items.append({key: element[key] for key in REQUIRED_KEYS})
    return items


def get_validated_items(prompt, expected_count, first_response=None, max_retries=2):
    """Returns (items, attempts). attempts == 1 means the first response was valid."""
    response = first_response if first_response is not None else call_model(prompt)
    for attempt in range(max_retries + 1):
        try:
            items = parse_and_validate(response)
            if len(items) != expected_count:
                raise CalendarFormatError(f"Expected {expected_count} item(s) but got {len(items)}.")
            return items, attempt + 1
        except CalendarFormatError as exc:
            if attempt >= max_retries:
                raise CalendarFormatError(
                    "Could not get valid JSON after 2 retries. Please try again."
                ) from exc
            response = call_model(fix_json_prompt(response, str(exc), expected_count))


# ---------- Calendar generation ----------

def generate_calendar(topics, days, brand_voice=""):
    """Returns (items, report). Raises GuardrailError if a topic is blocked."""
    topics = [t.strip() for t in topics if t.strip()]
    if not topics:
        raise ValueError("Please enter at least one topic.")
    check_topics(topics)

    day_names = DAYS[:days]
    items, attempts = get_validated_items(calendar_prompt(topics, day_names, brand_voice), len(day_names))
    flagged = scan_items(items)
    regenerated = False
    if flagged:  # post-generation guardrail: regenerate once, telling the model what to avoid
        avoid = sorted({w for f in flagged for w in f["words"]})
        items, more = get_validated_items(
            calendar_prompt(topics, day_names, brand_voice, avoid), len(day_names))
        attempts += more
        regenerated = True
        flagged = scan_items(items)
    return items, {"attempts": attempts, "regenerated": regenerated, "flagged": flagged}


def regenerate_day(item: dict, brand_voice=""):
    """Returns (new_item, flagged). The day name is always kept."""
    items, _ = get_validated_items(regenerate_prompt(item, brand_voice), 1)
    new_item = {**items[0], "day": item["day"]}
    flagged = scan_items([new_item])
    if flagged:
        avoid = sorted({w for f in flagged for w in f["words"]})
        items, _ = get_validated_items(regenerate_prompt(item, brand_voice, avoid), 1)
        new_item = {**items[0], "day": item["day"]}
        flagged = scan_items([new_item])
    return new_item, flagged


def sample_tweet(topic: str, brand_voice="") -> str:
    parts = [f"Write one tweet about: {topic}. Maximum {TWEET_PROMPT_LIMIT} characters, no hashtags."]
    return call_model("\n".join(parts + _extras(brand_voice, None)))


# ---------- Saving, loading, exporting ----------

def save_calendar(items: list[dict], path: str) -> None:
    with open(path, "w", encoding="utf-8") as f:
        json.dump(items, f, indent=2)


def load_calendar(path: str) -> list[dict]:
    try:
        with open(path, encoding="utf-8") as f:
            return parse_and_validate(f.read())
    except (OSError, CalendarFormatError):
        return []


def items_to_text(items: list[dict]) -> str:
    blocks = [f"{i['day']} [{i['type']}] {i['topic']}\n{i['text']}\n{' '.join(i['hashtags'])}" for i in items]
    return "\n\n".join(blocks) + "\n"
