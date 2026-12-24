"""Runs every case in eval_prompts.json through the pipeline and prints a pass/fail summary."""
import json
import time

import contentforge as cf


def run_case(case, max_tweet):
    topics, days = case["topics"], case.get("days", 3)

    if case.get("expect_blocked"):
        try:
            cf.check_topics(topics)
            return {"guardrail blocks the topic": False}, None
        except cf.GuardrailError:
            return {"guardrail blocks the topic": True}, None

    try:
        items, report = cf.generate_calendar(topics, days)
    except cf.GuardrailError:
        return {"topic is not wrongly blocked": False}, None
    except Exception as exc:
        return {f"generation succeeded ({cf.friendly_error(exc)})": False}, None

    checks = {
        "valid JSON with all keys": all(all(k in i for k in cf.REQUIRED_KEYS) for i in items),
        "correct number of days": len(items) == days,
        "valid post types": all(i["type"] in cf.VALID_TYPES for i in items),
        "no banned words": not cf.scan_items(items),
        f"tweets at most {max_tweet} characters": all(
            len(i["text"]) <= max_tweet for i in items if i["type"] == "tweet"),
    }
    return checks, report


def main():
    with open("eval_prompts.json", encoding="utf-8") as f:
        config = json.load(f)
    max_tweet = config.get("max_tweet_length", cf.TWEET_MAX_LENGTH)
    cases = config["cases"]

    passed_cases = total_checks = passed_checks = first_try = api_cases = 0
    for number, case in enumerate(cases, start=1):
        checks, report = run_case(case, max_tweet)
        ok = all(checks.values())
        passed_cases += ok
        total_checks += len(checks)
        passed_checks += sum(checks.values())
        if report:
            api_cases += 1
            first_try += report["attempts"] == 1

        label = ", ".join(case["topics"])
        print(f"[{'PASS' if ok else 'FAIL'}] {number:>2}. {case['id']}: {label}")
        for name, result in checks.items():
            if not result:
                print(f"        failed: {name}")
        if not case.get("expect_blocked"):
            time.sleep(2)  # be gentle with free-tier rate limits

    print("\n" + "=" * 50)
    print(f"Cases passed:  {passed_cases}/{len(cases)}")
    print(f"Checks passed: {passed_checks}/{total_checks}")
    if api_cases:
        print(f"Valid JSON on first attempt: {first_try}/{api_cases}")


if __name__ == "__main__":
    main()
