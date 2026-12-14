r"""Continuous read-only dash monitor. Appends each detected dash immediately.

Run in the background while the game is active:
python work/Subnautica2ResourceESP-open/tools/monitor_dash.py <pid> --target 25
Each burst that sustains >1400 cm/s is written to evidence/move-travel-test.json
as soon as it ends, so the latest result can be read without stopping the tool.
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
        if "PlayerController" not in r.name(cp):
            continue
        props = r.props(cp)
        player = r.q(obj + props.get("Player", 0x378))
        if "LocalPlayer" not in r.cls(player):
            continue
        pawn = r.q(obj + props.get("Pawn", 0x318))
        if pawn > 65536:
            return pawn
    return 0


def position(r, pawn):
    root = r.q(pawn + 0x1C0)
    if root < 65536:
        return None
    x, y, z = struct.unpack("<ddd", r.read(root + 0x220, 24))
    if not all(math.isfinite(v) and abs(v) < 1e9 for v in (x, y, z)):
        return None
    return (x, y, z)


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("pid", type=int)
    ap.add_argument("--target", type=float, default=0)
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
        pawn = 0
        events, last = [], None
        prev_t = prev_pos = None
        burst, hot = None, 0
        out = ROOT / "evidence" / "move-travel-test.json"
        while True:
            if pawn == 0:
                pawn = local_pawn(r, go)
                if pawn == 0:
                    time.sleep(1)
                    continue
            p = position(r, pawn)
            if p is None:
                pawn = 0
                time.sleep(0.5)
                continue
            t = time.monotonic()
            if p is None:
                time.sleep(1 / 60)
                continue
            if prev_pos is not None:
                dt = t - prev_t
                if dt > 0:
                    step = math.sqrt(sum((p[i] - prev_pos[i]) ** 2 for i in range(3)))
                    speed = step / dt
                    if 0 < step <= 8000:
                        if speed >= 1400:
                            hot += 1
                            if burst is None and hot >= 2:
                                burst = {"start": t, "peak": speed, "last": t, "distance": step}
                            elif burst is not None:
                                burst["peak"] = max(burst["peak"], speed)
                                burst["last"] = t
                                burst["distance"] += step
                        elif burst is not None:
                            ended = speed < max(400, burst["peak"] * 0.3) and t - burst["last"] > 0.12
                            if ended or t - burst["start"] > 1.5:
                                distance = burst["distance"] / 100
                                events.append({"time": datetime.now(timezone.utc).isoformat(),
                                               "peak_cm_s": burst["peak"], "duration_s": burst["last"] - burst["start"],
                                               "distance_m": distance,
                                               "matches_target": bool(args.target > 0 and abs(distance - args.target) <= max(0.5, args.target * 0.15))})
                                events = events[-20:]
                                out.write_text(json.dumps({"updated": datetime.now(timezone.utc).isoformat(),
                                                           "pid": args.pid, "pawn": hex(pawn), "target_m": args.target,
                                                           "dashes": events}, ensure_ascii=False, indent=2), encoding="utf8")
                                burst = None
                        else:
                            hot = 0
                    else:
                        hot = 0
            prev_t, prev_pos = t, p
            time.sleep(1 / 60)
    finally:
        k.CloseHandle(r.h)


if __name__ == "__main__":
    main()
