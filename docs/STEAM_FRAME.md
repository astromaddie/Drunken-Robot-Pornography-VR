# Drunken Robot Pornography VR

I'm using the Windows Steam depot 209061 for app 209060, manifest 2165032573226420313. It's Unity 4.6.1f1 with a 32-bit Mono player. The game still needs an account that owns it. All patches go in a separate folder.

## Build

Use the Steam console command `download_depot 209060 209061`. Point DEPOT at the downloaded folder containing DRP.exe. The build uses Clang, LLVM, LLD, curl, Python 3, sha256sum and Mono with Mono.Cecil 0.11. Set CECIL to the absolute path of Mono.Cecil.dll. The output directory has to be new.

```sh
./stage.sh "$DEPOT" "$HOME/Games/DRPVR"
```

Add DRP.exe to Steam, set the starting directory to its folder and enable the VR shortcut flag. I used Proton Experimental (ARM64) with these launch options.

```
SteamAppId=209060 WINEDLLOVERRIDES=winepulse.drv=d %command% -force-d3d11 -force-gfx-mt -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -adapter 0 -logFile drp-unity.log
```

For an existing VR copy I rename `steam_appid.txt` to `steam_appid.txt.before-vr-start` beside `DRP.exe` and set the options above on the VR shortcut. I leave the Steam depot alone. The file made Steam assign the first process to the store game, so the VR shortcut went back to Play while the game was still starting. Passing `SteamAppId=209060` on the command line keeps Steamworks and SteamVR on the store ID. Steam still tracks the shortcut and uses its existing Proton prefix.

Unity queues the stereo submit on its graphics thread. The texture pointer query after the event synchronizes submission before the next pose update. If you restore FrameVR.dll from 35f5d60, also change the shortcut back to `-force-gfx-direct`. The older DLL calls the plugin directly and stalled on the first pair with threaded rendering.

## Controls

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

I mapped Menu to the game's Start button. DRP checks that button in the arena and on the pause screen. B and a tap on View go back in menus. In the arena I pass a tap on View to the game's Select button. DRP only checks it in attract mode, where it toggles vertical look inversion.

I wait for View to come up before sending a tap. At one second I recenter once and buzz both hands at 0.6 strength for 80 ms. Releasing View after that does nothing. If SteamVR loses input focus, I drop the pending press and wait for a release.

