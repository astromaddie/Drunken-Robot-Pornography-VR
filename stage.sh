#!/bin/sh
# stage.sh DEPOT EMPTY_DESTINATION
set -eu
src=$(cd "$(dirname "$0")" && pwd)
depot=$(cd "$1" && pwd)
dest=$2
test ! -e "$dest"
: "${CECIL:?set CECIL to Mono.Cecil.dll}"
work=$(mktemp -d)
trap 'rm -r "$work"' EXIT
sh "$src/build.sh" "$work"
d=$depot/DRP_Data/Managed
cp "$src/Patch.cs" "$src/FrameVR.cs" "$work/"
(cd "$work" && . "$src/managed.sh")
mkdir "$dest"
cp -R "$depot/DRP_Data" "$dest/"
cp "$depot/DRP.exe" "$depot/steam_api.dll" "$depot/controller.vdf" "$work/openvr_api.dll" "$dest/"
cp "$work/DRPBridge.dll" "$dest/DRP_Data/Plugins/"
cp "$work/FrameVR.dll" "$dest/DRP_Data/Managed/"
cp "$work/patched.dll" "$dest/DRP_Data/Managed/Assembly-CSharp.dll"
python3 "$src/bindings.py" "$dest"
# A steam_appid.txt beside the player makes Steam track the store entry
# instead of the VR shortcut. Pass the store ID only to the game process.
printf '%s\n' 'Steam shortcut launch options' 'SteamAppId=209060 WINEDLLOVERRIDES=winepulse.drv=d %command% -force-d3d11 -force-gfx-mt -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -adapter 0 -logFile drp-unity.log'
