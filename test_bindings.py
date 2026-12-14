"""Check the generated SteamVR profile against the Frame controller layout."""
import json
from pathlib import Path
from tempfile import TemporaryDirectory

import bindings


def test_frame():
    with TemporaryDirectory() as tmp:
        root = Path(tmp)
        bindings.write(root)
        manifest = json.loads((root / "drp_actions.json").read_text())
        default, = manifest["default_bindings"]
        profile = json.loads((root / default["binding_url"]).read_text())

    assert profile["controller_type"] == default["controller_type"] == "frame_controller"
    group = "/actions/game"
    actions = {a["name"]: a["type"] for a in manifest["actions"]}
    assert len(actions) == len(manifest["actions"])
    for language in manifest["localization"]:
        assert len({language[name] for name in actions}) == len(actions)

    bound = profile["bindings"][group]
    expected = {
        "left": {"thumbstick": "move", "trigger": "jump", "view": "back"},
        "right": {"thumbstick": "cursor", "trigger": "fire", "bumper": "play",
                  "menu": "start", "a": "select", "b": "cancel", "x": "extra", "y": "aux"},
    }
    sources = {s["path"]: s for s in bound["sources"]}
    assert len(sources) == len(bound["sources"]) == sum(map(len, expected.values()))
    for hand, buttons in expected.items():
        for control, name in buttons.items():
            source = sources[f"/user/hand/{hand}/input/{control}"]
            path = f"{group}/in/{name}"
            stick = control == "thumbstick"
            assert source["mode"] == ("joystick" if stick else "button")
            assert source["inputs"] == {"position" if stick else "click": {"output": path}}
            assert actions.pop(path) == ("vector2" if stick else "boolean")
    assert bound["poses"] == [dict(path="/user/hand/right/pose/openxr_aim", output=group + "/in/aim")]
    assert actions.pop(group + "/in/aim") == "pose"
    assert len(bound["haptics"]) == 2
    for hand in expected:
        path = f"{group}/out/{hand}"
        assert dict(path=f"/user/hand/{hand}/output/haptic", output=path) in bound["haptics"]
        assert actions.pop(path) == "vibration"
    assert not actions


if __name__ == "__main__":
    test_frame()
    print("Frame paths, actions and localized names passed")
