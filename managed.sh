# Source with d set to the original Managed folder, CECIL to Mono.Cecil.dll
echo "27a9085c6c9321005b3ca52389bf1fb6a15e4be32da71f98d3a6db2fe30238f7  $d/Assembly-CSharp.dll" | sha256sum -c -
mcs -r:System.Core -r:"$CECIL" -out:Patch.exe Patch.cs
mcs -noconfig -nostdlib -r:"$d/mscorlib.dll" -r:"$d/System.dll" -r:"$d/UnityEngine.dll" -r:"$d/Assembly-CSharp-firstpass.dll" -r:"$d/Assembly-CSharp.dll" -target:library -out:FrameVR.dll FrameVR.cs
mono Patch.exe "$d/Assembly-CSharp.dll" FrameVR.dll patched.dll
