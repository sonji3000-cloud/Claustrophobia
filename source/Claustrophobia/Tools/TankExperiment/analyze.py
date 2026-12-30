"""Rebuild the experiment summary from config.json and TSV files. Python 3.8+, stdlib only."""
import csv
import json
import sys
from collections import Counter, defaultdict
from pathlib import Path

REPORT = ("Scanned", "Cleared", "FireChecked", "ChamberChanged", "FireTraced",
          "CombatChanged", "Removed", "Collect")
ENGAGED = {"StopAndFire", "Approach", "Reposition"}


TRACKING = ENGAGED | {"BackOff", "WaitForSight", "MoveToLastSeen", "CheckSurroundings"}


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
    if config.get("Weapons"):
        ops.extend(("Attack", "GunTick", "Fire"))
    split = config.get("SensorBySlot", False)
    timed = config.get("SensorTick", False)
    lod = config.get("PatrolLod", False)
    if timed:
        check(config["Sensor"], "센서 전체 계측 설정")
        ops.append("SensorTick")
        if lod:
            ops.append("Lod")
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
    last_shot, pursuits = {}, {}
    compact = config.get("EventBytes", 0) > 0
    skips = Counter()
    for key in keys:
        r, w = key
        check(len(periods[key]) == 1, f"수집 구간 누락 또는 중복 {key}")
        p = periods[key][0]
        check(int(p["tick"]) == 320 * w and float(p["seconds"]) == 5 * w, f"수집 시각 {key}")
        tanks = slots[key]
        check([int(s["slot"]) for s in tanks] == list(range(n)), f"전차 슬롯 {key}")
        check(all(s["near"] == str(i < config["Near"]) for i, s in enumerate(tanks)), f"배치 {key}")
        if "EarlyExit" in config:
            for column, option in (("wait_skips", "EarlyExit"), ("distant_skips", "SkipDistant")):
                values = [int(t[column]) for t in tanks]
                limit = (319 if w == 1 else 320) if lod and config[option] else 0
                check(all(0 <= v <= limit for v in values), f"생략 횟수 {key} {column}")
                skips[column] += sum(values)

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
            check(int(p["mismatches"]) == 0 and int(p["source"]) == len(source[key]), f"원본 대조 {key}")
            original = list(sequence(source[key]))
            if compact:
                expected = []
                for (i, tick, kind), row in zip(original, source[key]):
                    target = row["target_id"]
                    if kind in ("Combat", "Removed"):
                        old = pursuits.get((r, i))
                        new = target if kind == "Combat" and row["state"] in TRACKING else None
                        if old != new:
                            if old:
                                expected.append((i, tick, "Disengaged", old, 0))
                            if new:
                                check(new != "[Id:None]", f"교전 대상 누락 {key} #{i}")
                                expected.append((i, tick, "Engaged", new, 0))
                            pursuits[r, i] = new
                    if kind in ("Found", "Lost", "Reacquired", "Fired", "Removed"):
                        expected.append((i, tick, kind, target, int(row["shot_id"])))
                    else:
                        check(kind in ("Combat", "FireCheck", "Chamber"), f"원본 사건 종류 {kind}")
                actual = [(*item, e["target_id"], int(e["shot_id"])) for item, e in zip(received, events[key])]
                check(expected == actual, f"주요 사건 불일치 {key}")
            else:
                check(received == original, f"전차와 수신 사건 불일치 {key}")
        shooters = set()
        for i, tick, kind in received:
            if kind == "Fired":
                shooters.add(i)
                last_shot[r, i] = tick
                shots[r, i] += 1
        check(all(int(t["shots_total"]) == shots[r, i] for i, t in enumerate(tanks)), f"발사 누계 {key}")
        counts = dict(seen=sum(t["sight"] == "Visible" for t in tanks),
                      engaged=sum(t["state"] in ENGAGED for t in tanks),
                      patrol=sum(t["state"] == "Patrol" for t in tanks),
                      moving=sum(t["moving"] == "True" for t in tanks),
                      shooters=len(shooters), fired=sum(k == "Fired" for _, _, k in received),
                      events=len(received))
        if compact:
            recent = 0
            for i, tank in enumerate(tanks):
                active = tank["state"] in TRACKING
                last = last_shot.get((r, i), -1)
                check(tank["participating"] == str(active) and int(tank["last_shot_tick"]) == last,
                      f"교전 상태 또는 마지막 발사 불일치 {key} #{i}")
                if verify:
                    check(tank["engagement_target"] == (pursuits.get((r, i)) or "[Id:None]"),
                          f"교전 대상 불일치 {key} #{i}")
                if active and last >= 0 and 320 * w - last <= 3 * 64:
                    recent += 1
            counts["participating"] = sum(t["state"] in TRACKING for t in tanks)
            counts["recent_shooters"] = recent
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
        if config.get("Weapons"):
            check(ms["Fire"] <= ms["GunTick"] and int(data["Fire"]["calls"]) >= counts["fired"],
                  f"주포 계측 범위 {key}")
            ms["Weapons"] = ms["Attack"] + ms["GunTick"]
            totals["Weapons"] += ms["Weapons"]
        if timed:
            # The first sample follows binding. The report boundary belongs to the next window.
            check(int(data["SensorTick"]["calls"]) == n * (319 if w == 1 else 320),
                  f"센서 전체 호출 수 {key}")
            check(ms["SensorTick"] >= ms["Sensor"] + ms.get("Lod", 0), f"센서 계측 범위 {key}")
            if lod:
                check(int(data["Sensor"]["calls"]) <= int(data["Lod"]["calls"])
                      <= int(data["SensorTick"]["calls"]), f"LOD 판단 횟수 {key}")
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
    if compact:
        summary["event_kinds"] = Counter(e["kind"] for group in events.values() for e in group)
        if verify:
            summary["raw_events"] = sum(len(group) for group in source.values())
    if skips:
        summary["skips"] = skips
    if split:
        summary["sensor_by_placement"] = sensor_totals(results, config)
    return config, summary


