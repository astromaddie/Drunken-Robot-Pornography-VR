# Drunken Robot Pornography VR

I added stereo rendering and tracked aiming to the Windows game. The right controller points at menus and aims in the arena. The sight follows the hit point, and the HUD stays in front of you while you look around.

[Download the compiled patch kit](https://github.com/astromaddie/Drunken-Robot-Pornography-VR/releases/latest) · [Steam game](https://store.steampowered.com/app/209060/) · [Build and performance notes](https://github.com/astromaddie/Drunken-Robot-Pornography-VR/blob/main/docs/STEAM_FRAME.md)

## What You Need

- A Steam Frame and the Windows version of the game on your Steam account.
- A Windows PC with .NET Framework 4.8, or Linux with Mono. The game runs on the Frame through Proton Experimental (ARM64).
- Space for a second copy of the game. The ZIP contains my mod and the patching tools. You supply the game files.

## Make the VR Copy

1. Download the **DRPVR-Frame** ZIP under Assets and extract it to a writable folder outside the game.
2. In Steam, browse the game's local files. Find the folder containing `DRP.exe`.
3. On Windows, double-click `InstallVR.exe`, drop that folder into the console and press Enter. On Linux, run the command below from the extracted kit.

```sh
mono InstallVR.exe "/path/to/the/game"
```

The installer checks the original assemblies and creates `DRPVR` beside itself. It leaves your Steam files alone and refuses to replace an existing folder. To choose another output location, pass a new folder path as the second argument.

If the version check fails, open `steam://open/console` and run `download_depot 209060 209061` in Steam. Use the folder Steam prints when the download finishes.

## Add It to Steam Frame

1. Copy the whole `DRPVR` folder to the Frame. I put mine in `~/Games/DRPVR`.
2. On the Frame, add `DRP.exe` from that copy as a non-Steam game. Set **Start In** to the folder containing the executable.
3. Enable **Include in VR Library** and force **Proton Experimental (ARM64)** under Compatibility.
4. Paste this entire line into **Launch Options**. It's also in `LaunchOptions.txt`.

```text
SteamAppId=209060 WINEDLLOVERRIDES=winepulse.drv=d %command% -force-d3d11 -force-gfx-mt -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -adapter 0 -logFile drp-unity.log
```

Start the shortcut from the VR library. The audio override avoids a long startup delay on the Frame. Keep `steam_appid.txt` out of the VR copy so the shortcut stays marked as running while Unity loads. If you're updating an older copy, rename that file there and update the launch options. Leave the original installation alone.

## Frame Controls

| Control | Menu | Arena |
| --- | --- | --- |
| Right controller | Point | Aim |
| Right trigger | Select | Fire |
| Left stick | | Move relative to your view |
| Right stick | Cursor | Turn 30° |
| A | Select | Jump |
| Left trigger or right bumper | | Jump and jetpack |
| Right Menu | Resume from pause | Pause |
| Left View, tap | Back on release | Select in attract mode only |
| Left View, hold for 1 s | Recenter | Recenter |
| B | Back | |
| Left bumper | Unassigned | Unassigned |
| X | | Use a powerup |
| Y | | Gargle |

## Performance

I use 1728 × 1728 per eye. The 90 Hz setting is a display target. Busy fights can run well below it. The [timing notes](https://github.com/astromaddie/Drunken-Robot-Pornography-VR/blob/main/docs/STEAM_FRAME.md#steamvr-pacing-on-frame) include a 60 fps profile for a 120 Hz display.

Some automated tests logged a crash on exit after Steam shutdown. I haven't isolated the cause yet.

## Build from Source

I build on Linux with Python 3.10 or newer, Clang, LLVM, LLD, curl, diffutils, Mono (`mcs` and `mono`) and the clean Windows depot. The build downloads hash-checked dependencies, stages a reference copy and compares every output file with a run of the compiled installer. Allow space for two temporary copies. Use a new ZIP name.

```sh
python3 -B release.py "/path/to/depot_209061" "DRPVR-Frame.zip"
```

This is an unofficial mod. See [third-party notices](https://github.com/astromaddie/Drunken-Robot-Pornography-VR/blob/main/THIRD_PARTY.md) for OpenVR and Mono.Cecil.
