"""Run with blender -b --factory-startup --python-exit-code 1 -P tests/passage_ports.py."""
import json
from pathlib import Path

import bpy


assets = Path(__file__).resolve().parents[1] / "Mod/HaxMechanical/Assets"
for key in ("CompactArm", "CompactArmHead", "WalkthroughArm", "WalkthroughArmHead"):
    folder = assets / key
    data = json.loads((folder / f"{key}_Model.partialdef").read_text(encoding="utf-8-sig"))
    dummies = data["$Value"]["Manipulator"]["Dummies"]["Changed"]
    ports = [row["Value"] for row in dummies if row["Value"]["Name"].startswith("Conveyor")]
    assert len(ports) == 8
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(folder / "Geometry" / f"{key}.fbx"))
    yellow = set()
    for obj in bpy.context.scene.objects:
        if obj.type != "MESH":
            continue
        for poly in obj.data.polygons:
            if obj.data.materials[poly.material_index].name != "PaintedMetalYellow":
                continue
            for v in poly.vertices:
                x, y, z = obj.matrix_world @ obj.data.vertices[v].co
                yellow.add((x, z, -y))
    for port in ports:
        pos = port["Transform"]["Transform"]["Position"]
        centre = tuple(pos[k] for k in "XYZ")
        name = port["Name"]
        normal = 1 if name.startswith("ConveyorEnd") else 0 if name in ("ConveyorLeft", "ConveyorRight") else 2
        plane = [i for i in range(3) if i != normal]
        frame = [p for p in yellow if abs(p[normal]-centre[normal]) < .011
                 and all(abs(p[i]-centre[i]) < .23 for i in plane)]
        assert frame, (key, name, "missing yellow frame")
        for axis in plane:
            low = min(p[axis] for p in frame)
            high = max(p[axis] for p in frame)
            assert .409 < high-low < .413, (key, name, "frame span", high-low)
            assert abs((high+low)/2-centre[axis]) < .0001, (key, name, "offset", axis)
    print("PASS", key, "8 exported conveyor frames centred on connection points")
