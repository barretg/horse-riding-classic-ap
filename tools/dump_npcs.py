"""Dump every NPCDialogue in the game to JSON, for building the npcsanity table.

Release builds strip MonoBehaviour typetrees, so the dialogue's own fields are
not parsed by name (PLAN.md Appendix C). What an NPC says is in a separate asset
that the component points to: "speaker" is the name shown in game and "lines" are
its lines and replies in file order. "events" are the UnityEvent calls it makes,
which show what it does and which variant replaces it afterwards.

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

# Where NPCDialogue keeps the PPtr to its dialogue asset.
DIALOGUE_OFFSET = 32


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


def read_call(raw, offset):
    """The UnityEvent persistent call at offset and its end, or None."""
    if offset + PPTR.size > len(raw):
        return None
    target = PPTR.unpack_from(raw, offset)
    kind = read_string(raw, offset + PPTR.size)
    method = kind and read_string(raw, kind[1])
    # m_Mode, then the arguments: PPtr, its type name, int, float, string, bool.
    if not method or method[1] + 4 + PPTR.size > len(raw):
        return None
    mode = struct.unpack_from("<i", raw, method[1])[0]
    arg_object = PPTR.unpack_from(raw, method[1] + 4)
    arg_type = read_string(raw, method[1] + 4 + PPTR.size)
    if not 0 <= mode <= 6 or not arg_type or arg_type[1] + 12 > len(raw):
        return None
    number, real = struct.unpack_from("<if", raw, arg_type[1])
    end = arg_type[1] + 8
    text = read_string(raw, end)
    if text:
        text, end = text
    else:
        text, end = "", end + 4
    if end + 8 > len(raw):
        return None
    flag, state = struct.unpack_from("<ii", raw, end)
    argument = {2: arg_object, 3: number, 4: real, 5: text, 6: bool(flag)}.get(mode)
    call = {"target": target, "type": kind[0].split(",")[0], "method": method[0],
            "argument": argument, "enabled": state != 0}
    return call, end + 8


def scan_calls(raw, offset):
    """Every UnityEvent call in the raw data, in file order."""
    calls = []
    while offset + 4 <= len(raw):
        found = read_call(raw, offset)
        if found:
            calls.append(found[0])
            offset = found[1]
        else:
            offset += 4
    return calls


def scan_strings(raw, offset):
    """Every string in the raw data, in file order."""
    strings = []
    while offset + 4 <= len(raw):
        found = read_string(raw, offset)
        if found:
            strings.append(found[0])
            offset = found[1]
        else:
            offset += 4
    return strings


def read_dialogue(raw):
    """A dialogue asset's name, its speaker's name and its lines."""
    name, offset = read_string(raw, HEADER.size)
    # Some speakers have no name, which read_string does not accept.
    speaker, offset = read_string(raw, offset) or ("", offset + 4)
    return name, speaker, scan_strings(raw, offset)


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

    def __init__(self, path, scripts, load):
        assets = load(path)
        self.objects = assets.objects
        self._externals = assets.externals
        self._scripts = scripts
        self._load = load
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

    def resolve(self, pointer):
        """The object a (file id, path id) pair points to, or None."""
        file_id, path_id = pointer
        if file_id == 0:
            return self.objects.get(path_id)
        if not 0 < file_id <= len(self._externals):
            return None
        path = os.path.join(DATA, os.path.basename(self._externals[file_id - 1].path))
        return self._load(path).objects.get(path_id) if os.path.isfile(path) else None

    def describe(self, pointer):
        """The target as "Type path", "Script path" or "asset name", or None."""
        obj = self.resolve(pointer)
        if obj is None:
            return None
        if pointer[0] != 0:
            # An asset, not a scene object. A ScriptableObject has no readable
            # fields, but its name is the first string after the header.
            if obj.type.name == "MonoBehaviour":
                name = read_string(obj.get_raw_data(), HEADER.size)
                return f"asset {name[0] if name else pointer[1]}"
            return f"{obj.type.name} {getattr(obj.read(), 'm_Name', '')}"
        path_id = pointer[1]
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


def asset_loader():
    """Assets file by path, loaded once."""
    cache = {}

    def load(path):
        if path not in cache:
            cache[path] = UnityPy.load(path).assets[0]
        return cache[path]

    return load


def dump_scene(name, scripts, load):
    scene = Scene(os.path.join(DATA, name), scripts, load)
    rows = []
    for path_id, obj in scene.objects.items():
        if obj.type.name != "MonoBehaviour":
            continue
        raw = obj.get_raw_data()
        if scene.script_name(raw) != TARGET:
            continue

        _, game_object, enabled, _, _ = HEADER.unpack_from(raw)
        asset = scene.resolve(PPTR.unpack_from(raw, DIALOGUE_OFFSET))
        dialogue, speaker, lines = (read_dialogue(asset.get_raw_data())
                                    if asset else (None, None, []))
        events = scan_calls(raw, HEADER.size)
        for event in events:
            event["target"] = scene.describe(event["target"])
            if isinstance(event["argument"], tuple):
                event["argument"] = scene.describe(event["argument"])
        rows.append({
            "scene": name,
            "path": scene.path(game_object),
            "active": bool(scene.active(game_object) and enabled),
            "position": scene.position(game_object),
            "dialogue": dialogue,
            "speaker": speaker,
            "lines": lines,
            "events": events,
        })
    return rows


def main():
    if not os.path.isdir(DATA):
        sys.exit(f"game data not found at {DATA}; set HRC_DATA")

    scripts, load = script_loader(), asset_loader()
    rows = []
    for name in SCENES:
        rows += dump_scene(name, scripts, load)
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
