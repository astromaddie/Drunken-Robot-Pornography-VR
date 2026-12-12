"""Generate the SteamVR action manifest and the Frame default binding."""
import json
from pathlib import Path
import sys

controls = [
    ("move", "left", "thumbstick", "Move"),
    ("cursor", "right", "thumbstick", "Cursor"),
    ("select", "right", "a", "Select"),
    ("cancel", "right", "b", "Cancel"),
    ("extra", "right", "x", "Deploy Powerup"),
    ("aux", "right", "y", "Gargle"),
    ("jump", "left", "trigger", "Jump"),
    ("fire", "right", "trigger", "Fire / Select"),
    ("center", "left", "bumper", "Recenter"),
    ("start", "right", "menu", "Pause"),
    ("back", "left", "view", "Back"),
    ("play", "right", "bumper", "Jump"),
]


def write(folder):
    group = "/actions/game"
    sources, actions = [], []
    labels = {"language_tag": "en_us", group: "Drunken Robot Pornography VR"}
    for name, side, control, label in controls:
        path = group + "/in/" + name
        stick = control == "thumbstick"
        labels[path] = label
        actions.append(dict(name=path, type="vector2" if stick else "boolean"))
        sources.append(dict(path=f"/user/hand/{side}/input/{control}",
                            mode="joystick" if stick else "button",
                            inputs={"position" if stick else "click": {"output": path}}))
        if name == "fire":
            sources[-1]["parameters"] = dict(click_activate_threshold="0.60",
                                              click_deactivate_threshold="0.45")
    aim = group + "/in/aim"
    labels[aim] = "Aim"
    actions.append(dict(name=aim, type="pose", requirement="optional"))
    poses = [dict(output=aim, path="/user/hand/right/pose/openxr_aim")]
    filename = "drp_frame.json"
    default = dict(controller_type="frame_controller", binding_url=filename)
    manifest = dict(action_sets=[dict(name=group, usage="leftright")],
                    actions=actions, default_bindings=[default], localization=[labels])
    binding = dict(controller_type="frame_controller", name="Drunken Robot Pornography VR",
                   bindings={group: dict(sources=sources, poses=poses)})
    for path, data in [("drp_actions.json", manifest), (filename, binding)]:
        (folder / path).write_text(json.dumps(data, indent=2) + "\n")


if __name__ == "__main__":
    write(Path(sys.argv[1]))
