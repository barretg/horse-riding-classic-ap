"""Build the plugin and lay it out as a drag-into-the-game-folder zip.

The layout deliberately mirrors the game folder, so installing is one extraction
over the top of an existing BepInEx install and uninstalling is deleting the
BepInEx folder. Nothing under Horse Riding Classic_Data is ever touched, which is
what keeps Steam file verification clean (PLAN.md section 5).

Run:  python tools/package_mod.py
"""
import os
import shutil
import subprocess
import sys
import zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PROJECT = os.path.join(ROOT, "mod", "HorseRidingClassic.Archipelago")
CSPROJ = os.path.join(PROJECT, "HorseRidingClassic.Archipelago.csproj")
BUILD = os.path.join(ROOT, "build")
PLUGIN_DIR = "BepInEx/plugins/HorseRidingClassic.Archipelago"

VERSION = "0.2.0"

PAYLOAD = [
    (os.path.join(PROJECT, "bin", "Release", "HorseRidingClassic.Archipelago.dll"),
     PLUGIN_DIR + "/HorseRidingClassic.Archipelago.dll"),
    (os.path.join(PROJECT, "bin", "Release", "Archipelago.MultiClient.Net.dll"),
     PLUGIN_DIR + "/Archipelago.MultiClient.Net.dll"),
    (os.path.join(ROOT, "assets", "Archipelapple.png"),
     PLUGIN_DIR + "/Archipelapple.png"),
]

README = """Horse Riding Classic: Archipelago
=================================

Install
-------

1. Download BepInEx 5.4.23.x, the BepInEx_win_x64 build, and extract it into the
   game folder so that winhttp.dll sits next to "Horse Riding Classic.exe".
2. Launch the game once, then quit. This creates BepInEx/config/.
3. Extract this zip into the same folder, merging the BepInEx directory.
4. Launch the game and press F1. Enter the host, port, slot name and password,
   then press Connect.

Your existing save is safe
--------------------------

While the mod is loaded the game never writes to your normal save file. Every
Archipelago run gets its own save under

    %USERPROFILE%\\AppData\\LocalLow\\Juice Cube\\Horse Riding Classic\\AP\\

named after the seed, team and slot, so two rooms never share a file and
returning to an earlier room resumes it. You have to connect once before you can
start playing, because the room is what decides which file to use.

What changed
------------

Picking up an apple sends a location check and does not give you an apple. The
apples that open the area gates arrive from the multiworld instead. The run ends
at the golden apple behind the grate in the glue factory.

The glue factory cages cannot be opened until the Tooth Sharpener arrives. NPC
apple groups need both the matching item and the quest finished, in either order.

An NPC whose unlock item has not arrived yet wears a red cross instead of an
exclamation mark, and riding into them does nothing. That is not a bug. Most of
these conversations happen once and then the NPC is replaced by someone with
nothing left to give, so being allowed to have one early would cost you the apple
for the rest of the run.

Horses are earned by receiving apples rather than by finding them. If a pile of
apples arrives at once, or arrives while you are disconnected or in a menu, you
are owed one breeding per ten apples and they queue up rather than collapsing
into one. Breeding Time items are horses in their own right. Once you take the
golden apple the run is over and no more breedings are handed out, so sweeping
the last checks is not interrupted by them.

The crystals in the forest will not turn until Crystals arrives.

The rebel general at the final race will not start it for a horse that cannot
win. Talk to them on a slow horse and they breed you a better one instead, as
many times as it takes.

Reconnecting
------------

Reconnecting to the room you are already in is safe at any time, including in the
middle of a level. Connecting to a *different* room saves the run you are in,
returns you to the title screen and waits for the level to unload before it
switches files, so the two runs cannot write over each other.

F1 always closes the panel, including when it is showing a notice.

If the server closes the connection or goes down, keep playing. Checks are held
in your save and sent when the connection returns, and the mod keeps retrying on
its own for as long as the server is unreachable. It stops only when the server
answers and turns the login down, which means a wrong slot name or password.
Even the goal is held: if you take the golden apple while offline, it is reported
on the next connection.

Settings
--------

BepInEx/config/com.barretglass.hrc.archipelago.cfg holds the connection details
and a few toggles, including the apple artwork and StrictServerAuthority. It is
written with explanatory comments the first time the game runs with the plugin
installed.

Replacing the apple artwork
---------------------------

Archipelapple.png in the plugin folder is what the apples are painted with. Swap
it for any PNG and it is picked up on the next launch; delete it to get the
original artwork back.
"""


def run(command):
    print("$ " + " ".join(command))
    result = subprocess.run(command, cwd=PROJECT)
    if result.returncode != 0:
        sys.exit(result.returncode)


def main():
    run(["dotnet", "build", CSPROJ, "-c", "Release", "--nologo"])

    os.makedirs(BUILD, exist_ok=True)
    target = os.path.join(BUILD, "HorseRidingClassic-Archipelago-v%s.zip" % VERSION)
    if os.path.exists(target):
        os.remove(target)

    missing = [source for source, _ in PAYLOAD if not os.path.exists(source)]
    if missing:
        for source in missing:
            print("missing: " + source)
        sys.exit(1)

    with zipfile.ZipFile(target, "w", zipfile.ZIP_DEFLATED) as archive:
        for source, arcname in PAYLOAD:
            archive.write(source, arcname)
            print("  + " + arcname)
        archive.writestr("README.txt", README)
        print("  + README.txt")

    print()
    print("wrote " + target)


if __name__ == "__main__":
    main()
