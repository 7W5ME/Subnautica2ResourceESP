r"""Read-only measurement of walking/swim speed and one dash travel distance.

Run from the workspace root while the game is in a save with the ESP connected:
python work/Subnautica2ResourceESP-open/tools/verify_move_travel.py <pid> --seconds 25
Walk or swim straight for a few seconds, then dash once. The tool samples the
local pawn root at ~60 Hz, reports sustained speed quantiles and the dash burst
displacement, and writes evidence/move-travel-test.json.
"""
import argparse
import json
import math
import struct
import sys
import time
from datetime import datetime, timezone
from pathlib import Path

from probe import Reader, k
from probe_visual import module_base
from snapshot_inventory import all_objects


ROOT = Path(__file__).resolve().parents[1]


def local_pawn(r, table):
    for obj, cp in all_objects(r, table):
        cn = r.name(cp)
        if "PlayerController" not in cn:
            continue
        props = r.props(cp)
        player = r.q(obj + props.get("Player", 0x378))
        if "LocalPlayer" not in r.cls(player):
            continue
        pawn = r.q(obj + props.get("Pawn", 0x318))
        if pawn > 65536:
            return pawn
    raise RuntimeError("Local player pawn not found")


def position(r, pawn):
    root = r.q(pawn + 0x1C0)
    if root < 65536:
        return None
    b = r.read(root + 0x220, 24)
    x, y, z = struct.unpack("<ddd", b)
    if not all(math.isfinite(v) and abs(v) < 1e9 for v in (x, y, z)):
        return None
    return (x, y, z)


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("pid", type=int)
    ap.add_argument("--seconds", type=float, default=25)
    ap.add_argument("--dash-target", type=float, default=0)
    args = ap.parse_args()
    r = Reader(args.pid)
    try:
        base = module_base(args.pid)
        for pool, table in ((0xC43EE00, 0xC50D250), (0xC445E00, 0xC514250)):
            r.pool = base + pool
            r.names.clear()
            if r.fname(0) == "None":
                go = base + table
                break
        else:
            raise RuntimeError("Unsupported name pool layout")
        pawn = local_pawn(r, go)
        samples = []
        deadline = time.monotonic() + max(3, args.seconds)
        while time.monotonic() < deadline:
            p = position(r, pawn)
            t = time.monotonic()
            if p is not None:
                samples.append((t, p))
            time.sleep(1 / 60)
    finally:
        k.CloseHandle(r.h)

    speeds, points = [], []
    for i in range(1, len(samples)):
        dt = samples[i][0] - samples[i - 1][0]
        if dt <= 0:
            continue
        dx = samples[i][1][0] - samples[i - 1][1][0]
        dy = samples[i][1][1] - samples[i - 1][1][1]
        dz = samples[i][1][2] - samples[i - 1][1][2]
        step = math.sqrt(dx * dx + dy * dy + dz * dz)
        speed = step / dt
        # Teleports and respawns jump tens of metres in one sample; keep them
        # out of the dash statistics instead of treating them as a burst.
        if step > 8000:
            speeds.append((samples[i][0], 0.0))
            continue
        points.append((samples[i][0], samples[i][1], step))
        speeds.append((samples[i][0], speed))

    def quantile(values, q):
        if not values:
            return 0.0
        ordered = sorted(values)
        return ordered[min(len(ordered) - 1, int(q * (len(ordered) - 1)))]

    steady = [v for _, v in speeds if 50 <= v <= 1350]
    walking = {"median_cm_s": quantile(steady, 0.5), "p90_cm_s": quantile(steady, 0.9),
               "median_m_s": quantile(steady, 0.5) / 100}

    # A dash is a short burst far above walk/swim speed (vanilla peak ~2000 cm/s;
    # sprint swim stays well below 1400 cm/s). Require two consecutive samples.
    bursts, current, hot = [], None, 0
    for t, v in speeds:
        if v >= 1400:
            hot += 1
            if current is None and hot >= 2:
                current = {"start": t, "peak": v, "last": t}
            elif current is not None:
                current["peak"] = max(current["peak"], v)
                current["last"] = t
        elif current is not None:
            hot = 0
            ended = v < max(400, current["peak"] * 0.3) and t - current["last"] > 0.12
            if ended or t - current["start"] > 1.5:
                bursts.append(current)
                current = None
        else:
            hot = 0
    if current is not None:
        bursts.append(current)
    dash = None
    if bursts:
        b = max(bursts, key=lambda q: q["peak"])
        # Sum the path length inside the burst so endpoint jumps cannot inflate it.
        distance = sum(step for t, _, step in points if b["start"] <= t <= b["last"] + 0.15) / 100
        dash = {"peak_cm_s": b["peak"], "duration_s": max(0.0, b["last"] - b["start"]),
                "distance_m": distance}

    target = args.dash_target
    report = {
        "time": datetime.now(timezone.utc).isoformat(), "pid": args.pid, "pawn": hex(pawn),
        "samples": len(samples), "scope": "Observed travel only; one straight walk/swim and one dash.",
        "walking": walking, "dash": dash,
        "dash_target_m": target,
        "dash_matches_target": bool(dash and target > 0 and abs(dash["distance_m"] - target) <= max(0.5, target * 0.15)),
        "dash_detected": dash is not None,
    }
    out = ROOT / "evidence" / "move-travel-test.json"
    out.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf8")
    print(json.dumps(report, ensure_ascii=False))
    return 0 if (samples and (dash is not None or target == 0)) else 2


if __name__ == "__main__":
    raise SystemExit(main())
