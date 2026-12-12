# Drunken Robot Pornography VR

I'm using the Windows Steam depot 209061 for app 209060, manifest 2165032573226420313. It's Unity 4.6.1f1 with a 32-bit Mono player. The game still needs an account that owns it. All patches go in a separate folder.

## Build

Use the Steam console command `download_depot 209060 209061`. Point DEPOT at the downloaded folder containing DRP.exe. The build uses Clang, LLD, curl, Python 3, sha256sum and Mono with Mono.Cecil 0.11. Set CECIL to the absolute path of Mono.Cecil.dll. The output directory has to be new.

```sh
./stage.sh "$DEPOT" "$HOME/Games/DRPVR"
```

Add DRP.exe to Steam, set the starting directory to its folder and enable the VR shortcut flag. I used Proton Experimental (ARM64) with these launch options.

```
-force-d3d11 -force-gfx-direct -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -adapter 0 -logFile drp-unity.log
```

## Controls

| Control | Menu | Arena |
| --- | --- | --- |
| Right controller | Point | Aim |
| Right trigger | Select | Fire |
| Left stick | | Move relative to your view |
| Right stick | Cursor | Turn 30° |
| A | Select | Jump |
| Left trigger or right bumper | | Jump and jetpack |
| B, View or Menu | Back | Pause |
| Left bumper | Recenter | Recenter |
| X | | Use a powerup |
| Y | | Gargle |

The right hand supplies a direction. Shots still originate at the game's camera. I use the head direction when SteamVR doesn't have a valid controller pose. The stick takes over the pointer until you move the controller about 6° or 8 cm.

## Rendering

I adapted my AaAaAA OpenVR bridge for Unity's Direct3D 11 textures. FrameVR polls SteamVR once per game frame, renders the world at each eye pose and uses the game's orthographic cameras for the interface. SteamVR gets a new texture reference whenever Unity changes its display mode. The game still runs one simulation step for the two views.

## Checks on 2026-12-12

I built the x86 plugin on the Frame with Clang and LLD. I checked both projection matrices and recentering over 361 yaw angles. The controller tests cover focus loss, tracking loss and stick release. To repeat them, run these commands from the repository with OUT pointing to a scratch directory.

```sh
./build.sh "$OUT"
clang -Wall -Werror test_pose.c -lm -o "$OUT/test_pose"
"$OUT/test_pose"
clang -O2 -I"$OUT" test_input.c -o "$OUT/test_input"
"$OUT/test_input"
```

I launched through Steam with steam.app.209060.preferredRefreshRate set to 90. Each eye is 1728 × 1728. To capture both views, create an empty file named capture.once next to DRP.exe before launching. The bridge consumes it at startup and writes left.ppm and right.ppm on pair 901. Check drp-vr.log for submission errors and drp-unity.log for the scene names.

In a temporary build I simulated clicks on Play, the Finnegan Stadium map marker, Fight and the tutorial. The game entered the first arena. Forward input was 0.65 for 70 updates. I held jump on updates 60 through 129 and fire on 136 through 179. The player's height rose from 2.5 to 20.7. A simulated 12° right turn of the hand put aim at 7° with the base heading at 355°. I disabled score and achievement calls for that run.

The opening arena submitted 300 pairs in 3.327 seconds between pairs 2250 and 2550. That sample faced a nearby wall. The heavier Bangalore arena with a Titan in view submitted 450 pairs in 9.987 seconds between pairs 1800 and 2250. That's about 45 fps. I kept full eye resolution, lowered the Unity quality preset and routed the menu cameras directly to the panel. The panel uses an opaque material on the map so the background survives the game's alpha channel.

The game reports an error fetching the old tournament file (HTTP 404) in both the flat and VR copies. I tested the campaign. The editors and Workshop flows are outside these checks.
