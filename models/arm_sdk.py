"""SE2 static block exporter based on HaxInventory, with geometry quality gates."""
from pathlib import Path
import bpy, json, uuid, struct, math

root=Path(__file__).resolve().parents[1]
project=root/'Mod/HaxMechanical/HaxMechanical.vrgproj'
assets=project.parent/'Assets'
namespace=uuid.UUID(json.loads(project.read_text(encoding='utf-8-sig'))['$Value']['ProjectID']['Guid'])
materials={
 'EmissiveOff':'d2648963-ef2b-442d-af7b-ee3d79dad677',
 'ClearGlass':'30072ea8-c740-4a4c-8c5c-1276d102d939',
 'EmissiveWhite':'8ffced10-c911-4a5a-921f-075ee31ca2cc',
 'PaintedMetalColorable':'be89c5c3-25ce-42e9-93f9-72ba32c3d8a7',
 'PaintedMetalDarker':'cb933a73-bce4-4224-a7d8-c5083935dac8',
 'PaintedMetalGrey':'9db1117a-b2a1-4fa1-a536-19a35139c3fc',
 'PaintedMetalYellow':'d74fe97a-dbf1-4b0f-8e1b-90f6fa3b1b27',
 'Rubber':'ea603341-6e46-42f7-afae-ce60b8848ec5',
 'PlasticWhite':'37d1248f-e8e7-4932-8bcd-68fe5492fff3',
 'BrushedMetal':'0c3be477-8bff-4e2c-8a0e-d7d842905ae9',
 'EmissiveGreen':'78f2cbaa-112e-4068-99e7-c146d4da58f2'}
def identity(key):return str(uuid.uuid5(namespace,key))
def write(path,doc):path.write_text(json.dumps(doc,indent=2)+'\n',encoding='utf8')
def metadata(path):
    uid=identity(path.relative_to(assets).as_posix())
    write(Path(str(path)+'.meta'),{'$Bundles':{'System.Runtime':'1.0.0.0','VRage':'4.1.1.97'},'$Type':'VRage:Keen.VRage.ContentPipeline.Metafiles.MetaData','$Value':{'AssetID':uid,'InternalItems':[]}})
    return '{G}'+uid
def collision(path,boxes):
    blob=bytearray()
    bodies={'physicsMaterials':[{'staticFriction':.5,'dynamicFriction':.5,'restitution':0}]}
    shapes={'colliders':[]}
    extensions={'MSFT_collision_primitives':shapes,'MSFT_rigid_bodies':bodies}
    doc={'asset':{'version':'2.0'},'extensionsUsed':list(extensions),'extensions':extensions,
         'scene':0,'scenes':[{'nodes':list(range(len(boxes)))}],'nodes':[],'meshes':[],'accessors':[],'bufferViews':[]}
    for i,(position,size) in enumerate(boxes):
        # Convex annular sectors are extruded along game Y. The base loop
        # runs clockwise in XZ to keep the outward top normal pointing +Y.
        corners=size
        lo=[min(v[i] for v in corners) for i in range(3)]
        hi=[max(v[i] for v in corners) for i in range(3)]
        n=len(corners)//2
        indices=[]
        for j in range(1,n-1):indices.extend((0,j+1,j,n,n+j,n+j+1))
        for j in range(n):
            k=(j+1)%n
            indices.extend((j,k,k+n,j,k+n,j+n))
        base=len(blob)
        for pt in corners:blob.extend(struct.pack('<3f',*pt))
        blob.extend(struct.pack('<%dH'%len(indices),*indices))
        doc['bufferViews'].extend([{'buffer':0,'byteOffset':base,'byteLength':n*24,'target':34962},
                                   {'buffer':0,'byteOffset':base+n*24,'byteLength':2*len(indices),'target':34963}])
        doc['accessors'].extend([{'bufferView':i*2,'componentType':5126,'count':n*2,'type':'VEC3','min':lo,'max':hi},
                                 {'bufferView':i*2+1,'componentType':5123,'count':len(indices),'type':'SCALAR'}])
        doc['meshes'].append({'name':'Section'+str(i),'primitives':[{'attributes':{'POSITION':i*2},'indices':i*2+1}]})
        shapes['colliders'].append({'collisionSystems':['System_0'],'collideWithSystems':['System_0'],'convex':{'mesh':i}})
        doc['nodes'].append({'mesh':i,'name':f'Fracture_{i+1:02}','translation':position,
            'extensions':{'MSFT_rigid_bodies':{'rigidBody':{'inverseMass':1},'collider':i,'physicsMaterial':0}}})
    binary=path.with_suffix('.bin')
    binary.write_bytes(blob)
    doc['buffers']=[{'byteLength':len(blob),'uri':binary.name}]
    write(path,doc)
    metadata(binary)
    return metadata(path)
