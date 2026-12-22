"""Check exported native dock poses against the inspection and collision tracks in Blender."""
from pathlib import Path
import sys
import bpy
from mathutils import Quaternion,Vector
from mathutils.kdtree import KDTree

base=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(base/'models'))
from motion import read
assets=base/'Mod/HaxMechanical/Assets'
source=base/'models/inspection'

def check(path,body,iris,face):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(path))
    objects={o.name:o for o in bpy.context.selected_objects}
    assert len(objects)==5*bool(body)+bool(iris),path
    for side in ('Left','Right','Top','Bottom'):
        name='SmallConveyor_'+side+'_01'
        assert (name in objects)==bool(body),path
        if body:
            # Re-open every actual FBX, including moving shells. The transverse
            # center must occupy two whole cells on the stock 25 cm grid.
            port=objects[name]
            center=port.matrix_world@(sum((Vector(v) for v in port.bound_box),Vector())/8)
            transverse=center.z if side in ('Left','Right') else center.x
            assert abs(center.y+.375)<2e-6 and abs(transverse-.125)<2e-6,(path,name,center)
            radius=1.25 if face==-.625 else .75
            normal=center.x if side in ('Left','Right') else center.z
            sign=1 if side in ('Right','Top') else -1
            assert abs(normal-(.125+sign*radius))<.025,(path,name,normal)
    for name,expected in [('Fracture_01',body),('HaxIris',iris)]:
        if not expected:
            assert name not in objects
            continue
        obj=objects[name]
        assert len(obj.data.loop_triangles)*3==len(expected),(path,name)
        # The SDK FBX stores Y as depth and Z as height.
        tree=KDTree(len(obj.data.vertices))
        for i,v in enumerate(obj.data.vertices):
            tree.insert(obj.matrix_world@v.co,i)
        tree.balance()
        for x,y,z in expected:
            _,_,d=tree.find((.125-x,z-face,.125+y))
            assert d<.000002,(path,name,d)
    print('PASS',path.stem,len(body)//3,len(iris)//3,flush=True)

def points(tris):
    for t in tris:
        for i in (0,3,6):
            yield Vector(t[i:i+3])

for family,face in [('Compact',-.375),('Walkthrough',-.625)]:
    blades=[(p,t) for p,t in read(source/(family+'Fixed.hli')) if abs(p[5])>.01]
    if family=='Compact':
        # Rotation and translation are in-plane, so a gap between every
        # blade's depth interval is maintained across the entire stroke.
        bands=[]
        for pose,tris in blades:
            assert max(abs(c) for c in pose[2:5])<1e-6
            zs=[p.z for p in points(tris)]
            bands.append((min(zs),max(zs)))
            caps={round(t[2],6) for t in tris if max(t[2:9:3])-min(t[2:9:3])<1e-6}
            assert len(caps)==6,(pose,caps)
        bands.sort()
        assert len(bands)==20 and all(b[0]-a[1]>.00059 for a,b in zip(bands,bands[1:]))
        assert min(-z-.370 for band in bands for z in band)>.009
        assert max(-z-.370 for band in bands for z in band)<.082
        print('PASS compact iris: 20 independent blade depths, recessed behind face')
    opened=[]
    closed=[]
    for pose,tris in blades:
        q=Quaternion((pose[6],*pose[3:6])).normalized()
        delta=Vector(pose[:3])
        for point in points(tris):
            opened.append(point)
            closed.append(q@point+delta)
    for kind in ('Fixed','Telescoping'):
        key=family+kind
        folder=assets/key/'Geometry/Motion'
        mask={t[:9] for _,tris in blades for t in tris}
        base_points=[]
        parked=[]
        extended=[]
        for pose,tris in read(source/(key+'.hli')):
            body=[tri for tri in tris if tri[:9] not in mask]
            if pose[2]==0:base_points.extend(points(body))
            else:
                parked.extend(points(body))
                extended.extend(v+Vector((0,0,pose[2])) for v in points(body))
        check(folder/(key+'Stage0.fbx'),base_points,[],face)
        check(folder.parent/(key+'.fbx'),base_points+parked,[],face)
        check(folder/(key+'Closed.fbx'),[],closed,face)
        if kind=='Telescoping':
            for label,iris in [('Open',opened),('Closed',closed)]:
                check(folder/(key+'Travel'+label+'.fbx'),base_points,iris,face)
                suffix='' if label=='Open' else label
                check(folder/(key+'Extended'+suffix+'.fbx'),base_points+extended,iris,face)
