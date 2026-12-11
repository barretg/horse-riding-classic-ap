"""Dump every NPCDialogue in the game to JSON, for building the npcsanity table.

Release builds strip MonoBehaviour typetrees, so the dialogue's own fields are
not parsed by name (PLAN.md Appendix C). Instead every string and every object
reference in the raw data is listed in file order. That is enough to see what an
NPC says, which events it fires, and which variant replaces it afterwards.

Run:  python tools/dump_npcs.py
Set HRC_DATA to the game's "Horse Riding Classic_Data" folder if it is elsewhere.
"""
import json
import os
import struct
import sys
from collections import Counter

import UnityPy

UnityPy.config.FALLBACK_UNITY_VERSION = "6000.0.58f2"

DATA = os.environ.get(
    "HRC_DATA",
    r"F:\SteamLibrary\steamapps\common\Horse Riding Classic\Horse Riding Classic_Data"
    if os.name == "nt" else
    "/mnt/win/f/SteamLibrary/steamapps/common/Horse Riding Classic"
    "/Horse Riding Classic_Data")
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "tools", "npc_dump.json")

SCENES = [f"level{n}" for n in range(6, 16)]
TARGET = "NPCDialogue"

# PPtr m_GameObject (12), m_Enabled plus align (4), PPtr m_Script (12).
HEADER = struct.Struct("<iqB3xiq")
PPTR = struct.Struct("<iq")


def read_string(raw, offset):
    """The aligned, length-prefixed string at offset and its end, or None."""
    if offset + 4 > len(raw):
        return None
    length = struct.unpack_from("<i", raw, offset)[0]
    start = offset + 4
    if length <= 0 or start + length > len(raw):
        return None
    try:
        text = raw[start:start + length].decode("utf-8")
    except UnicodeDecodeError:
        return None
    if not all(c.isprintable() or c in "\r\n\t" for c in text):
        return None
    end = (start + length + 3) & ~3
    if any(raw[start + length:end]):
        return None
    return text, end


def scan_fields(raw, offset, objects):
    """Every string and every reference to a known object, in file order."""
    strings, refs = [], []
    while offset + 4 <= len(raw):
        # References first: a fileID of 0 can never start a string.
        if offset + PPTR.size <= len(raw):
            file_id, path_id = PPTR.unpack_from(raw, offset)
            if file_id == 0 and path_id in objects:
                refs.append(path_id)
                offset += PPTR.size
                continue
        found = read_string(raw, offset)
        if found:
            strings.append(found[0])
            offset = found[1]
            continue
        offset += 4
    return strings, refs


def rotate(q, v):
    """Rotate v by the unit quaternion q = (x, y, z, w)."""
    x, y, z, w = q
    tx = 2 * (y * v[2] - z * v[1])
    ty = 2 * (z * v[0] - x * v[2])
    tz = 2 * (x * v[1] - y * v[0])
    return (v[0] + w * tx + y * tz - z * ty,
            v[1] + w * ty + z * tx - x * tz,
            v[2] + w * tz + x * ty - y * tx)


class Scene:
    """One level file: hierarchy paths, active state and world positions."""

    def __init__(self, path, scripts):
        assets = UnityPy.load(path).assets[0]
        self.objects = assets.objects
        self._externals = assets.externals
        self._scripts = scripts
        self._game_objects = {}
        self._transforms = {}
        self._transform_of = {}

        for path_id, obj in self.objects.items():
            if obj.type.name == "GameObject":
                self._game_objects[path_id] = obj.read()
            elif obj.type.name in ("Transform", "RectTransform"):
                transform = obj.read()
                self._transforms[path_id] = transform
                self._transform_of[transform.m_GameObject.m_PathID] = path_id

    def script_name(self, raw):
        _, _, _, file_id, path_id = HEADER.unpack_from(raw)
        if file_id == 0:
            return None
        external = os.path.basename(self._externals[file_id - 1].path)
        return self._scripts(external).get(path_id)

    def _chain(self, game_object_id):
        """Transforms from the object up to its scene root."""
        current = self._transform_of.get(game_object_id, 0)
        while current in self._transforms:
            transform = self._transforms[current]
            yield transform
            current = transform.m_Father.m_PathID

    def path(self, game_object_id):
        names = [self._game_objects[t.m_GameObject.m_PathID].m_Name
                 for t in self._chain(game_object_id)]
        return "/".join(reversed(names))

    def active(self, game_object_id):
        return all(self._game_objects[t.m_GameObject.m_PathID].m_IsActive
                   for t in self._chain(game_object_id))

    def position(self, game_object_id):
        """World position, rotation included. PLAN.md 1.9 has why it matters."""
        point = (0.0, 0.0, 0.0)
        for t in self._chain(game_object_id):
            s, q, p = t.m_LocalScale, t.m_LocalRotation, t.m_LocalPosition
            x, y, z = rotate((q.x, q.y, q.z, q.w),
                             (point[0] * s.x, point[1] * s.y, point[2] * s.z))
            point = (x + p.x, y + p.y, z + p.z)
        return [round(c, 1) for c in point]

    def describe(self, path_id):
        """A referenced object as "Type path", or "Script path" for components."""
        obj = self.objects[path_id]
        kind = obj.type.name
        if path_id in self._game_objects:
            return f"GameObject {self.path(path_id)}"
        if kind == "MonoBehaviour":
            raw = obj.get_raw_data()
            owner = HEADER.unpack_from(raw)[1]
            return f"{self.script_name(raw) or kind} {self.path(owner)}"
        data = obj.read()
        owner = getattr(data, "m_GameObject", None)
        if owner is not None:
            return f"{kind} {self.path(owner.m_PathID)}"
        return f"{kind} {getattr(data, 'm_Name', '')}"


def script_loader():
    """Path id to class name for each assets file, loaded once on demand."""
    cache = {}

    def load(name):
        if name not in cache:
            assets = UnityPy.load(os.path.join(DATA, name)).assets[0]
            cache[name] = {pid: obj.read().m_ClassName
                           for pid, obj in assets.objects.items()
                           if obj.type.name == "MonoScript"}
        return cache[name]

    return load


def dump_scene(name, scripts):
    scene = Scene(os.path.join(DATA, name), scripts)
    rows = []
    for path_id, obj in scene.objects.items():
        if obj.type.name != "MonoBehaviour":
            continue
        raw = obj.get_raw_data()
        if scene.script_name(raw) != TARGET:
            continue

        _, game_object, enabled, _, _ = HEADER.unpack_from(raw)
        strings, refs = scan_fields(raw, HEADER.size, scene.objects)
        rows.append({
            "scene": name,
            "path": scene.path(game_object),
            "active": bool(scene.active(game_object) and enabled),
            "position": scene.position(game_object),
            "strings": strings,
            "refs": [scene.describe(r) for r in refs],
        })
    return rows


def main():
    if not os.path.isdir(DATA):
        sys.exit(f"game data not found at {DATA}; set HRC_DATA")

    scripts = script_loader()
    rows = []
    for name in SCENES:
        rows += dump_scene(name, scripts)
    if not rows:
        sys.exit(f"no {TARGET} found under {DATA}")

    with open(OUT, "w", encoding="utf-8", newline="\n") as handle:
        json.dump(rows, handle, indent=1, ensure_ascii=False)
        handle.write("\n")

    print(f"wrote {OUT}: {len(rows)} dialogues")
    for name, count in Counter(r["scene"] for r in rows).items():
        print(f"  {name}: {count}")


if __name__ == "__main__":
    main()
