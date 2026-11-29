"""Prepare and compare independently annotated TempoGuide study runs."""

import argparse
from collections import Counter
import csv
from dataclasses import dataclass
import json
import math
from pathlib import Path
import sys


CONTEXTS = {
    "approaching": ("attention", "Approaching"),
    "focused": ("attention", "Focused"),
    "speaking": ("social", "Speaking"),
    "possible_lost": ("navigation", "PossibleLost"),
}
FIELDS = (
    "run_id", "start_s", "end_s", *CONTEXTS, "left", "wanted_help", "unwanted_channels", "note",
)
HELP_KINDS = {"overview", "detail", "navigation"}
CUE_KINDS = {"OfferOverview": "overview", "OfferDetail": "detail", "OfferNavigation": "navigation"}


@dataclass
class Annotation:
    start: float
    end: float
    contexts: dict[str, bool]
    wanted: str
    unwanted: str
    note: str

    def includes(self, event):
        return self.start <= event["time_s"] < self.end


def finite_time(value):
    seconds = float(value)
    if not math.isfinite(seconds) or seconds < 0:
        raise ValueError(f"invalid time: {value}")
    return seconds


def read_events(path):
    events = []
    last_time = 0
    with path.open(encoding="utf-8-sig") as stream:
        for line_number, line in enumerate(stream, 1):
            try:
                event = json.loads(line)
                seconds = finite_time(event["time_s"])
                if event.get("schema_version") != 1 or not event.get("run_id"):
                    raise ValueError("expected a Stage 3 .study.jsonl log")
                if events and event["run_id"] != events[0]["run_id"]:
                    raise ValueError("log contains multiple runs")
                if event["event_id"] != line_number or seconds < last_time:
                    raise ValueError("event IDs or times are out of order")
            except (KeyError, TypeError, ValueError) as error:
                raise ValueError(f"{path.name}, line {line_number}: {error}") from error
            event["time_s"] = seconds
            last_time = seconds
            events.append(event)
    if not events or events[0]["kind"] != "tour_start":
        raise ValueError("missing tour_start event")
    return events


def tour_end(events):
    return next((event for event in events if event["kind"] == "tour_end"), events[-1])


def make_template(events, output):
    end = tour_end(events)["time_s"]
    if end == 0:
        raise ValueError("tour has no elapsed time")
    markers = {event["time_s"] for event in events if event["kind"] == "observer_marker" and event["time_s"] < end}
    boundaries = sorted({0.0, end, *markers})
    with output.open("x", newline="", encoding="utf-8-sig") as stream:
        writer = csv.DictWriter(stream, fieldnames=FIELDS)
        writer.writeheader()
        for start, stop in zip(boundaries, boundaries[1:]):
            writer.writerow({"run_id": events[0]["run_id"], "start_s": start, "end_s": stop})


def read_annotations(path, events):
    annotations = []
    end_time = tour_end(events)["time_s"]
    with path.open(newline="", encoding="utf-8-sig") as stream:
        reader = csv.DictReader(stream)
        if not reader.fieldnames or not set(FIELDS).issubset(reader.fieldnames):
            raise ValueError("annotation CSV columns must match the template")
        for row in reader:
            def value(field):
                return (row[field] or "").strip()

            labels = {field: value(field).lower() for field in (*CONTEXTS, "left") if value(field)}
            wanted = value("wanted_help").lower()
            unwanted = value("unwanted_channels").lower()
            note = value("note")
            if not (labels or wanted or unwanted or note):
                continue
            try:
                start, end = finite_time(value("start_s")), finite_time(value("end_s"))
                if value("run_id") != events[0]["run_id"]:
                    raise ValueError("annotation run_id differs from the log")
                if not start < end <= end_time + 0.000001:
                    raise ValueError("expected start_s < end_s within the tour")
                if set(labels.values()) - {"0", "1"}:
                    raise ValueError("context labels must be 0, 1 or blank")
                if wanted and wanted not in HELP_KINDS | {"none"}:
                    raise ValueError("wanted_help must be overview, detail, navigation, none or blank")
                if unwanted and unwanted not in {"visual", "speech", "both", "none"}:
                    raise ValueError("unwanted_channels must be visual, speech, both, none or blank")
            except ValueError as error:
                raise ValueError(f"{path.name}, line {reader.line_num}: {error}") from error
            annotations.append(Annotation(start, end, {name: val == "1" for name, val in labels.items()}, wanted, unwanted, note))
    annotations.sort(key=lambda label: label.start)
    for left, right in zip(annotations, annotations[1:]):
        if left.end > right.start:
            raise ValueError(f"annotated intervals overlap at {right.start:g}s; combine labels into the same interval")
    return annotations


