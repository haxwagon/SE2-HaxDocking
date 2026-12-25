"""Read built FBXs and validate the game-frame ports and rotating convex envelopes."""
import sys,math,bpy,json,struct
from pathlib import Path
from mathutils import Vector
sys.path.insert(0,str(Path(__file__).resolve().parent))
import sdk

def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))
def asset(path):
    expected=sdk.identity(path.relative_to(sdk.assets).as_posix())
    assert read(Path(str(path)+'.meta'))['$Value']['AssetID']==expected
    return '{G}'+expected

def distance(points):
    """Distance to closest polygon edge in the axial projection."""
    d=1e5
    for i,p in enumerate(points):
        a=Vector((p.x,p.z));b=Vector((points[(i+1)%len(points)].x,points[(i+1)%len(points)].z))
        t=min(1,max(0,-a.dot(b-a)/(b-a).length_squared))
        d=min(d,(a+(b-a)*t).length)
    return d

def check_open_walls(name,points,mesh):
    # Look from the aisle down both open routes. For each wall sample,
    # only the nearest visible face should occupy that depth.
    from mathutils import geometry
    fly='Fly' in name
    for axis,extent,other in [(0,.5 if fly else 1.25,.5 if fly else .75),
                              (1,.5 if fly else .75,.5 if fly else 1.25)]:
        for sign in (-1,1):
            direction=Vector((sign,0,0) if axis==0 else (0,sign,0))
            walls=[]
            for tri in mesh.loop_triangles:
                pts=[points[j] for j in tri.vertices]
                if (pts[1]-pts[0]).cross(pts[2]-pts[0]).dot(direction)>=0:continue
                if min(p[axis]*sign for p in pts)>extent+.15:continue
                if max(p[axis]*sign for p in pts)<extent-.15:continue
                walls.append((pts,min(p.z for p in pts),max(p.z for p in pts)))
            for end in (-1,1):
                for i in range(65):
                    z=end*(1.24+i*.027)
                    for j in range(9):
                        origin=Vector((0,0,z))
                        origin[1-axis]=other*(j-4.027)/4.5
                        depths=[]
                        for pts,lo,hi in walls:
                            if not lo<z<hi:continue
                            hit=geometry.intersect_ray_tri(*pts,direction,origin,True)
                            if hit is not None:depths.append(hit.dot(direction))
                        depths.sort()
                        if len(depths)>1:
                            assert depths[1]-depths[0]>.0001,(name,axis,sign,origin,depths)
    print("PASS open doorway surface depths",name,flush=True)

