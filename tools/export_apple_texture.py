"""Export the game's apple artwork so it can be edited and injected back.

The apple is a billboarded sprite, so replacing it is a texture swap and nothing
more. This writes the original out at full resolution; drop an edited PNG of the
same dimensions next to the plugin as apple.png and the mod loads it at runtime.

Run:  python tools/export_apple_texture.py
"""
import os
import sys

import UnityPy

UnityPy.config.FALLBACK_UNITY_VERSION = "6000.0.58f2"

DATA = os.environ.get(
    "HRC_DATA",
    r"F:\SteamLibrary\steamapps\common\Horse Riding Classic\Horse Riding Classic_Data")
OUT = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))),
                   "assets")

WANTED = {"apple"}

os.makedirs(OUT, exist_ok=True)

found = 0
for name in sorted(os.listdir(DATA)):
    path = os.path.join(DATA, name)
    if not os.path.isfile(path):
        continue
    if not (name.startswith("level") or name.endswith(".assets")):
        continue

    try:
        env = UnityPy.load(path)
    except Exception:
        continue

    for obj in env.objects:
        if obj.type.name != "Texture2D":
            continue
        try:
            data = obj.read()
        except Exception:
            continue
        if data.m_Name.lower() not in WANTED:
            continue

        target = os.path.join(OUT, data.m_Name + "_original.png")
        try:
            data.image.save(target)
        except Exception as error:
            print("could not decode %s from %s: %s" % (data.m_Name, name, error))
            continue

        found += 1
        print("wrote %s  (%dx%d, from %s)"
              % (target, data.m_Width, data.m_Height, name))

if not found:
    print("no apple texture found under " + DATA)
    sys.exit(1)
