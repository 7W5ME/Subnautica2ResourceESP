"""Read-only local-player inventory snapshot. Python 3, Windows x64, no extra packages.

Usage: python tools/snapshot_inventory.py <game-pid> [--output evidence/name.json]
A snapshot records current state only; it is not evidence of a pickup multiplier gain.
"""
import argparse
from collections import Counter
from datetime import datetime, timezone
import json
from pathlib import Path
import struct

from probe import Reader, k
from probe_visual import module_base


def all_objects(r, table):
    count = r.i(table + 0x24)
    if not 1000 < count < 5000000:
        raise RuntimeError("Unsupported object-table count")
    chunks = r.q(table + 0x10)
    for start in range(0, count, 65536):
        n = min(65536, count - start)
        block = r.read(r.q(chunks + (start // 65536) * 8), n * 24)
        for j in range(n):
            obj = struct.unpack_from("<Q", block, j * 24 + 8)[0]
            if not 65536 < obj < 0x7FFFFFFFFFFF:
                continue
            header = r.read(obj, 40)
            flags, index = struct.unpack_from("<Ii", header, 8)
            if index != start + j or flags & 0x30:
                continue
            yield obj, struct.unpack_from("<Q", header, 16)[0]


def outer_world(r, obj):
    seen = set()
    while 65536 < obj < 0x7FFFFFFFFFFF and obj not in seen and len(seen) < 16:
        seen.add(obj)
        if r.cls(obj) == "World":
            return obj
        obj = r.q(obj + 0x20)
    return 0


def array(r, address, limit):
    data, count, capacity = struct.unpack("<Qii", r.read(address, 16))
    if count < 0 or count > limit or capacity < count or capacity > limit * 4:
        raise RuntimeError(f"Invalid array at {address:#x}: {count}/{capacity}")
    if count and not 65536 < data < 0x7FFFFFFFFFFF:
        raise RuntimeError(f"Invalid array pointer at {address:#x}")
    return data, count, capacity


def snapshot(r, base):
    for pool, objects in ((0xC43EE00, 0xC50D250), (0xC445E00, 0xC514250)):
        r.pool = base + pool
        r.names.clear()
        if r.fname(0) == "None":
            table = base + objects
            break
    else:
        raise RuntimeError("Unsupported name-pool profile")

    class_names, props = {}, {}
    inventories, storages, players = [], [], []
    for obj, cp in all_objects(r, table):
        cn = class_names.setdefault(cp, r.name(cp))
        if cn == "UWEInventoryComponent":
            inventories.append((obj, cp))
        elif cn == "UWEInventoryStorage":
            storages.append((obj, cp))
        elif "PlayerController" in cn:
            p = props.setdefault(cp, r.props(cp))
            player = r.q(obj + p.get("Player", 0x378))
            if "LocalPlayer" not in r.cls(player):
                continue
            pawn = r.q(obj + p.get("Pawn", 0x318))
            level = r.q(obj + 0x20)
            world = r.q(level + 0xC0)
            if pawn > 65536 and r.cls(world) == "World":
                players.append((obj, pawn, world))
    if len(players) != 1:
        raise RuntimeError(f"Expected exactly one active local player; found {len(players)}")
    controller, pawn, world = players[0]
    candidates = [(o, cp) for o, cp in inventories if r.q(o + 0x20) == pawn]
    if len(candidates) != 1:
        raise RuntimeError(f"Expected one pawn inventory; found {len(candidates)}")
    inventory, cp = candidates[0]
    p = props.setdefault(cp, r.props(cp))
    if "InventoryId" not in p or "MaxItems" not in p:
        raise RuntimeError("Pawn inventory fields unavailable")
    inventory_id = r.i(inventory + p["InventoryId"])
    max_items = r.i(inventory + p["MaxItems"])
    if inventory_id < 0:
        raise RuntimeError("Pawn inventory ID invalid")

    rows, sources, seen_ids = [], [], set()
    for storage, cp in storages:
        if outer_world(r, storage) != world:
            continue
        p = props.setdefault(cp, r.props(cp))
        if "StorageContainers" not in p:
            continue
        containers, n, _ = array(r, storage + p["StorageContainers"], 4096)
        raw = r.read(containers, n * 0x38)
        if not any(struct.unpack_from("<i", raw, i * 0x38)[0] == inventory_id for i in range(n)):
            continue
        data, count, cap = array(r, storage + 0x410, 8192)
        body = r.read(data, count * 0x40)
        source_rows = 0
        for i in range(count):
            offset = i * 0x40
            owner = struct.unpack_from("<i", body, offset + 0x0C)[0]
            if owner != inventory_id:
                continue
            item_id = body[offset + 0x10:offset + 0x20].hex()
            if item_id in seen_ids:
                raise RuntimeError("Duplicate item IDs across storage snapshots; retry after inventory settles")
            seen_ids.add(item_id)
            item_type = struct.unpack_from("<Q", body, offset + 0x20)[0]
            quantity = struct.unpack_from("<i", body, offset + 0x28)[0]
            if not 0 < quantity <= 1000000 or item_type < 65536:
                raise RuntimeError("Invalid item row; retry after inventory settles")
            rows.append({"address": hex(data + offset), "item_id": item_id,
                         "type": hex(item_type), "type_name": r.name(item_type),
                         "count": quantity, "raw": body[offset:offset + 0x40].hex()})
            source_rows += 1
        sources.append({"storage": hex(storage), "items_address": hex(data), "items_offset": "0x410",
                        "stride": "0x40", "array_count": count, "array_capacity": cap,
                        "player_rows": source_rows})
    if not sources:
        raise RuntimeError("Current-world storage for pawn inventory not found")
    totals, instances = Counter(), Counter()
    for row in rows:
        totals[row["type_name"]] += row["count"]
        instances[row["type_name"]] += 1
    return {"time": datetime.now(timezone.utc).isoformat(), "scope": "Current state snapshot only; not proof of multiplier gain.",
            "base": hex(base), "controller": hex(controller), "pawn": hex(pawn), "world": hex(world),
            "inventory": hex(inventory), "inventory_id": inventory_id, "max_items": max_items,
            "total_units": sum(totals.values()), "item_instances": len(rows),
            "types": [{"type_name": name, "total_count": count, "instances": instances[name]}
                      for name, count in sorted(totals.items())],
            "count_above_one": [row for row in rows if row["count"] > 1], "sources": sources, "rows": rows}


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("pid", type=int)
    ap.add_argument("--output", default="evidence/pickup-inventory-before.json")
    args = ap.parse_args()
    root = Path(__file__).resolve().parents[1]
    output = (root / args.output).resolve()
    if not output.is_relative_to(root) or output.suffix.lower() != ".json":
        raise ValueError("Output must be a JSON path inside this project")
    r = Reader(args.pid)
    try:
        result = snapshot(r, module_base(args.pid))
        result["pid"] = args.pid
        output.parent.mkdir(parents=True, exist_ok=True)
        output.write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf8")
        print(json.dumps({"evidence": str(output), "inventory_id": result["inventory_id"],
                          "item_instances": result["item_instances"], "total_units": result["total_units"],
                          "count_above_one": [{"type_name": row["type_name"], "count": row["count"]}
                                              for row in result["count_above_one"]], "scope": result["scope"]},
                         ensure_ascii=False))
    finally:
        k.CloseHandle(r.h)


if __name__ == "__main__":
    main()
