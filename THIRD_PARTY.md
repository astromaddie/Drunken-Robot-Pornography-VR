# Third-party Components

The compiled kit includes the Win32 OpenVR loader from [Valve's OpenVR SDK](https://github.com/ValveSoftware/openvr/tree/ae46a8dd0172580648c8922658a100439115d3eb) at commit `ae46a8dd0172580648c8922658a100439115d3eb`. I build the bridge against the matching C header. The [BSD license](https://github.com/ValveSoftware/openvr/blob/ae46a8dd0172580648c8922658a100439115d3eb/LICENSE) is in `OpenVR-LICENSE.txt` in the ZIP.

The installer uses [Mono.Cecil 0.11.5](https://www.nuget.org/packages/Mono.Cecil/0.11.5) to patch the player's own assemblies. Its [MIT license](https://github.com/jbevain/cecil/blob/0.11.5/LICENSE.txt) is in `Mono.Cecil-LICENSE.txt` in the ZIP.

The game, Unity runtime and Steamworks files come from your Steam installation. They aren't part of this download. This is an unofficial mod.