To update an existing copy, I replace `drp_actions.json` and `drp_frame.json` together with `DRP_Data/Plugins/DRPBridge.dll` and `DRP_Data/Managed/FrameVR.dll`. For instanced stereo I use the FrameVR.dll from the [stereo build](#build-and-roll-back). I check the binding table in `drp-vr.log` after 300 polls.

I use the right controller's aim pose for the gun, including wrist roll. The tip sits 32 cm forward of the controller origin. Both standard shots and the Phoenix ray start there. The reticle approximates convergence at 15 m, so there's parallax up close. When SteamVR loses the pose I fall back to the game's gun placement and head aim. The stick takes over the pointer until you move the controller about 6° or 8 cm.

### Control Check on 2026-12-14

I launched the Steam shortcut and used the binding table from poll 300 to simulate button presses in a temporary build. I disabled saves and score uploads. I also turned off achievements. In Galactic Parking, B and a tap on View left the arena running. I paused with Menu and closed the pause screen with B.

I paused again and pressed the left bumper. It didn't recenter. I held View for 1,254 ms. The bridge applied the new center after 1,021 ms and SteamVR accepted both buzz requests. The pause screen stayed open through release. A separate tap on View closed it.

I removed the test code and captured pair 901 on the title screen with the instanced build. Both eyes were 1728 × 1728. The log showed 1,050 tracked pairs with no failed submissions.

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
python3 -B test_bindings.py
```

I launched through Steam with steam.app.209060.preferredRefreshRate set to 90. Each eye is 1728 × 1728. To capture both views, create an empty file named capture.once next to DRP.exe before launching. The bridge consumes it at startup and writes left.ppm and right.ppm on pair 901. Check drp-vr.log for submission errors and drp-unity.log for the scene names.

In a temporary build I simulated clicks on Play, the Finnegan Stadium map marker, Fight and the tutorial. The game entered the first arena. Forward input was 0.65 for 70 updates. I held jump on updates 60 through 129 and fire on 136 through 179. The player's height rose from 2.5 to 20.7. A simulated 12° right turn of the hand put aim at 7° with the base heading at 355°. I disabled score and achievement calls for that run.

The opening arena submitted 300 pairs in 3.327 seconds between pairs 2250 and 2550. That sample faced a nearby wall. The heavier Bangalore arena with a Titan in view submitted 450 pairs in 9.987 seconds between pairs 1800 and 2250. That's about 45 fps. I kept full eye resolution, lowered the Unity quality preset and routed the menu cameras directly to the panel. The panel uses an opaque material on the map so the background survives the game's alpha channel.

The game reports an error fetching the old tournament file (HTTP 404) in both the flat and VR copies. I tested the campaign. The editors and Workshop flows are outside these checks.

## Bangalore frame time

I kept the 1728 × 1728 targets and the 90 Hz Steam setting. In the earlier performance build I drew the HUD at the end of each world camera render. That saved two camera renders per stereo pair. The image effects build below draws the HUD separately again.

I used a temporary Steam build with saves, scores and achievements disabled. I loaded `aaa_bangalore_wednesday` with ArenaIO.LoadJsonOfficial, ArenaIO.GetSequence and ArenaManager.ExecuteArenaNow. Standing at (0, 14, 62) gave 299 intervals in 3.323 seconds after warmup. That view missed the slowdown.

To reproduce the heavy view I set the head pitch to −18°, held fire, used the jetpack for the first 79 updates and pushed forward at 0.55 for 119 updates. At (0, 8.8, 44) the original took 7.82 seconds for 299 intervals. Halving both viewport dimensions took 7.51 seconds. Skipping the HUD took 6.66 seconds. Across those tests the busiest thread used roughly 76–90% of a CPU core. The render calls alone took 10–13 ms per pair. The 90 Hz budget for the entire frame is 11.11 ms.

I also tried hiding the 214 connector beams in alternating windows. It still took about 4 seconds for 179 intervals. I kept all the beams. The Titan material patch skips repeated health colour writes and invalidates the cached fraction when the game sets up or retints the material.

For the final test I stopped pushing forward when Z reached 44. Momentum and enemy hits varied the path. I checked both full-size eye captures at update 220. All 264 Titan material components had cached a health fraction. I called DoHealthFade 40 times on each in four groups, alternating the fraction by 0.001 in the first and last groups and keeping it constant in the middle two. The changing groups took 8.05 and 4.93 ms. The cached groups took 0.55 and 0.50 ms. That saves roughly 0.1–0.2 ms for a frame of unchanged colours in this isolated test.

I excluded the capture and load windows. In two close combat windows, 179 intervals took 4.70 and 4.38 seconds. At (0, 8.8, 42.7) the last three windows took 3.99, 3.85 and 4.01 seconds. That's about 38–47 fps, with 167–179 intervals over 16.6 ms per window. I didn't measure a consistent overall frame rate improvement. A pass at 90 Hz would need sustained 11.11 ms frame delivery in combat. All runs were off-head.

## Hand tracking and visual checks

I used a temporary Bangalore build with the same save, achievement and score restrictions as the frame time test. I set the head level, aimed 12° up, moved the simulated hand from (0.25, −0.25, 0.4) to (−0.2, −0.25, 0.4) metres at update 140 and rolled it 35°. I held fire from update 51 and used the jetpack from 81 through 189. I captured the UI and both eyes at updates 40, 90, 200 and 360. Earlier runs also captured 165. The model followed the simulated hand. The distance from the rendered tip to the computed spawn point stayed below 0.000004 m in the samples. I haven't checked physical grip comfort or played through the Phoenix powerup.

The original HUD texture had a filled blue bar at full power and an empty bar with _BarValue at 0.02. The old eye render lost the coloured fill. Premultiplied blending keeps the meter colours, reticle and icons. I saw power drain and recharge. The health bar was visible but stayed full in the samples. I added a small outlined disc and a short fading trail that follow each player projectile with normal depth testing. I left the game in charge of collisions and damage.

I captured the world before drawing the HUD and found the dark circle there. I drew each test frame again with TitanAppearVoid_New enabled. At update 90 the effect darkened the blue channel by more than 10 out of 255 in 31,556 left-eye pixels. At update 200 it affected 18,883 pixels. I initially suppressed that sprite. I restored it after confirming the game deliberately spawns it.

Update the native bridge and both managed DLLs together. The pose call now returns the hand's up vector as well. The input test covers wrist roll, loss of tracking, draining an unrelated event and acknowledging a SteamVR quit event once.

The installed build submitted 900 tracked pairs with zero failed pairs on launch. Steam registered the process under app 209060 while the shortcut launched as 3201056622. TerminateApp on the shortcut game ID didn't produce a logged OpenVR quit event or stop the process in 12 seconds. I stopped the verified DRP.exe process directly. That run used the old shortcut settings. I checked launch tracking separately below. I haven’t retested TerminateApp with the new settings.

## Image effects

The game intentionally draws a dark void before the Titan arrives. The first VR renderer copied camera settings into a second camera. Unity left the image effect components on the original camera. That skipped the arena bloom even before the performance changes.

I now render the world twice through the original camera. I supply an eye view and projection matrix for each pass and leave the player transform and its children in place. The game controls its own image effects. I keep separate textures for the boost motion blur so a frame from the left eye can't bleed into the right. I draw the HUD and pointer after the world effects. A fresh install leaves the Titan spawn coroutine untouched. The old SpawnEffect hook is a no-op for compatibility with the previous patched assembly.

I loaded Bangalore at its starting position with a fixed view and captured both camera paths in the same update at frames 90, 185 and 245. The arena camera had bloom, post-process antialiasing and vignette enabled. Lens flares were off. The towers and pickups glow in both eyes and the HUD stays sharp. At frame 90 the mean RGB channel value went from 100.87 to 166.23 on the left and 94.22 to 157.74 on the right, on a 0 to 255 scale. Those shots don't show the Titan appearing.

After the captures I alternated the copied camera and original camera every 130 updates, keeping the separate HUD pass in both. At 1728 × 1728 per eye the two 129-interval samples took 1.634 and 1.441 seconds without effects and 1.436 and 1.438 seconds with effects. That's about 90 fps with effects in the starting view. These short samples don't measure combat performance.

I launched the release from Steam and saw 900 tracked pairs with zero failed submissions. The title screen ran at about 45 fps from pair 600 to 900 (6.662 seconds).

## Startup and frame timing

I traced a 30.645 second pause in winepulse.drv with Proton's mmdevapi logging. During the pause PipeWire showed a corked format test stream for DRP.exe targeting the speaker EQ sink. I disabled winepulse.drv for this shortcut only. Wine now uses ALSA through the Pulse plug-in. I saw an active stereo playback stream through the spatializer. I left the Frame's default devices and EQ alone.

I timed the first pair and pair 600 on the Steam shortcut. The original path took 39.56 and 54.17 seconds. With just the winepulse.drv override I got 9.47 and 23.90 seconds. The bridge clock starts in the game process, a few seconds after pressing Play.

I split the 52 × 52 centre of the HUD texture out into a separate quad. The sight follows the aim ray and the rest follows the midpoint between the eyes. I hide the gun renderers during the menu pass and restore their previous state afterwards.

I checked this in Bangalore using a temporary build with saves, scores and achievements disabled. I fixed the view facing forward, held the controller at (0.20, -0.18, 0.32) and changed the aim direction from (-0.32, 0, 1) to (0.32, 0, 1) at arena update 90. At updates 70 and 130 the sight moved about 120 pixels across a 550 pixel preview while the score and meters stayed in place. Switching to menu control for updates 180 through 199 hid 12 renderers. I saw no gun at update 188 and it was back at 220.

Look for DRPtime in drp-unity.log. Each line covers up to 120 frames, split at gameplay transitions. Times are milliseconds on the Unity thread. The mean and maximum include the game update. Pose wait, world rendering, HUD composition and submission are separate averages. The two counters count intervals longer than 13.9 and 25 ms. The held count tells me how many frames used the tracked controller. The log rolls over on launch.

## Sight depth and combat timing

I left the score and meters on the head-relative HUD. I replaced the flat centre sight with a separate outlined ring. I cast from the same tip as the shot along the centre of the firing cone. The normal projectile mask comes from the bullet's collision layer. I skip the player and PlayerBulletIgnoreHit colliders, and count plain scenery where the game emits sparks. Phoenix discharge uses its own unfiltered ray. The sight indicates the central ray at the instant of aiming. Spread and target motion can change where individual shots land.

I transform the hit into tracking space and project that one point through both eye matrices after bloom. The ring shrinks with range, bounded between 0.009 and 0.032 radians across the quad. A miss uses the game's 500 unit Phoenix range.

I checked Galactic_Parking from its starting position with the hand at (0.20, -0.18, 0.32) and head tracking live. I disabled saves, achievements and score submission in a temporary build and gave the arena 2,000 points to trigger its first Titan. At update 100 the aim vector (0, -0.32, 1) hit the floor 4.23 units from the tip. The original filter missed it because it has a plain collider. With the fix the sight sat at Z 4.7 in tracking space. At update 140 the direction (0, 0.12, 1) hit a Titan at Z 27.3. In the 1728 square captures the ring spanned about 16 and 7 pixels respectively. The difference between left and right projected X coordinates changed from 281.5 to 274.6 pixels with the asymmetric frusta.

I grouped DRPtime samples from the preceding build by arena load and used total frames divided by summed frame time. I counted only intervals with arena=True. Finnegan Stadium averaged 44.9 fps, The Great Molasses Silo 61.3, and Galactic Parking 50.5 and 42.6 across two attempts. The slowest 120 frames on the final attempt averaged 33.27 ms each. The last Titan fight was closer to 22 to 23 ms. Across 6,906 active frames the world render calls averaged 7.01 ms, pose wait 4.02 ms and HUD composition 0.47 ms. These timings include blocking on the Unity thread and can't isolate GPU time.

## Galactic Parking explosion

The bright rings are part of the Titan explosion. Unity reported that the BASE pass of Custom/Distortion_VertexFade was unsupported, even though the shader reported one available pass. I captured the left eye 115 updates after the game switched to results, then rendered the same update again with 48 distortion renderers disabled. The dark sheets disappeared and the luminous rings remained. In the top 480 rows of the 1728 square image, the fraction of pixels below 45 on the 8-bit grayscale dropped from 76.16% to 0.83%.

I disable only renderers named DistortionRing using that shader, including the loaded prefabs, once per arena. To repeat the check in a temporary build, use the same setup as the sight test, call ForceDeath on each TitanPieceCore 120 updates after it appears and capture the results at the same offset. The next run had 0 of 2 distortion renderers active after the first core and 0 of 49 after the second. The dark fraction in the results capture was 0.95%. Bloom, the bright shockwaves and the dark spawn sprite are still active.

## Frame pacing in Galactic Parking

I compared 35f5d60 with threaded submission, discarding targets before a full clear, skipping the transparent damage pass and reducing redundant panel updates. Both runs used 1728 × 1728 per eye with the original HUD cameras and bloom. I used the first Titan setup above, seed 1635, a fixed simulation step of 1/60 second, forward movement and sustained fire. I measured elapsed wall time between updates 180 and 660, excluding screenshot readbacks.

| Off-head run | FPS over 480 frames | Frames above 25 ms in 360 logged frames | Mean time outside pose wait |
| --- | ---: | ---: | ---: |
| Direct | 43.39 | 59 | 19.94 ms |
| Threaded | 44.81 | 25 | 15.93 ms |

The last two columns use three complete 120-frame log windows between captures. Time outside pose wait includes other blocking. These single runs measure application pacing and don't establish worn performance or sustained 90 fps.

At updates 155 and 665 I rendered both eyes again with the damage pass enabled and eye buffer discards bypassed. All four PNGs matched their same-update references byte for byte. At intensity zero the optimized pass slept. At 0.55 it resumed before the first eye rendered.

## SteamVR pacing on Frame

SteamVR identifies DRP as `steam.app.209060` even when launched through the VR shortcut. I tested the 56d4135 build off-head in Galactic Parking with both eyes at 1728 × 1728, bloom and antialiasing enabled. I used a temporary build with saves, achievements and score uploads disabled. At a simulation step of 1/60 second I triggered the Titan at update 20, moved forward through updates 161–235 and held fire from update 211. I measured wall time for the last 200 intervals of each 320-update block starting at update 240.

| Display and pacing | First block (fps) | Second block (fps) |
| --- | ---: | ---: |
| 90 Hz automatic | 44.88 | 45.00 |
| 120 Hz automatic | 39.99 | 40.00 |
| 120 Hz, one throttled frame, one extra predicted frame | 58.80 | 59.95 |
| 120 Hz, one throttled frame, two extra predicted frames | 58.47 | 58.85 |

I sampled OpenVR GetFrameTiming from a background client. Bits 8–11 of m_nReprojectionFlags showed one throttled refresh at 90 Hz and two at 120 Hz in steady combat on automatic. With one throttled and one extra predicted frame at 120 Hz, 473 of 569 samples presented twice, 44 once, 51 three times and one nine times. All were presented. A second extra prediction left 17 of 553 sampled frames undisplayed.

I also ran diagnostic passes at a 1/120 simulation step. In a stationary fight, skipping pose waits and submissions gave 72.3 fps with the stereo draw and 166.7 fps without it. With SteamVR active at 90 Hz and zero throttled frames, a moving run gave 69.8 fps at full quality, 64.8 without bloom and antialiasing, 66.4 at 864 square with both effects restored and 62.1 back at full quality. These were successive parts of a changing fight. The busiest thread used about 70% of a core. The results point to substantial per-eye scene work and synchronization costs. They don't isolate GPU execution time or show a reliable path to 90 fps through resolution cuts.

Across five complete 120-frame windows ending at frames 784 through 1264, mean pose wait fell from 7.83 to 1.45 ms and frames over 25 ms fell from 39 to 2 with the 60 fps target versus automatic 90 Hz. The stereo world calls averaged 4.29 and 4.18 ms respectively on the Unity thread. Most of the gain came from shorter waits.

With the normal simulation clock at 120 Hz, zero throttled frames gave 60.77 fps with 10 of 544 sampled frames never presented. One throttled frame gave 58.85 fps and every sampled frame appeared, 482 of 561 for exactly two refreshes. I sampled seven frames back at 120 Hz, excluding the first second of the two combat blocks and ending at the last poll in the second block. These are short off-head samples. The fixed target caps lighter scenes too.

I set the following on the Frame while DRP was closed. This leaves the game binaries and other titles alone.

```sh
vr=/opt/steamvr/bin/linuxarm64/vrcmd
"$vr" --set-settings-float steam.app.209060.preferredRefreshRate 120
"$vr" --set-settings-int steam.app.209060.additionalFramesToPredict 1
"$vr" --set-settings-int steam.app.209060.framesToThrottle 1
```

To return to the previous profile, restore 90 Hz and automatic throttling in DRP's SteamVR settings. The original section had only `preferredRefreshRate` set. Setting the throttle count to zero manually still overrides automatic pacing.

## Overlapping submission with the game update

I now use 90 Hz with automatic throttling overridden and one extra prediction frame. Run these commands on the Frame with DRP closed. The previous 60 fps profile above remains an option for heavier levels.

```sh
vr=/opt/steamvr/bin/linuxarm64/vrcmd
"$vr" --set-settings-float steam.app.209060.preferredRefreshRate 90
"$vr" --set-settings-int steam.app.209060.additionalFramesToPredict 1
"$vr" --set-settings-int steam.app.209060.framesToThrottle 0
```

During tracked play I let the graphics thread submit the previous pair while Unity advances the game. I synchronize on the eye texture handles in LateUpdate before the HUD cameras run. I read the current head pose before drawing the world. Movement uses the last rendered head direction, so its reference can trail a turn by one update. Menus, head aiming and entry into play read the pose early. The submit column now measures queuing during play. The synchronization cost still counts toward the full frame interval.

I reused inactive tracers and kept the original per-eye cameras, 1728 × 1728 targets and effects. I kept the Titan connecting lines after disabling them changed both eye captures in Galactic Parking. I left CPU placement and x86 memory ordering at their defaults. Relaxed ordering improved some benchmarks but one launch stalled before the menu.

I tested off-head from Steam with the normal simulation clock, saves and uploads disabled, a fixed view pitched −16°, forward movement on updates 161–235 and simulated trigger input. I counted new projectile traces to verify firing. The table gives application fps over the last 200 intervals of each 240-update block starting at arena update 300.

| Scene | First | Second | Third |
| --- | ---: | ---: | ---: |
| Finnegan Stadium, firing from update 21 | 89.87 | 87.65 | 89.99 |
| Galactic Parking opening, firing from update 21 | 88.04 | 88.44 | |
| Galactic Parking, early Titan, previous build | 55.51 | 55.57 | |
| Galactic Parking, early Titan, updated | 62.62 | 62.64 | 61.65 |

For the early Titan runs I gave 2,000 points at update 20 and fired from update 211. Both builds used the same 90 Hz profile. Hits and elapsed simulation time changed the path slightly. The first two windows averaged 55.54 and 62.63 fps across 400 intervals each. The result falls short of sustained 90 fps against the Titan.

In Finnegan Stadium I counted 106 shots. I sampled OpenVR GetFrameTiming seven frames back, discarded the first 35 records per block to allow for the log polling delay and checked the number of presents. All 211 samples in the first block and all 204 in the third presented once. Of 207 samples in the middle block, one presented twice and one five times. The samples overlap the timing windows but don't have exactly the same boundaries.

Some scripted Application.Quit runs on both builds logged a crash after Steam shutdown. Clearing the active render texture removed a release warning. The Finnegan run exited cleanly, but I haven't established a fix for that intermittent shutdown fault.

## Single-pass stereo experiment

I ran an offscreen Vulkan 1.3 test on the Frame's Adreno 750. I used the recorded eye offsets and frusta with the bridge's projection code. One draw with a view mask of 3 renders triangles at 1 m and 8 m into two 1728 × 1728 layers. Two separate draws provide the reference images. Both layers matched byte for byte. The near triangle shifted by +18.316 pixels on the left and −18.310 on the right relative to the far triangle.

To repeat this from the checkout on the Frame, with glslc and the Vulkan headers installed, use a temporary build directory.

```sh
root=$PWD
src=$root/tests/multiview
out=$(mktemp -d)
(
    set -e
    cd "$out"
    trap 'rm -f v.spv f.spv probe && rmdir "$out"' EXIT
    glslc "$src/probe.vert" -o v.spv
    glslc "$src/probe.frag" -o f.spv
    cc -Wall -Werror -I"$root" "$src/probe.c" -o probe -lvulkan -lm
    ./probe
)
```

The test checks the GPU path only. DRP's Unity 4 camera renders through D3D11 under Proton. By the time the bridge receives the textures, both calls to `world.Render()` have already run. To save scene work, the renderer would need to select the eye transform inside the draw and keep depth and effect history separate for each view. The original renderer uses two world renders per frame and shares the HUD source texture. The optional D3D11 path below changes the world draws.

### How much does the second world render cost?

I used a temporary off-head build of 7137517 with saves, achievements and score submission disabled. I started Galactic_Parking after frame 410, set the simulation step to 1/90 second and seeded Unity with 1635. I added 2,000 points at arena update 20, moved forward at 0.8 on updates 161 through 235 and fired from update 211. I set head rotation to −16° pitch, hand position to (0.20, −0.18, 0.32) and direction to (0.11, 0.33, 1).

Starting at update 400, I alternated six blocks of 150 updates. In the diagnostic blocks only, I used `Graphics.Blit(targets[0],targets[1])` in place of the second world render after discarding the target. The HUD still rendered for each eye. The world loses stereo depth in this test. I timed 120 intervals per block with `Time.realtimeSinceStartup`, from offset 29 to 149.

I reversed the order on the second run. Both runs reached 109 shots and the same player positions at all six block boundaries. Each mode covered 720 measured intervals in total.

| World rendering | First run, fps by block | Reverse run, fps by block | Combined ms/frame | Combined fps |
| --- | --- | --- | ---: | ---: |
| Both eyes | 62.01, 68.03, 69.13 | 67.56, 63.34, 60.33 | 15.41 | 64.90 |
| Left eye copied | 69.28, 79.37, 83.41 | 83.04, 81.70, 86.75 | 12.47 | 80.18 |

The copy saved 2.94 ms on average. It still took 1.36 ms more than the 11.11 ms budget at 90 Hz. Multiview would still shade the second eye and could avoid the copy, so these timings don't predict its exact cost. Both runs logged zero failed pairs through submission 1,650 and a crash after Steam shutdown.

I also tried sharing Titan piece materials by name in alternating blocks. That gave 67.25 fps against 67.23 normally and could lose per-piece colours. Hiding connecting lines gave 67.76 against 66.65. In a separate real-time comparison, spacing SteamLink callbacks at least 30 ms apart gave 64.48 against 64.91 across three 120-interval windows per build. I kept the original behaviour in all three cases.

## Steam shortcut check on 2026-12-13

I kept the per-game audio override. The first successful pair in drp-vr.log came at 8.903 seconds on the game clock. I measured 12.42 seconds from sending Steam the launch request to seeing that pair, including Proton startup.

I launched the shortcut from Steam and sampled its local display status every 100 ms. It went from 11 (ready) through 1 (launching) to 4 (running) in under a second. It stayed at 4 through the first stereo pair and returned to 11 after I closed the game. To repeat this I compare the shortcut's process lifetime in `gameprocess_log.txt` with the new `submit 1` line in the bridge log. I check both eye results are zero and that the shortcut stays active even after the store game appears.

## Instanced stereo in DRP

I got a single geometry pass running in the Windows player on the Frame. The existing SteamVR shortcut and the 1728 × 1728 eye targets stay the same. The original two-camera path handles menus and is the fallback in play.

### Build and roll back

Build the ordinary VR copy first. I used 32-bit MinGW-w64 GCC and Mono to build the optional renderer against its Managed folder. Run this from the repo root with DRP closed and an empty output directory outside the game.

```sh
game="$HOME/Games/DRPVR"
out=$(mktemp -d)
./stereo/build.sh "$game/DRP_Data/Managed" "$out"
```

The three files go together. Keep a copy of the original FrameVR.dll outside the game before replacing it. Check that neither new DLL path is already occupied. I used these paths in the separate VR copy only.

| Build output | Path relative to DRPVR |
| --- | --- |
| d3d11.dll | d3d11.dll |
| DRPStereo.dll | DRP_Data/Plugins/DRPStereo.dll |
| FrameVR.dll | DRP_Data/Managed/FrameVR.dll |

To roll back, close DRP, restore the saved FrameVR.dll and remove the other two files from the table. Leave the system Direct3D libraries alone. The installation needs no new launch options. The game DLLs stay local.

### What runs once

The player creates several built-in shaders before any managed code runs. I forward device creation to Proton's system d3d11.dll and register the graphics plugin there. The plugin records the vertex bytecode on the shader objects. The controller and SteamVR bridge still run independently of this plugin.

During arena play I use a separate camera for the combined frustum. Unity culls once and records the geometry into a 3456 × 1728 texture. Between two render-thread events I turn Draw and DrawIndexed into two-instance draws. Each shader variant takes the original homogeneous position, uses SV_InstanceID to apply the projection and eye offset, and clips triangles at the inner edge with SV_ClipDistance. The deferred shaders also need the new position in the temporary used to compute their light buffer coordinates. Without it I saw the edges of the arena projected over other objects.

Unity's full-screen lighting pass already samples the combined view. It stays a single quad. I split the final colour buffer at the original resolve and run the game's enabled image filters on each half in component order. Each eye has its own motion blur history. The HUD and depth-based sight still run after those filters.

I check the draw result on the render thread before handing the pair to DRPBridge. If a vertex shader couldn't be converted, I withhold the pair and return to the original camera path on the next update. The log for this path is stereo.log beside DRP.exe. I check for nonzero draw counts and zero misses, then compare submitted pairs in drp-vr.log.

### Checks

I run the shader fixture with sanitizers on the Mac. It exercises the signature changes, clip plane, projected UVs and rejection of malformed or already converted inputs.

```sh
clang -std=c11 -O1 -Wall -Werror -fsanitize=address,undefined stereo/test_instanced.c -o "$out/test_instanced"
"$out/test_instanced"
```

I used the Galactic Parking setup above, capturing the two world images after filters and before the HUD at updates 180 and 450. I drew the same scene again with the original cameras in the same update. I compared full-size RGB bytes. Before excluding full-screen passes, mean absolute error at update 180 was 76.52 and 77.40 on a 0 to 255 scale. After correcting both the full-screen passes and the lighting coordinates, I measured 2.51 and 2.02 at 180, then 1.86 and 1.46 at 450. The largest correlation peak in each horizontal and vertical brightness profile was at zero shift. The images still differ in some details.

I timed two runs with no readbacks. I alternated the original path and instanced path every 150 updates from update 400, timing offsets 29 through 149 as above. I reversed the order for the second run. Each path covered 720 timed intervals. Both ran in the same process with the plugin loaded. These are off-head application rates at a fixed simulation step.

| Path | First run, fps by block | Reverse run, fps by block | Combined fps | Mean ms/frame |
| --- | --- | --- | ---: | ---: |
| Separate cameras | 65.44, 67.63, 65.55 | 64.20, 62.15, 64.01 | 64.78 | 15.44 |
| Instanced | 73.10, 71.14, 69.60 | 71.55, 73.22, 74.55 | 72.16 | 13.86 |

Both runs logged 1,650 submissions with zero failed pairs. The instanced path saved 1.58 ms on average in this test. That leaves about 2.75 ms to find for sustained 90 fps.

I repeated the image checks on `aaa_bangalore_wednesday` with simulated movement. With t in arena updates I set pitch to −10 + 8 sin(0.01t), yaw to 22 cos(0.02t), roll to 10 sin(0.02t) in degrees, and lateral movement to 0.1 sin(0.03t) metres. I rotated both eye offsets with the head. Mean absolute errors were 0.16 and 0.77 at update 180, then 1.87 and 3.30 at 450 near the wall. All four profile comparisons peaked at zero shift. In another run I injected a missed draw at pair 200. The plugin logged one withheld pair, Unity logged the camera fallback and SteamVR reached 750 submissions at frame 751 with no failed pairs.
