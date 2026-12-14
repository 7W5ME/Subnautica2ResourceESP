r"""Read-only interaction-distance discovery for the local player.

Dumps interactor components owned by the pawn/controller and every float that
looks like a reach/trace distance, so the long-arm toggle targets a real field.
"""
import json
import re
import struct
import sys
from pathlib import Path

from probe import Reader, k
from probe_visual import module_base
from snapshot_inventory import all_objects


def outer_chain(r, obj, limit=8):
    seen = []
    while 65536 < obj < 0x7FFFFFFFFFFF and len(seen) < limit:
        seen.append(obj)
        obj = r.q(obj + 0x20)
    return seen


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
        pawn = controller = None
        for obj, cp in objects:
            cn = r.name(cp)
            if "PlayerController" not in cn:
                continue
            props = r.props(cp)
            if "LocalPlayer" not in r.cls(r.q(obj + props.get("Player", 0x378))):
                continue
            controller = obj
            pawn = r.q(obj + props.get("Pawn", 0x318))
            break
        result = {"pid": pid, "pawn": hex(pawn) if pawn else None, "controller": hex(controller) if controller else None,
                  "candidates": [], "distance_classes": {}}
        for obj, cp in objects:
            cn = r.name(cp)
            nm = r.name(obj)
            if not re.search("interact|reach|grab|pickup", cn + " " + nm, re.I):
                continue
            chain = outer_chain(r, obj)
            if pawn and pawn not in chain and controller and controller not in chain:
                continue
            if (r.u(obj + 8) & 0x30) != 0 or nm.startswith("Default__"):
                continue
            props = fields(r, obj)
            picked = {}
            for name, value in props.items():
                if re.search("distance|range|radius|length|reach|trace|interact|distance|cm", name, re.I):
                    raw = bytes.fromhex(value["raw"])
                    picked[name] = dict(value)
                    picked[name]["float0"] = struct.unpack_from("<f", raw, 0)[0]
                    picked[name]["float4"] = struct.unpack_from("<f", raw, 4)[0]
                    picked[name]["double0"] = struct.unpack_from("<d", raw, 0)[0]
            if picked:
                result["candidates"].append({"ptr": hex(obj), "class": cn, "name": nm, "outer": hex(r.q(obj + 32)),
                                             "outer_name": r.name(r.q(obj + 32)), "fields": picked})
            if cn not in result["distance_classes"]:
                result["distance_classes"][cn] = {n2: v for n2, v in props.items()
                                                  if re.search("distance|range|radius|length|reach|trace", n2, re.I)}
        out = Path(__file__).resolve().parents[1] / "evidence" / "interaction-probe.json"
        out.write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf8")
        print(json.dumps({"evidence": str(out), "candidates": result["candidates"],
                          "distance_classes": result["distance_classes"]}, ensure_ascii=False, indent=1))
    finally:
        k.CloseHandle(r.h)


if __name__ == "__main__":
    main()
