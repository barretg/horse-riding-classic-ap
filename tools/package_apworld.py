"""Zip the world package into build/horse_riding_classic.apworld.

Deliberately stops at build/. Installing means copying the result into an
Archipelago install's custom_worlds/, and which install that is, and when it is
safe to overwrite, is the user's call rather than this script's.

Run:  python tools/package_apworld.py
"""
import os
import zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "worlds", "horse_riding_classic")
OUT = os.path.join(ROOT, "build", "horse_riding_classic.apworld")

SKIP_DIRS = {"__pycache__"}
SKIP_SUFFIXES = (".pyc", ".pyo")


def main():
    if not os.path.isdir(SRC):
        raise SystemExit("world package not found: " + SRC)

    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    if os.path.exists(OUT):
        os.remove(OUT)

    written = 0
    with zipfile.ZipFile(OUT, "w", zipfile.ZIP_DEFLATED) as archive:
        for directory, subdirectories, files in os.walk(SRC):
            subdirectories[:] = [d for d in subdirectories if d not in SKIP_DIRS]
            for name in sorted(files):
                if name.endswith(SKIP_SUFFIXES):
                    continue
                full = os.path.join(directory, name)
                # Paths inside the zip are relative to worlds/, so the archive
                # root is the horse_riding_classic package itself.
                relative = os.path.relpath(full, os.path.dirname(SRC))
                archive.write(full, relative.replace("\\", "/"))
                print("  + " + relative.replace("\\", "/"))
                written += 1

    print()
    print("wrote %s (%d files)" % (OUT, written))
    print("not installed: copy it into your Archipelago custom_worlds/ yourself")


if __name__ == "__main__":
    main()
