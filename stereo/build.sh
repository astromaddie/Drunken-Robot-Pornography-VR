#!/bin/sh
# Build the optional stereo DLLs against a staged DRPVR Managed directory.
set -eu
src=$(cd "$(dirname "$0")" && pwd)
managed=$(cd "$1" && pwd)
mkdir -p "$2"
cd "$2"
i686-w64-mingw32-gcc -O2 -Wall -Werror -shared -Wl,--kill-at \
    "$src/early.c" -static-libgcc -o d3d11.dll
i686-w64-mingw32-gcc -O2 -fno-strict-aliasing -std=c11 -Wall -Werror -shared \
    "$src/scene.c" -ldxguid -static-libgcc -o DRPStereo.dll
mcs -noconfig -nostdlib -r:"$managed/mscorlib.dll" -r:"$managed/System.dll" \
    -r:"$managed/UnityEngine.dll" -r:"$managed/Assembly-CSharp-firstpass.dll" \
    -r:"$managed/Assembly-CSharp.dll" -target:library -out:FrameVR.dll \
    -define:DRP_SINGLE_PASS "$src/../FrameVR.cs" "$src/SinglePass.cs"
