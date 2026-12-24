"""Add an owned native constraint slot to each of the four connector pairs."""
import json, pathlib, uuid
root=pathlib.Path(__file__).resolve().parents[1]/"Mod/HaxMechanical/Assets"
kind="VRage:Keen.VRage.Physics.Components.SharedMotionPhysicsConstraintComponent"
for name in ("CompactFixed","CompactTelescoping","WalkthroughFixed","WalkthroughTelescoping"):
    for side in ("Client","Server"):
        path=root/name/f"{name}_{side}Composition.partialdef"
        data=json.loads(path.read_text(encoding="utf-8-sig"))
        manip=data["$Value"]["Manipulator"]
        c=manip["Components"]
        key=str(uuid.uuid5(uuid.UUID(manip["Guid"]),"terrain-anchor"))
        if key in c["Keys"]:
            assert any(x["Index"]==c["Keys"].index(key) and x["Value"].get("Type")==kind for x in c["Changed"])
            assert c["Keys"][-1]==key
        else:
            assert not any(x["Value"].get("Type")==kind for x in c["Changed"])
            c["Changed"].append(dict(Kind="Insert",Index=len(c["Keys"]),Value=dict(Definition=None,Type=kind)))
            c["Keys"].append(key)
            path.write_text(json.dumps(data,indent=2,ensure_ascii=False)+"\n",encoding="utf-8",newline="\n")
        # Prefabs require one object builder slot per component, even when
        # the constraint has no serialized object builder of its own.
        prefab=root/name/f"{name}_{side}.partialdef"
        doc=json.loads(prefab.read_text(encoding="utf-8-sig"))
        entity=doc["$Value"]["Manipulator"]["_entity"]
        assert entity["Definition"]==manip["Guid"]
        builders={"$DeltaEncoded":True,"Keys":c["Keys"],
                  "Changed":[dict(Kind="Insert",Index=len(c["Keys"])-1,Value=None)],"Removed":[]}
        assert entity.get("ObjectBuilders",builders)==builders
        entity["ObjectBuilders"]=builders
        prefab.write_text(json.dumps(doc,indent=2,ensure_ascii=False)+"\n",encoding="utf-8",newline="\n")