def assistance(event):
    if event["kind"] == "cue_shown":
        return CUE_KINDS.get(event.get("value"))
    if event["kind"] == "narration_start" and event.get("value") in {"overview", "detail"}:
        return event["value"]
    if event["kind"] == "navigation_shown":
        return "navigation"
    return None


def available_at(events, kind, start):
    cue = route = playing = paused = None
    for event in events:
        if event["time_s"] >= start:
            break
        name = event["kind"]
        if name == "cue_shown":
            cue = event if assistance(event) == kind else None
        elif name == "cue_hidden":
            cue = None
        elif name == "navigation_shown" and kind == "navigation":
            route = event
        elif name == "navigation_hidden":
            route = None
        elif name == "narration_start":
            playing, paused = (event if assistance(event) == kind else None), None
        elif name == "narration_pause":
            playing, paused = None, playing
        elif name == "narration_resume":
            playing, paused = paused, None
        elif name == "narration_end":
            playing = paused = None
    return cue or route or playing


def context_segments(events, end):
    samples = [event for event in events if event.get("context_valid") and event["kind"] in {
        "decision_changed", "context_sample", "vad_enabled", "vad_disabled", "vad_unavailable",
    }]
    for event, following in zip(samples, samples[1:] + [{"time_s": end}]):
        # The runtime samples each second. A stalled or missing log is unscored after this grace period.
        yield event, min(end, event["time_s"] + 2.5, following["time_s"])


def context_comparison(events, annotations):
    totals = {name: Counter() for name in (*CONTEXTS, "left")}
    errors = []
    segments = list(context_segments(events, tour_end(events)["time_s"]))
    for annotation in annotations:
        for name, expected in annotation.contexts.items():
            if name == "left":
                if events[0]["condition"] != "Adaptive":
                    continue
                detected = next((event for event in events if event["kind"] == "exhibit_departed" and annotation.includes(event)), None)
                actual = detected is not None
                totals[name][confusion_key(expected, actual)] += 1
                if actual != expected:
                    errors.append((annotation, name, expected, 1, detected))
                continue
            field, positive = CONTEXTS[name]
            mismatch = 0.0
            first_sample = None
            for event, stop in segments:
                duration = min(stop, annotation.end) - max(event["time_s"], annotation.start)
                if duration <= 0 or (name == "speaking" and not event.get("vad_enabled")):
                    continue
                actual = event.get(field) == positive
                totals[name][confusion_key(expected, actual)] += duration
                if actual != expected:
                    mismatch += duration
                    first_sample = first_sample or event
            if mismatch:
                errors.append((annotation, name, expected, mismatch, first_sample))
    return totals, errors


def confusion_key(expected, actual):
    if expected:
        return "TP" if actual else "FN"
    return "FP" if actual else "TN"


def ratio(numerator, denominator):
    return f"{numerator}/{denominator} ({numerator / denominator:.1%})" if denominator else "n/a"


def markdown_cell(text):
    return str(text).replace("|", "\\|").replace("\n", " ").replace("\r", " ")