def describe(config, summary):
    rows = summary["windows"]

    def span(k):
        values = [t[k] for t in rows]
        low, high = min(values), max(values)
        return str(low) if low == high else f"{low}~{high}"

    placement = "사방 분산" if config.get("Surround") else "한쪽 배치"
    lod = "적용" if config.get("PatrolLod") else "해제"
    lines = [f'{placement} / LOD {lod}    {config["Total"]}대, {config["Seconds"]}초 × {config["Repeats"]}회']
    if config.get("PatrolLod") and "skips" in summary:
        skips = summary["skips"]
        wait = f'{skips["wait_skips"]:,}회' if config["EarlyExit"] else "끔"
        distant = f'{skips["distant_skips"]:,}회' if config["SkipDistant"] else "끔"
        lines.append(f'대기 틱 조기 종료 {wait} / 초원거리 검사 기회 생략 {distant}')
    if "sensor_by_placement" in summary:
        near, far = (summary["sensor_by_placement"][k]["calls"] for k in ("near", "far"))
        lines.append(f'탐지 {near+far:,}회    근접 {near:,}회 / 순찰 배치 {far:,}회')
    means = summary["mean_ms_per_5s"]
    if "SensorTick" in means:
        lines.append(f'센서 전체 시간 {means["SensorTick"]:.2f} ms / 5초 평균')
    if "Weapons" in means:
        lines.append(f'AI 사격 {means["Weapons"]:.3f} ms / 5초 평균 '
                     f'(공격 판단·조준 {means["Attack"]:.3f} + 주포 {means["GunTick"]:.3f}, '
                     f'주포 중 발사 처리 {means["Fire"]:.3f})')
    verified = "보고 불일치 0건" if summary["verified"] else "보고 대조 꺼짐"
    if "Report" in means:
        lines.append(f'보고 {means["Report"]:.3f} ms / 5초 평균 (정기 수집 {means["Collect"]:.3f} ms 포함)')
    if "event_kinds" in summary:
        raw = f'원본 {summary["raw_events"]:,}건 / ' if summary["verified"] else ""
        lines.append(f'{raw}주요 사건 {summary["events"]:,}건 / 실제 발사 {summary["shots"]:,}발 / {verified}')
        lines.append(f'구간 종료 시 관측 {span("seen")}대 / 교전 참여 {span("participating")}대 '
                     f'/ 참여 중 최근 3초 발사 {span("recent_shooters")}대')
    else:
        lines.append(f'구간 종료 시 교전 {span("engaged")}대 / 발사 {summary["shots"]}발 / {verified}')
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