def geometry(folder,key,vertices,faces,slots,fractures=4):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    mesh=bpy.data.meshes.new('Fracture_01')
    mesh.from_pydata(vertices,[],faces)
    mesh.update()
    obj=bpy.data.objects.new('Fracture_01',mesh)
    bpy.context.collection.objects.link(obj)
    sections=[getattr(m,'section',None) for m in slots]
    slots=list(map(str,slots))
    used=sorted(set(slots))
    for name in used:mesh.materials.append(bpy.data.materials.new(name))
    uv=mesh.uv_layers.new(name='UVMap')
    for face,name in zip(mesh.polygons,slots):
        face.material_index=used.index(name)
        axis=max(range(3),key=lambda i:abs(face.normal[i]))
        for j in face.loop_indices:
            pos=mesh.vertices[mesh.loops[j].vertex_index].co
            uv.data[j].uv=(pos[(axis+1)%3],pos[(axis+2)%3])
    assert len(faces)==len(slots) and 0<len(used)<=8
    mesh.calc_tangents(uvmap=uv.name)
    uv=mesh.uv_layers.active
    seen=set()
    for face in mesh.polygons:
        assert len(face.vertices)==3 and face.area>1e-10,(key,face.index,face.area)
        triangle=tuple(sorted(tuple(round(a,6) for a in mesh.vertices[i].co) for i in face.vertices))
        assert triangle not in seen,(key,'duplicate triangle',triangle)
        seen.add(triangle)
        assert all(math.isfinite(c) for p in triangle for c in p)
        a,b,c=[uv.data[i].uv.to_3d() for i in face.loop_indices]
        assert (b-a).cross(c-a).length>1e-10,(key,face.index,"UV",a,b,c,triangle,face.normal)
        for i in face.loop_indices:
            loop=mesh.loops[i]
            assert abs(loop.normal.length-1)<1e-3 and abs(loop.tangent.length-1)<1e-3
            assert abs(loop.tangent.dot(loop.normal))<1e-3
    if 'Fractured' in key:
        # Match each mesh to its named collision hull. One contiguous piece
        # per wall for Keen's mechanical collider provider.
        bpy.data.objects.remove(obj,do_unlink=True)
        bpy.data.meshes.remove(mesh)
        for j in range(fractures):
            start=len(vertices)*j//fractures
            end=len(vertices)*(j+1)//fractures
            indices=[i for i,tri in enumerate(faces) if start<=tri[0]<end]
            tris=[tuple(i-start for i in faces[index]) for index in indices]
            mesh=bpy.data.meshes.new(f'Fracture_{j+1:02}')
            mesh.from_pydata(vertices[start:end],[],tris)
            mesh.update()
            obj=bpy.data.objects.new(mesh.name,mesh)
            obj["GROUP"]=f'Fracture_{j+1:02}'
            obj["COLLIDERMESHGROUPS"]=f'Fracture_{j+1:02}'
            bpy.context.collection.objects.link(obj)
            for name in used:mesh.materials.append(bpy.data.materials[name])
            uv=mesh.uv_layers.new(name='UVMap')
            for face,name in zip(mesh.polygons,(slots[index] for index in indices)):
                face.material_index=used.index(name)
                axis=max(range(3),key=lambda i:abs(face.normal[i]))
                for k in face.loop_indices:
                    pos=mesh.vertices[mesh.loops[k].vertex_index].co
                    uv.data[k].uv=(pos[(axis+1)%3],pos[(axis+2)%3])
    elif any(sections):
        # Partition existing triangles. Never overlay a second mesh on a port.
        bpy.data.objects.remove(obj,do_unlink=True)
        bpy.data.meshes.remove(mesh)
        for section in dict.fromkeys(sections):
            indices=[i for i,s in enumerate(sections) if s==section]
            remap={v:j for j,v in enumerate(sorted({v for i in indices for v in faces[i]}))}
            tris=[tuple(remap[v] for v in faces[i]) for i in indices]
            mesh=bpy.data.meshes.new(section or 'Fracture_01')
            mesh.from_pydata([vertices[v] for v in remap],[],tris)
            mesh.update()
            obj=bpy.data.objects.new(mesh.name,mesh)
            if section:obj['section']=section
            bpy.context.collection.objects.link(obj)
            names=sorted({slots[i] for i in indices})
            for name in names:mesh.materials.append(bpy.data.materials[name])
            uv=mesh.uv_layers.new(name='UVMap')
            for face,index in zip(mesh.polygons,indices):
                face.material_index=names.index(slots[index])
                axis=max(range(3),key=lambda i:abs(face.normal[i]))
                for k in face.loop_indices:
                    pos=mesh.vertices[mesh.loops[k].vertex_index].co
                    uv.data[k].uv=(pos[(axis+1)%3],pos[(axis+2)%3])
    fbx=folder/(key+'.fbx')
    bpy.ops.export_scene.fbx(filepath=str(fbx),object_types={'MESH'},use_mesh_modifiers=False,bake_anim=False,
        axis_forward='-Z',axis_up='Y',apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',use_tspace=True,use_custom_props=True)
    print(key,len(faces),'triangles',len(used),'materials')
    zero=dict(X=0,Y=0,Z=0)
    return {'AssetReference':metadata(fbx),'UsedMaterials':used,
            'Transformations':{'Translation':zero,'Rotation':zero,'Scale':1}}

def build(folder,key,variants,boxes,shared_collider=None):
    levels=[geometry(folder,key+(f'_LOD{i}' if i else ''),*data,fractures=len(boxes)) for i,data in enumerate(variants)]
    used=sorted({m for level in levels for m in level['UsedMaterials']})
    if shared_collider is not None:
        expected=identity(shared_collider.relative_to(assets).as_posix())
        assert shared_collider.exists()
        assert json.loads(Path(str(shared_collider)+'.meta').read_text())['$Value']['AssetID']==expected
        collider='{G}'+expected
    else:
        collider=collision(folder/(key+'_collision.gltf'),boxes)
    model=folder/(key+'.model')
    write(model,{'$Bundles':{'System.Runtime':'1.0.0.0','VRage':'4.1.1.97'},'$Type':'VRage:Keen.VRage.ContentPipeline.Models.ModelAssetData','$Value':{
      'MaterialAssignments':[{'MaterialName':s,'MaterialReference':materials['PaintedMetalColorable' if key.endswith('Fractured') and s=='PaintedMetalDarker' else s]} for s in used],
      'MaterialStateOverrides':[],'GeometryAssets':levels,
      'SuggestedModelSize':None,'CollisionShapesAsset':{'AssetReference':collider,'GroupsByFracture':[]}}})
    print(key,metadata(model),'shared collider' if shared_collider else f'{len(boxes)} colliders')
