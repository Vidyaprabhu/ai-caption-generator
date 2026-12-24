import json
import re

import pandas as pd
import streamlit as st

import contentforge as cf

CALENDAR_PATH = "calendar.json"
COLUMNS = ["day", "type", "topic", "text", "hashtags"]

st.set_page_config(page_title="ContentForge", layout="wide")

# ---------- State ----------
if "calendar" not in st.session_state:
    st.session_state.calendar = cf.load_calendar(CALENDAR_PATH)
if "version" not in st.session_state:
    st.session_state.version = 0  # bump to reset the table after generating or regenerating
if "notices" not in st.session_state:
    st.session_state.notices = []


# ---------- Helpers ----------
def to_dataframe(items):
    rows = [{**item, "hashtags": " ".join(item["hashtags"])} for item in items]
    return pd.DataFrame(rows, columns=COLUMNS)


def clean(value):
    return "" if pd.isna(value) else str(value)


def parse_hashtags(value):
    tags = re.findall(r"[#\w]+", value)
    return ["#" + t.lstrip("#") for t in tags if t.lstrip("#")]


def to_items(df):
    return [
        {
            "day": clean(row["day"]),
            "type": clean(row["type"]),
            "topic": clean(row["topic"]),
            "text": clean(row["text"]),
            "hashtags": parse_hashtags(clean(row["hashtags"])),
        }
        for _, row in df.iterrows()
    ]


# ---------- Sidebar ----------
with st.sidebar:
    st.header("Settings")
    brand_voice = st.text_area(
        "Brand voice (optional)",
        placeholder="Friendly, student-focused, a little witty. Short sentences.",
        help="Added to every generation prompt.",
    )
    with st.expander("Guardrail: banned words"):
        st.write(", ".join(cf.BANNED_WORDS))
        st.caption("Topics are checked before generation and posts are scanned after it.")

st.title("ContentForge")
st.caption("Plan a week of social content, edit it, and export it.")

# ---------- Planning form ----------
with st.form("plan_form"):
    topics_text = st.text_input("Topics (comma separated)", placeholder="college fest, healthy eating, study tips")
    days = st.slider("Days to plan", 1, 7, 7)
    submitted = st.form_submit_button("Generate calendar")

if submitted:
    topics = [t.strip() for t in topics_text.split(",") if t.strip()]
    try:
        with st.spinner("Generating your calendar..."):
            items, report = cf.generate_calendar(topics, days, brand_voice)
        st.session_state.calendar = items
        st.session_state.version += 1
        st.session_state.notices = [
            ("success", f"Calendar generated. Valid JSON after {report['attempts']} attempt(s)."),
        ]
        if report["regenerated"]:
            st.session_state.notices.append(
                ("info", "The guardrail found banned words in the first draft and regenerated it once."))
        for flag in report["flagged"]:
            st.session_state.notices.append(
                ("warning", f"{flag['day']} still contains: {', '.join(flag['words'])}. Please edit it."))
    except cf.GuardrailError as exc:
        st.error(str(exc))
    except Exception as exc:
        st.error(cf.friendly_error(exc))

for kind, message in st.session_state.notices:
    getattr(st, kind)(message)
st.session_state.notices = []

# ---------- Calendar table ----------
items = st.session_state.calendar
if items:
    st.subheader("Your calendar")
    st.caption("Click a cell to edit the type, topic, text or hashtags. Hashtags are space-separated.")
    edited = st.data_editor(
        to_dataframe(items),
        key=f"editor_{st.session_state.version}",
        hide_index=True,
        disabled=["day"],
        column_config={
            "type": st.column_config.SelectboxColumn("type", options=cf.VALID_TYPES, required=True),
            "text": st.column_config.TextColumn("text", width="large"),
            "hashtags": st.column_config.TextColumn("hashtags", width="medium"),
        },
    )
    st.session_state.calendar = items = to_items(edited)

    for flag in cf.scan_items(items):
        st.warning(f"Guardrail: {flag['day']} contains banned word(s): {', '.join(flag['words'])}")

    # Per-row regenerate buttons
    st.write("Regenerate a single day (other rows stay unchanged):")
    columns = st.columns(len(items))
    for index, (column, item) in enumerate(zip(columns, items)):
        if column.button(f"Regenerate {item['day'][:3]}", key=f"regen_{index}_{st.session_state.version}"):
            try:
                with st.spinner(f"Regenerating {item['day']}..."):
                    new_item, flagged = cf.regenerate_day(item, brand_voice)
                st.session_state.calendar[index] = new_item
                st.session_state.version += 1
                st.session_state.notices = [("success", f"{item['day']} regenerated.")]
                for flag in flagged:
                    st.session_state.notices.append(
                        ("warning", f"{flag['day']} still contains: {', '.join(flag['words'])}."))
                rerun = True
            except Exception as exc:
                st.error(cf.friendly_error(exc))
                rerun = False
            if rerun:
                st.rerun()

    # Save and export
    left, middle, right = st.columns(3)
    if left.button("Save to calendar.json"):
        cf.save_calendar(items, CALENDAR_PATH)
        st.success("Saved to calendar.json")
    middle.download_button("Download calendar.json", data=json.dumps(items, indent=2),
                           file_name="calendar.json", mime="application/json")
    right.download_button("Download as text", data=cf.items_to_text(items),
                          file_name="calendar.txt", mime="text/plain")
else:
    st.info("No calendar yet. Enter some topics above and click Generate calendar.")

# ---------- Brand voice comparison (stretch goal) ----------
st.divider()
st.subheader("Brand voice comparison")
compare_topic = st.text_input("Topic to compare", key="compare_topic")
if st.button("Compare with and without brand voice"):
    if not brand_voice.strip():
        st.warning("Add a brand voice in the sidebar first.")
    elif not compare_topic.strip():
        st.warning("Please type a topic first.")
    else:
        try:
            cf.check_topics([compare_topic])
            with st.spinner("Generating two versions..."):
                plain = cf.sample_tweet(compare_topic)
                voiced = cf.sample_tweet(compare_topic, brand_voice)
            before, after = st.columns(2)
            before.markdown("**Without brand voice**")
            before.write(plain)
            after.markdown("**With brand voice**")
            after.write(voiced)
        except cf.GuardrailError as exc:
            st.error(str(exc))
        except Exception as exc:
            st.error(cf.friendly_error(exc))
