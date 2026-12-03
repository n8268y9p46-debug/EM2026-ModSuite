"""Assign legacy disband snapshots to an unambiguous local career. Preview unless --apply."""
import argparse
import json
import os
from pathlib import Path
import uuid

import msgpack


def unpack(path):
    return msgpack.unpackb(path.read_bytes(), raw=False, strict_map_key=False)


def career_key(meta):
    cloud_id = meta[13] if len(meta) > 13 else None
    if cloud_id:
        return cloud_id
    start = meta[12] if len(meta) > 12 else None
    if hasattr(start, "seconds") and hasattr(start, "nanoseconds"):
        # .NET DateTime epoch (0001-01-01) -> Unix epoch (1970-01-01) offset in 100ns ticks
        ticks = 621355968000000000 + start.seconds * 10_000_000 + start.nanoseconds // 100
        return f"local_{ticks}"
    return "local"


def migrate(saves, legacy, apply=False):
    rows = json.loads(legacy.read_text(encoding="utf-8-sig"))
    slots = {}
    for path in sorted(saves.glob("*/SlotData.mpack")):
        meta = unpack(path.with_name("SlotMeta.mpack"))
        if meta[0] != path.parent.name:
            raise ValueError(f"Slot metadata does not match {path}")
        career = career_key(meta)
        if any(ch in '<>:"/\\|?*' or ord(ch) < 32 for ch in career):
            raise ValueError(f"Invalid career identifier in {path}")
        data = unpack(path)
        slots[path.parent] = (career, {t[0]: (t[14], t[15]) for t in data[10]},
                              {p[0] for p in data[9]})
    by_file = {}
    seen = set()
    for row in rows:
        team = row["TeamId"]
        if team in seen:
            raise ValueError(f"Duplicate legacy record for {team}")
        seen.add(team)
        players = set(row.get("FullSquad") or row.get("AffectedPlayerIds") or [])
        candidates = []
        for folder, (career, teams, player_ids) in slots.items():
            if team in teams and not any(teams[team]) and players and players <= player_ids:
                candidates.append(folder / "EM.ModSuite" / f"disbanded_{career}.json")
        if len(candidates) != 1:
            print(f"Unassigned {team}: {len(candidates)} candidate careers")
            continue
        by_file.setdefault(candidates[0], []).append(row)
    for dest, records in by_file.items():
        if dest.exists():
            print(f"Existing career journal preserved: {dest}")
            continue
        print(f"{dest}: {len(records)} records ({', '.join(r['TeamId'] for r in records)})")
        if apply:
            dest.parent.mkdir(exist_ok=True)
            temp = dest.with_suffix(f".{uuid.uuid4().hex}.tmp")
            try:
                with temp.open("x", encoding="utf-8") as f:
                    json.dump(records, f, ensure_ascii=False, indent=2)
                    f.flush()
                    os.fsync(f.fileno())
                # Atomic no-overwrite publication, including concurrent invocations.
                os.link(temp, dest)
            finally:
                temp.unlink(missing_ok=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("saves", type=Path)
    parser.add_argument("legacy", type=Path)
    parser.add_argument("--apply", action="store_true")
    args = parser.parse_args()
    migrate(args.saves, args.legacy, args.apply)

