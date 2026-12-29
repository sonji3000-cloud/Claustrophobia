"""Rebuild the experiment summary from config.json and TSV files. Python 3.8+, stdlib only."""
import csv
import json
import sys
from collections import Counter, defaultdict
from pathlib import Path

REPORT = ("Scanned", "Cleared", "FireChecked", "ChamberChanged", "FireTraced",
          "CombatChanged", "Removed", "Collect")
ENGAGED = {"StopAndFire", "Approach", "Reposition"}


def check(ok, message):
    if not ok:
        raise ValueError(message)


def group_sensor(tanks, sensor, key, verify):
    # Group by the original placement, even if the tank moved during this interval.
    groups = {name: dict(calls=0, ticks=0) for name in ("near", "far")}
    peak = 0
    for t in tanks:
        calls, ticks, high = (int(t["sensor_" + k]) for k in ("calls", "ticks", "peak_ticks"))
        check(calls >= 0 and 0 <= high <= ticks <= calls * high, f"전차별 탐지 시간 {key} #{t['slot']}")
        if verify:
            check(calls == int(t["scans"]), f"전차별 탐지 횟수 {key} #{t['slot']}")
        group = groups["near" if t["near"] == "True" else "far"]
        group["calls"] += calls
        group["ticks"] += ticks
        peak = max(peak, high)
    for field in ("calls", "ticks"):
        check(sum(g[field] for g in groups.values()) == int(sensor[field]), f"탐지 합계 {key} {field}")
    check(peak == int(sensor["peak_ticks"]), f"탐지 최대 시간 {key}")
    return groups


def sensor_totals(rows, config):
    totals = {}
    for name in ("near", "far"):
        calls = sum(row["sensor"][name]["calls"] for row in rows)
        ticks = sum(row["sensor"][name]["ticks"] for row in rows)
        ms = ticks * 1000 / config["Frequency"]
        totals[name] = dict(calls=calls, ticks=ticks, mean_ms_per_5s=ms / len(rows),
                            us_per_call=ms * 1000 / calls if calls else None)
    for field in ("calls", "ticks"):
        total = sum(g[field] for g in totals.values())
        for g in totals.values():
            g[field + "_share"] = g[field] / total if total else None
    return totals


def write_groups(path, config, summary):
    with path.open("w", encoding="utf-8", newline="") as stream:
        writer = csv.writer(stream, delimiter="\t")
        writer.writerow(("run", "window", "near_calls", "near_ticks", "far_calls", "far_ticks",
                         "frequency", "engaged", "patrol", "fired", "events", "mismatches"))
        for row in summary["windows"]:
            near, far = row["sensor"]["near"], row["sensor"]["far"]
            writer.writerow((row["run"], row["seconds"] // 5, near["calls"], near["ticks"],
                             far["calls"], far["ticks"], config["Frequency"], row["engaged"],
                             row["patrol"], row["fired"], row["events"], row["mismatches"]))


