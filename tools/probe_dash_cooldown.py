r"""Read-only dash cooldown discovery.

Lists GA_FinsDash_C cooldown-related properties and every GE_*Dash*Cooldown*
object (class default and live instances) with raw values, so the writable
duration field can be chosen from evidence rather than guessed.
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
                out[name] = {"offset": off, "hex": hex(off), "raw": r.read(obj + off, 16).hex()}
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
            raise RuntimeError("Unsupported layout")
        objects = list(all_objects(r, go))
        pawn = None
        for obj, cp in objects:
            if "PlayerController" not in r.name(cp):
                continue
            props = r.props(cp)
            if "LocalPlayer" not in r.cls(r.q(obj + props.get("Player", 0x378))):
                continue
            pawn = r.q(obj + props.get("Pawn", 0x318))
            break
        result = {"pid": pid, "pawn": hex(pawn) if pawn else None, "dash": [], "cooldown_objects": []}
        for obj, cp in objects:
            cn = r.name(cp)
            nm = r.name(obj)
            if cn == "GA_FinsDash_C" and (pawn is None or r.q(obj + 32) == pawn):
                result["dash"].append({"ptr": hex(obj), "name": nm,
                                       "fields": {k2: v for k2, v in fields(r, obj).items()
                                                  if re.search("cool|duration|charge|cost|cooldown", k2, re.I)}})
            if re.search("Dash.*Cooldown|Cooldown.*Dash", cn, re.I) or re.search("Dash.*Cooldown|Cooldown.*Dash", nm, re.I):
                props = fields(r, obj)
                picked = {}
                for name, value in props.items():
                    if re.search("duration|magnitude|time|cool", name, re.I):
                        raw = bytes.fromhex(value["raw"])
                        picked[name] = dict(value)
                        picked[name]["float0"] = struct.unpack_from("<f", raw, 0)[0]
                        picked[name]["float4"] = struct.unpack_from("<f", raw, 4)[0]
                        picked[name]["float8"] = struct.unpack_from("<f", raw, 8)[0]
                result["cooldown_objects"].append({"ptr": hex(obj), "class": cn, "name": nm, "fields": picked})
        out = Path(__file__).resolve().parents[1] / "evidence" / "dash-cooldown-probe.json"
        out.write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf8")
        print(json.dumps({"evidence": str(out), "dash": result["dash"],
                          "cooldown_objects": result["cooldown_objects"]}, ensure_ascii=False, indent=1))
    finally:
        k.CloseHandle(r.h)


if __name__ == "__main__":
    main()