def report(events, annotations):
    initial, end = events[0], tour_end(events)
    outputs = [(event, help_kind) for event in events if (help_kind := assistance(event))]
    unsolicited = [event for event, _ in outputs if event.get("origin") == "automatic"]
    visited = sum(event["kind"] == "visited" for event in events)
    lines = [
        "# TempoGuide pilot report", "",
        f"Run `{initial['run_id']}` · {initial['condition']} · set {initial['exhibit_set']} · {initial['participant']}",
        f"Elapsed {end['time_s']:.1f}s · {visited}/3 artworks visited · {len(annotations)} annotated intervals", "",
        f"End reason: {end.get('reason') or 'tour still open'}", "",
        f"Timing configuration: `{initial.get('value') or '{}'}`", "",
    ]
    rated = [event for event in events if event["kind"] == "ratings"]
    if rated:
        labels = "disruption / timely help / control"
        if len(rated[-1].get("ratings", [])) == 4:
            labels += " / felt at ease"
        lines.extend([f"Survey ratings ({labels}): `{rated[-1]['value']}`", ""])

    unwanted = []
    assessed = 0
    for event in unsolicited:
        label = next((item for item in annotations if item.includes(event) and item.unwanted), None)
        if label is None:
            continue
        assessed += 1
        if label.unwanted in {"both", event.get("channel")}:
            unwanted.append((event, label))
    missed = []
    supported = []
    for label in annotations:
        if label.wanted not in HELP_KINDS:
            continue
        match = available_at(events, label.wanted, label.start) or next(
            (event for event, kind in outputs if kind == label.wanted and label.includes(event)), None)
        if match:
            supported.append((label, match))
        else:
            missed.append(label)

    lines.extend([
        "## Assistance", "",
        f"- Unsolicited interventions: {len(unsolicited)} ({sum(event.get('channel') == 'speech' for event in unsolicited)} speech).",
        f"- Assessed interventions: {assessed}/{len(unsolicited)}. Unwanted among assessed: {ratio(len(unwanted), assessed)}.",
        f"- Unnecessary intervention rate: {ratio(len(unwanted), len(unsolicited)) if assessed == len(unsolicited) else 'n/a (missing assessments)' }.",
        f"- Missed help opportunities: {ratio(len(missed), len(missed) + len(supported))}.",
        "- Matching help may be a silent offer or delivered assistance. Delay is measured from the annotated interval start.", "",
        "| Case | Time | Evidence | Observer note |", "|---|---:|---|---|",
    ])
    for event, label in unwanted:
        lines.append(f"| Unwanted {event['channel']} | {event['time_s']:.2f}s | {event.get('reason', '')} | {markdown_cell(label.note)} |")
    for label in missed:
        lines.append(f"| Missed {label.wanted} | {label.start:.2f}–{label.end:.2f}s | No matching output | {markdown_cell(label.note)} |")
    for label, event in supported:
        delay = event["time_s"] - label.start
        if delay < 0:
            evidence, time = f"{event['kind']} already available", label.start
        else:
            evidence, time = f"{event['kind']} after {delay:.2f}s", event["time_s"]
        lines.append(f"| Supported {label.wanted} | {time:.2f}s | {evidence} | {markdown_cell(label.note)} |")

    totals, errors = context_comparison(events, annotations)
    lines.extend(["", "## Context comparison", "",
                  "Durations are seconds; departure is scored per labeled interval. Blank labels and unavailable VAD are unscored.", "",
                  "| Label | TP | FP | FN | TN | Precision | Recall |", "|---|---:|---:|---:|---:|---:|---:|"])
    for name, counts in totals.items():
        tp, fp, fn, tn = (counts[key] for key in ("TP", "FP", "FN", "TN"))
        if not counts:
            lines.append(f"| {name} | — | — | — | — | n/a | n/a |")
            continue
        precision = f"{tp / (tp + fp):.1%}" if tp + fp else "n/a"
        recall = f"{tp / (tp + fn):.1%}" if tp + fn else "n/a"
        lines.append(f"| {name} | {tp:.2f} | {fp:.2f} | {fn:.2f} | {tn:.2f} | {precision} | {recall} |")
    lines.extend(["", "| Error | Annotated interval | Amount | First system evidence | Observer note |", "|---|---:|---:|---|---|"])
    for label, name, expected, amount, event in errors:
        evidence = "No departure event" if event is None else (
            f"event {event['event_id']} at {event['time_s']:.2f}s · {event.get('reason') or 'sample'} · "
            f"dwell {event.get('dwell_s', 0):.2f}s · distance {event.get('distance_m', 0):.2f}m"
        )
        unit = "episode" if name == "left" else "s"
        lines.append(f"| {name} {'FN' if expected else 'FP'} | {label.start:.2f}–{label.end:.2f}s | "
                     f"{amount:.2f} {unit} | {markdown_cell(evidence)} | {markdown_cell(label.note)} |")
    return "\n".join(lines) + "\n"


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    template = commands.add_parser("template", help="create an annotation CSV from observer markers")
    template.add_argument("log", type=Path)
    template.add_argument("output", type=Path)
    compare = commands.add_parser("report", help="compare the filled annotation CSV with the event log")
    compare.add_argument("log", type=Path)
    compare.add_argument("annotations", type=Path)
    compare.add_argument("--output", type=Path)
    export = commands.add_parser("export", help="summarize completed formal rounds for paired analysis")
    export.add_argument("folder", type=Path, help="TempoGuide/Formal-v1 folder")
    export.add_argument("output", type=Path)
    args = parser.parse_args(argv)
    try:
        if args.command == "export":
            export_rounds(args.folder, args.output)
        elif args.command == "template":
            events = read_events(args.log)
            make_template(events, args.output)
        else:
            events = read_events(args.log)
            result = report(events, read_annotations(args.annotations, events))
            if args.output:
                with args.output.open("x", encoding="utf-8") as stream:
                    stream.write(result)
            else:
                print(result, end="")
    except (OSError, ValueError) as error:
        print(f"TempoGuide: {error}", file=sys.stderr)
        return 1
    return 0