def validate(name,width,height,head):
    path=sdk.assets/name
    door_half=.75 if "Large" in name else .5
    clearance=.25 if "Large" in name else .025
    folder=path/'Geometry'
    bound=read(path/(name+'_Model.partialdef'))['$Value']['Manipulator']
    ports={}
    pivot=Vector((.125,.125,.125))
    for change in bound['Dummies']['Changed']:
        d=change['Value']
        pt=d['Transform']['Transform']['Position']
        p=Vector((pt['X'],pt['Y'],pt['Z']))-pivot
        if d['Name']=='Pivot':
            assert p.length<1e-5 and d['Transform']['EulerHint']['X']==90
        elif d['Name'].startswith('Conveyor'):ports[d['Name']]=p
    assert len(ports)==((10 if head else 8) if width==6 else (4 if head else 2)),ports
    collision=folder/(name+'_collision.gltf')
    doc=read(collision)
    if width==6:assert len(doc["nodes"])<=7,name
    data=(folder/doc['buffers'][0]['uri']).read_bytes()
    clear=999
    maxradius=0
    for i,node in enumerate(doc['nodes']):
        assert node['translation']==list(pivot)
        def buffer(idx):
            view=doc['bufferViews'][idx]
            return data[view['byteOffset']:view['byteOffset']+view['byteLength']]
        p=[Vector(pt) for pt in struct.iter_unpack('<3f',buffer(2*i))]
        centre=sum(p,Vector((0,0,0)))/len(p)
        for a,b,c in struct.iter_unpack('<3H',buffer(2*i+1)):
            assert (p[b]-p[a]).cross(p[c]-p[a]).dot(p[a]-centre)>0,(name,i)
            normal=(p[b]-p[a]).cross(p[c]-p[a]).normalized()
            assert all(normal.dot(q-p[a])<.00001 for q in p),(name,i,a,b,c)
        if width==6:
            # Both diametric routes remain open through the full depth of the
            # bearing. Allow 10 mm margin per jamb for final motor tolerance.
            edge=(.5 if "Fly" in name else 1.25) if head else (1.1 if "Fly" in name else 1.35)
            assert min(v.y for v in p)>=door_half-.0001 or max(v.y for v in p)<=.0001-door_half or min(v.x for v in p)>=edge-.0001 or max(v.x for v in p)<=-edge+.0001,(name,i)
        clear=min(clear,distance(p[:len(p)//2]))
        # The medium end plates overhang the ring radially. They sit 110 mm
        # past its ends, so check the axial gap before excluding them.
        if name=='RotorMedium' and i>0:
            assert min(abs(v.y) for v in p)>=.65999 and min(v.y for v in p)*max(v.y for v in p)>0
            assert all(abs(abs(v.x)-.75)<1e-5 and abs(abs(v.z)-.75)<1e-5 for v in p)
        else:maxradius=max(maxradius,max(math.hypot(v.x,v.z) for v in p))
        for v in p:
            assert abs(v.x)<width/2+1e-5 and abs(v.y)<height/2+1e-5 and abs(v.z)<width/2+1e-5
        if head:
            # Rotation about Y leaves this bound invariant for all angles.
            assert max(abs(v.y) for v in p)<=height/2-clearance+.00001,(name,i,"ring touches next collar")
        if name=='RotorLarge':
            # Rectangular axial opening. The 0.75 m half-width only applies
            # at the ends, while the radial aisle retains its full height.
            assert (min(v.x for v in p)>=1.34999 or max(v.x for v in p)<=-1.34999 or
                    ((min(v.y for v in p)>=1.27499 or max(v.y for v in p)<=-1.27499) and
                     (min(v.z for v in p)>=.74999 or max(v.z for v in p)<=-.74999)))
    if name=='RotorFly':assert clear>=1.099
    if name=='RotorLarge':assert abs(clear-.75)<.00001
    if name=='RotorLargeHead':
        assert abs(height-2*1.25-.5)<.00001
        print('PASS 3 m core pitch, 0.5 m clear between centered 2.5 m attachments')
    if not head and width<6:clear=0
    print('Collision',name,len(doc['nodes']),clear,maxradius,flush=True)
    if name=='RotorMedium':assert len(doc['nodes'])==3
    if name=='RotorLarge':assert len(doc['nodes'])==6
    for stage,suffix in enumerate(('_Foundation','_Assembly','')):
        model=folder/(name+suffix+'.model')
        assert bound['BuildProgressModels'][stage]['Value']['Model']==asset(model)
        block=read(model)['$Value']
        assert block['CollisionShapesAsset']['AssetReference']==asset(collision)
        numbers=[]
        for lod,ref in enumerate(block['GeometryAssets']):
            fbx=folder/(name+suffix+(f'_LOD{lod}' if lod else '')+'.fbx')
            assert ref['AssetReference']==asset(fbx)
            bpy.ops.wm.read_factory_settings(use_empty=True)
            bpy.ops.import_scene.fbx(filepath=str(fbx))
            ob,=bpy.context.scene.objects
            mesh=ob.data
            assert not mesh.validate(verbose=True)
            mesh.calc_tangents()
            pts=[]
            for v in mesh.vertices:
                x,y,z=ob.matrix_world@v.co
                pt=Vector((x,z,-y))-pivot
                assert all(math.isfinite(q) and abs(q)<n/2+1e-5 for q,n in zip(pt,(width,height,width))),(name,pt)
                if width==6 and lod<=1:assert abs(pt.x)>=(.495 if "Fly" in name else 1.245) or abs(pt.y)>=door_half-.0201,(name,pt)
                if head and width==6:
                    assert abs(pt.y)<=height/2-clearance+.00001,(name,stage,lod,pt)
                pts.append(pt)
            if stage==2 and lod==0 and width==6:check_open_walls(name,pts,mesh)
            if stage==2 and lod==0 and name in ('RotorMedium','RotorLarge'):
                # Require a flush mounting surface at each 25 cm grid sample
                # inside the stationary perimeter except sockets and terminal.
                from mathutils.bvhtree import BVHTree
                for sign in (-1,1):
                    surfaces=[tuple(t.vertices) for t in mesh.polygons if all(abs(pts[i].y-sign*height/2)<.00001 for i in t.vertices)]
                    tree=BVHTree.FromPolygons(pts,surfaces,all_triangles=True)
                    count=0
                    for ix in range(-8,8):
                        for iz in range(-8,8):
                            x,z=(ix+.5)*.25,(iz+.5)*.25
                            if name=='RotorMedium':
                                if max(abs(x),abs(z))>.75:continue
                            else:
                                if math.hypot(x,z)>2.09 or (abs(x)<1.25 and abs(z)<.75):continue
                            if any(abs(p.x-x)<.25 and abs(p.z-z)<.25 and p.y*sign>0 for p in ports.values()):continue
                            if sign==1 and abs(x)<.22 and abs(z+(.51 if name=='RotorMedium' else 1.81))<.105:continue
                            hit=tree.ray_cast(Vector((x,sign*(height/2+.1),z)),Vector((0,-sign,0)))
                            assert hit[0] is not None,(name,sign,x,z)
                            count+=1
                    print('PASS flush mounting samples',name,sign,count)
            uv=mesh.uv_layers.active.data
            for tri in mesh.polygons:
                assert tri.area>1e-10
                a,b,c=(uv[k].uv.to_3d() for k in tri.loop_indices)
                assert (b-a).cross(c-a).length>1e-10
            for k in mesh.loops:
                assert abs(k.normal.length-1)<1e-3 and abs(k.tangent.length-1)<1e-3
                assert abs(k.normal.dot(k.tangent))<1e-3
            if lod<2 and stage:
                yellow={i for p in mesh.polygons if mesh.materials[p.material_index].name=='PaintedMetalYellow' for i in p.vertices}
                for key,centre in ports.items():
                    axis=max(range(3),key=lambda i:abs(centre[i])) if head else 1
                    offsets=[pts[i]-centre for i in yellow if abs(abs(pts[i][axis]-centre[axis])-.0005)<1e-5]
                    rim=.219 if width==6 and (not head or axis==2) else .204
                    for d in set(range(3))-{axis}:
                        for s in (-1,1):
                            assert sum(abs(v[d]-rim*s)<1e-5 for v in offsets)>=2,(name,key,lod,d,s)
            numbers.append(len(mesh.polygons))
        assert all(a>b for a,b in zip(numbers,numbers[1:]))
        print('PASS',name+suffix,numbers,flush=True)
    return clear if head else maxradius

for size,w,h in [('Small',1.5,1),('Medium',3,1.5),('Large',6,3),('Fly',6,2)]:
    outer=validate('Rotor'+size,w,h,False)
    inner=validate('Rotor'+size+'Head',w,h,True)
    assert inner-outer>.025,(size,outer,inner)
    print('PASS swept gap',size,inner-outer,flush=True)
