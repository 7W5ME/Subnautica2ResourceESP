r"""Read-only local-player movement / dash field probe.

Reports UWEMovementAttributeSet base/current values, the character movement
component's replicated speed fields and every dash gameplay ability owned by
the pawn. Writes evidence/move-fields.json inside the project.
"""
import json
import re
import struct
import sys
from pathlib import Path

from probe import Reader, k
from probe_visual import module_base
from snapshot_inventory import all_objects


def fields(r, obj):
    cp = r.q(obj + 16)
    out, seen = {}, set()
    while cp and cp not in seen and len(seen) < 32:
        seen.add(cp)
        f = r.q(cp + 0x50)
        fs = set()
        while f and f not in fs and len(fs) < 2000:
            fs.add(f)
            name = r.fname(r.u(f + 0x20))
            off = r.i(f + 0x44)
            if name and name not in out:
                raw = r.read(obj + off, 16)
                out[name] = {
                    "offset": off, "hex": hex(off), "raw": raw.hex(),
                    "float": struct.unpack_from("<f", raw)[0],
                    "double": struct.unpack_from("<d", raw)[0],
                    "attr_base": struct.unpack_from("<f", raw, 8)[0],
                    "attr_current": struct.unpack_from("<f", raw, 12)[0],
                }
            f = r.q(f + 0x18)
        cp = r.q(cp + 0x40)
    return out


def main():
    pid = int(sys.argv[1])
    r = Reader(pid)
    try:
        base = module_base(pid)
        for pool, table in ((0xC43EE00, 0xC50D250), (0xC445E00, 0xC514250)):
            r.pool = base + pool
            r.names.clear()
            if r.fname(0) == "None":
                go = base + table
                break
        else:
            raise RuntimeError("Unsupported name pool layout")
        objects = list(all_objects(r, go))
        players = []
        for obj, cp in objects:
            cn = r.name(cp)
            if "PlayerController" not in cn:
                continue
            props = r.props(cp)
            local = r.q(obj + props.get("Player", 0x378))
            if "LocalPlayer" not in r.cls(local):
                continue
            pawn = r.q(obj + props.get("Pawn", 0x318))
            if pawn > 65536:
                players.append((obj, pawn))
        if len(players) != 1:
            raise RuntimeError("Expected one local player, found %d" % len(players))
        controller, pawn = players[0]
        pawn_cp = r.q(pawn + 16)
        props = r.props(pawn_cp)
        movement = r.q(pawn + props["CharacterMovement"]) if "CharacterMovement" in props else 0
        linked = []
        for obj, cp in objects:
            if r.q(obj + 32) != pawn:
                continue
            cn = r.name(cp)
            if re.search("MovementAttribute|Dash|CharacterMovement", cn, re.I):
                linked.append({"ptr": hex(obj), "class": cn, "name": r.name(obj),
                               "fields": fields(r, obj)})
        out = {
            "pid": pid, "base": hex(base), "pawn": hex(pawn), "pawn_class": r.cls(pawn),
            "controller": hex(controller), "movement": hex(movement),
            "movement_class": r.cls(movement) if movement else "",
            "movement_fields": fields(r, movement) if movement > 65536 else {},
            "linked": linked,
        }
        path = Path(__file__).resolve().parents[1] / "evidence" / "move-fields.json"
        path.write_text(json.dumps(out, ensure_ascii=False, indent=2), encoding="utf8")
        print(json.dumps({
            "evidence": str(path),
            "movement_class": out["movement_class"],
            "speed_fields": {k2: v for k2, v in out["movement_fields"].items()
                             if re.search("speed|sprint|swim|walk|dash|accel|brake|multiplier", k2, re.I)},
            "linked": [{"class": e["class"], "name": e["name"],
                        "dash": {k2: v for k2, v in e["fields"].items()
                                 if re.search("dash|speed|duration|accel|distance", k2, re.I)}}
                       for e in linked if not e["name"].startswith("Default__")],
        }, ensure_ascii=False, indent=1))
    finally:
        k.CloseHandle(r.h)


if __name__ == "__main__":
    main()