def export_rounds(folder, output):
    rows = []
    for path in sorted(folder.glob("P*-round-?.study.jsonl")):
        events = read_events(path)
        initial, final = events[0], events[-1]
        if initial.get("run_mode") != "formal":
            continue
        ended = tour_end(events)
        ratings = final.get("ratings", [])
        expected_ratings = 4 if initial.get("protocol") == "TempoGuide-formal-v2" else 3
        if (ended["kind"] != "tour_end" or ended.get("reason") != "round_end" or
                final["kind"] != "ratings" or len(ratings) != expected_ratings or any(score not in range(1, 8) for score in ratings)):
            raise ValueError(f"{path.name}: a committed round must contain an end event and {expected_ratings} ratings")
        visited = {e["exhibit_id"] for e in events if e["kind"] == "visited"}
        if len(visited) != 3:
            raise ValueError(f"{path.name}: expected three unique exhibit visits")
        rows.append({
            **{key: initial[key] for key in ("participant", "round", "condition", "exhibit_set", "protocol", "build_id", "run_id")},
            "tour_s": round(ended["time_s"], 3),
            "disruption": ratings[0], "timely_help": ratings[1], "agency": ratings[2],
            "at_ease": ratings[3] if len(ratings) == 4 else None,
            "automatic_speech": sum(e["kind"] == "narration_start" and e.get("origin") == "automatic" for e in events),
            "silent_cues": sum(e["kind"] == "cue_shown" and e.get("origin") == "automatic" for e in events),
            "requested_narrations": sum(e["kind"] == "narration_start" and e.get("origin") == "request" for e in events),
            "directions_shown": sum(e["kind"] == "navigation_shown" for e in events),
            "stops": sum(e["kind"] == "user_action" and e.get("user_action") == "Stop" for e in events),
            "listening_s": round(sum(e["played_seconds"] for e in events if e["kind"] == "narration_end"), 3),
            "focus_losses": sum(e["kind"] == "window_unfocused" for e in events),
            "recommended_exhibit": final["recommended_exhibit_id"], "reported_detail": final["recall_detail"],
        })
    if not rows:
        raise ValueError("no completed formal rounds were found")
    rows.sort(key=lambda row: (int(row["participant"][1:]), row["round"]))
    with output.open("x", newline="", encoding="utf-8-sig") as stream:
        writer = csv.DictWriter(stream, fieldnames=list(rows[0]))
        writer.writeheader()
        writer.writerows(rows)


if __name__ == "__main__":
    sys.exit(main())
