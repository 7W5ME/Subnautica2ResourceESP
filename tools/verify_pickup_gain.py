r"""Read-only verification of one real pickup against local inventory snapshots.

Python 3 / Windows x64; no external dependencies. While it waits, left-click
one resource and avoid crafting, consuming, dropping, or moving inventory.
Run from E:\DSH-G:
python work/Subnautica2ResourceESP-open/tools/verify_pickup_gain.py PID --timeout 180
"""
import argparse
from collections import Counter
from datetime import datetime, timezone
import json
from pathlib import Path
import time

from probe import Reader, k
from probe_visual import module_base
from snapshot_inventory import snapshot


ROOT = Path(__file__).resolve().parents[1]


def status():
    for _ in range(5):
        try:
            return json.loads((ROOT / "status.json").read_text(encoding="utf-8-sig"))
        except (OSError, ValueError):
            time.sleep(0.1)
    raise RuntimeError("Cannot read ESP runtime status")


def assess(before, after, initial, final):
    b = Counter({r["type_name"]: r["total_count"] for r in before["types"]})
    a = Counter({r["type_name"]: r["total_count"] for r in after["types"]})
    delta = {name: a[name] - b[name] for name in a.keys() | b.keys() if a[name] != b[name]}
    event_delta = final["economy"]["hits"] - initial["economy"]["hits"]
    added = final["economy"]["last_after"]
    wanted = initial["economy"]["multiplier"]
    same_player = all(before[key] == after[key] for key in ("pid", "world", "pawn", "inventory", "inventory_id"))
    same_config = (initial["pid"] == final["pid"] == before["pid"] and
                   final["economy"]["pickup_applied"] and final["economy"]["pickup_enabled"] and
                   initial["economy"]["multiplier"] == final["economy"]["multiplier"])
    unchanged_existing = {r["item_id"] for r in before["rows"]}.issubset({r["item_id"] for r in after["rows"]})
    isolated = same_player and same_config and event_delta == 1 and len(delta) == 1 and unchanged_existing
    actual = next(iter(delta.values())) if len(delta) == 1 else 0
    matches = isolated and actual == added and actual > 0 and actual <= wanted
    return {"passed": matches and actual == wanted, "inventory_gain_matches_native_successes": matches,
            "full_multiplier_verified": matches and actual == wanted,
            "scope": "One observed pickup event, compared with actual local inventory; no save/reload test.",
            "same_player": same_player, "same_configuration": same_config,
            "existing_items_retained": unchanged_existing, "pickup_events": event_delta,
            "configured_multiplier": wanted, "native_add_successes": added,
            "actual_type_deltas": delta, "partial_gain": matches and actual < wanted,
            "before_total_units": before["total_units"], "after_total_units": after["total_units"]}


def write(name, value):
    path = ROOT / "evidence" / name
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2), encoding="utf8")


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("pid", type=int)
    ap.add_argument("--timeout", type=float, default=180)
    args = ap.parse_args()
    r = Reader(args.pid)
    try:
        initial = status()
        e = initial["economy"]
        if initial["pid"] != args.pid or not e["pickup_applied"] or not e["pickup_enabled"] or e["multiplier"] <= 1:
            raise RuntimeError("Expected connected ESP with an active multiplier above one")
        before = snapshot(r, module_base(args.pid))
        before["pid"] = args.pid
        if status()["economy"]["hits"] != e["hits"]:
            raise RuntimeError("Pickup happened during baseline capture; rerun for an isolated event")
        write("pickup-gain-before.json", before)
        print(json.dumps({"state": "waiting_for_one_left_click_resource_pickup", "multiplier": e["multiplier"],
                          "before_units": before["total_units"], "baseline_hits": e["hits"]}), flush=True)
        deadline = time.monotonic() + max(1, args.timeout)
        while time.monotonic() < deadline:
            final = status()
            if final["pid"] != args.pid:
                raise RuntimeError("ESP disconnected or changed game process")
            if final["economy"]["hits"] > e["hits"]:
                time.sleep(0.5)
                after = snapshot(r, module_base(args.pid))
                after["pid"] = args.pid
                latest = status()
                if latest["economy"]["hits"] != final["economy"]["hits"]:
                    final = latest
                report = assess(before, after, initial, final)
                report["time"] = datetime.now(timezone.utc).isoformat()
                report["before_status"] = initial["economy"]
                report["after_status"] = final["economy"]
                write("pickup-gain-after.json", after)
                write("pickup-gain-test.json", report)
                print(json.dumps(report, ensure_ascii=False), flush=True)
                return 0 if report["passed"] else 1
            time.sleep(0.25)
        report = {"passed": False, "state": "awaiting_manual_pickup", "pickup_events": 0,
                  "reason": "No pickup event occurred during the observation window; actual gain remains unverified.",
                  "configured_multiplier": e["multiplier"], "baseline_hits": e["hits"]}
        write("pickup-gain-test.json", report)
        print(json.dumps(report), flush=True)
        return 2
    finally:
        k.CloseHandle(r.h)


if __name__ == "__main__":
    raise SystemExit(main())