def analyze(path):
    config = json.loads((path / "config.json").read_text(encoding="utf-8-sig"))
    runs, windows = config["Repeats"], config["Seconds"] // 5
    n, verify = config["Total"], config["Verify"]
    check(1 <= n <= 100 and 1 <= runs <= 10 and 1 <= windows <= 12
          and config["Seconds"] == windows * 5 and config["Frequency"] > 0, "config.json")
    keys = [(r, w) for r in range(1, runs + 1) for w in range(1, windows + 1)]
    ops = list(REPORT) if config["Report"] else []
    ops.extend(k for k in ("Sensor", "Combat") if config[k])
    split = config.get("SensorBySlot", False)
    check(0 <= config["Near"] <= n and (not split or config["Sensor"]), "탐지 계측 설정")

    def read(name):
        groups = defaultdict(list)
        with (path / (name + ".tsv")).open(encoding="utf-8-sig", newline="") as stream:
            for row in csv.DictReader(stream, delimiter="\t"):
                key = int(row["run"]), int(row["window"])
                check(key in keys, f"{name} 범위 밖 {key}")
                groups[key].append(row)
        return groups

    periods, slots, metrics, events = map(read, ("periods", "slots", "metrics", "events"))
    source = read("source") if verify else None
    results = []
    totals, calls = Counter(), Counter()
    shots = Counter()
    for key in keys:
        r, w = key
        check(len(periods[key]) == 1, f"수집 구간 누락 또는 중복 {key}")
        p = periods[key][0]
        check(int(p["tick"]) == 320 * w and float(p["seconds"]) == 5 * w, f"수집 시각 {key}")
        tanks = slots[key]
        check([int(s["slot"]) for s in tanks] == list(range(n)), f"전차 슬롯 {key}")
        check(all(s["near"] == str(i < config["Near"]) for i, s in enumerate(tanks)), f"배치 {key}")

        def sequence(rows):
            order, last = Counter(), Counter()
            for e in rows:
                i, tick = int(e["slot"]), int(e["tick"])
                check(0 <= i < n and int(e["seq"]) == order[i], f"사건 순번 {key} #{i}")
                check(320 * (w - 1) <= tick < 320 * w and tick >= last[i], f"사건 시각 {key} #{i}")
                last[i] = tick
                order[i] += 1
                yield i, tick, e["kind"]

        received = list(sequence(events[key]))
        if verify:
            check(int(p["mismatches"]) == 0 and int(p["source"]) == len(source[key])
                  and received == list(sequence(source[key])), f"전차와 수신 사건 불일치 {key}")
        shooters = set()
        for i, _, kind in received:
            if kind == "Fired":
                shooters.add(i)
                shots[r, i] += 1
        check(all(int(t["shots_total"]) == shots[r, i] for i, t in enumerate(tanks)), f"발사 누계 {key}")
        counts = dict(seen=sum(t["sight"] == "Visible" for t in tanks),
                      engaged=sum(t["state"] in ENGAGED for t in tanks),
                      patrol=sum(t["state"] == "Patrol" for t in tanks),
                      moving=sum(t["moving"] == "True" for t in tanks),
                      shooters=len(shooters), fired=sum(k == "Fired" for _, _, k in received),
                      events=len(received))
        for k, value in counts.items():
            check(int(p[k]) == value, f"집계 불일치 {key} {k}")
        data = {m["op"]: m for m in metrics[key]}
        check(len(metrics[key]) == len(ops) and data.keys() == set(ops), f"계측 항목 {key}")
        ms = {}
        for op, m in data.items():
            count, ticks = int(m["calls"]), int(m["ticks"])
            check(count >= 0 and ticks >= int(m["peak_ticks"]) >= 0 and
                  (count > 0 or ticks == 0), f"시간 계측 {key} {op}")
            ms[op] = ticks * 1000 / config["Frequency"]
            calls[op] += count
            totals[op] += ms[op]
        if config["Report"]:
            check(int(data["Collect"]["calls"]) == 1, f"수집 횟수 {key}")
            ms["Report"] = sum(ms[k] for k in REPORT)
            totals["Report"] += ms["Report"]
        if verify:
            scans = sum(int(t["scans"]) for t in tanks)
            for op in ("Scanned", "Sensor"):
                if op in data:
                    check(scans == int(data[op]["calls"]), f"탐지 횟수 {key} {op}")
        row = dict(run=r, seconds=5*w, **counts, ms=ms)
        if split:
            row["sensor"] = group_sensor(tanks, data["Sensor"], key, verify)
            row["mismatches"] = int(p["mismatches"]) if verify else None
        results.append(row)

    means = {k: v / len(keys) for k, v in totals.items()}
    summary = dict(verified=verify, windows=results, calls=calls, mean_ms_per_5s=means,
                   events=sum(t["events"] for t in results), shots=sum(shots.values()))
    if split:
        summary["sensor_by_placement"] = sensor_totals(results, config)
    return config, summary


def describe(config, summary):
    rows = summary["windows"]

    def span(k):
        values = [t[k] for t in rows]
        low, high = min(values), max(values)
        return str(low) if low == high else f"{low}~{high}"

    verified = "발생·수신 대조 일치" if summary["verified"] else "독립 검증 꺼짐"
    lines = [f'{config["Name"]}  ·  {config["Total"]}대 중 근접 {config["Near"]}대',
             f'{config["Seconds"]}초 × {config["Repeats"]}회  ·  수집 {len(rows)}회',
             f'구간 끝  탐지 {span("seen")}대 / 교전 {span("engaged")}대 / 순찰 {span("patrol")}대',
             f'구간별 발사 전차 {span("shooters")}대  ·  총 {summary["shots"]}발',
             f'사건 {summary["events"]}건  ·  {verified}']
    means = summary["mean_ms_per_5s"]
    if "sensor_by_placement" in summary:
        lines.append("초기 배치별 탐지 시간 (5초 평균)")
        for name, label in (("near", "근거리"), ("far", "원거리")):
            g = summary["sensor_by_placement"][name]
            share = f'{g["ticks_share"]:.2%}' if g["ticks_share"] is not None else "산출 불가"
            cost = f'{g["us_per_call"]:.3f} μs/회' if g["calls"] else "호출 없음"
            lines.append(f'{label}  {g["calls"]:,}회  {g["mean_ms_per_5s"]:.4f} ms ({share})  {cost}')
    for k, title in (("Sensor", "탐지"), ("Combat", "전투 행동"), ("Report", "보고 전체"),
                     ("Scanned", "  관측 반영"), ("Collect", "  지휘관 수집")):
        if k in means:
            lines.append(f"{title}  {means[k]:.4f} ms / 5초 평균")
    lines.append("전투 행동은 내부 콜백 포함. 항목 간 시간 합산 금지.")
    return "\n".join(lines)


if __name__ == "__main__":
    folder = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).resolve().parent
    groups_file = folder / "sensor_groups.tsv"
    try:
        settings, report = analyze(folder)
        text = describe(settings, report)
        if "sensor_by_placement" in report:
            write_groups(groups_file, settings, report)
        else:
            groups_file.unlink(missing_ok=True)
        code = 0
    except Exception as error:
        groups_file.unlink(missing_ok=True)
        text = f"분석 실패 · {error}"
        report = {"error": str(error), "verified": False}
        code = 1
    (folder / "summary.json").write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
    (folder / "summary.txt").write_text(text + "\n", encoding="utf-8")
    print(text)
    sys.exit(code)
