"""Export assembled static placement meshes. Source rigs stay in the original .blend files."""
from pathlib import Path
import bpy, json, uuid, math, struct
from mathutils import Vector

root=Path(__file__).resolve().parents[1]
project=next((root/'Mod').glob('*/*.vrgproj'))
assets=project.parent/'Assets'
namespace=uuid.UUID(json.loads(project.read_text())['$Value']['ProjectID']['Guid'])
import sys
sys.path.insert(0,str(Path(__file__).resolve().parent))
from dock_materials import materials, palette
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
    for i,(position,quad,depth) in enumerate(boxes):
        corners=[(a,b,c) for c in (-depth/2,depth/2) for a,b in quad]
        indices=[0,2,1,0,3,2,4,5,6,4,6,7]
        for j in range(4):
            k=(j+1)%4
            indices.extend((j,k,k+4,j,k+4,j+4))
        for pt in corners:blob.extend(struct.pack('<3f',*pt))
        blob.extend(struct.pack('<36H',*indices))
        doc['bufferViews'].extend([{'buffer':0,'byteOffset':len(blob)-168,'byteLength':96,'target':34962},
                                   {'buffer':0,'byteOffset':len(blob)-72,'byteLength':72,'target':34963}])
        doc['accessors'].extend([{'bufferView':i*2,'componentType':5126,'count':8,'type':'VEC3','min':list(map(min,zip(*corners))),'max':list(map(max,zip(*corners)))},
                                 {'bufferView':i*2+1,'componentType':5123,'count':36,'type':'SCALAR'}])
        doc['meshes'].append({'name':'Section'+str(i),'primitives':[{'attributes':{'POSITION':i*2},'indices':i*2+1}]})
        shapes['colliders'].append({'collisionSystems':['System_0'],'collideWithSystems':['System_0'],'convex':{'mesh':i}})
        doc['nodes'].append({'mesh':i,'name':'Collision_'+str(i),'translation':position,
            'extensions':{'MSFT_rigid_bodies':{'rigidBody':{'inverseMass':1},'collider':i,'physicsMaterial':0}}})
    binary=path.with_suffix('.bin')
    binary.write_bytes(blob)
    doc['buffers']=[{'byteLength':len(blob),'uri':binary.name}]
    write(path,doc)
    metadata(binary)
    return metadata(path)
def export(file):
    bpy.ops.wm.open_mainfile(filepath=str(file))
    key=file.stem
    scene=bpy.context.scene
    from service_ports import rebuild_ports
    from solid_walls import iris_mount
    rebuild_ports(scene)
    scene.frame_set(1)
    folder=assets/key/'Geometry'
    folder.mkdir(exist_ok=True)
    metadata(folder)
    # The assembler supplies dimensions, origin and orientation for this family.
    crew=key.startswith('Walkthrough')
    width,depth,face=(2.5,1.25,-.625) if crew else (1.5,1,-.375)
    # FBX maps Blender (x, y, z) to (x, z, -y). Match DockVisual's local
    # position (.125 - v.x, .125 + v.y, face - v.z) at the open rest pose.
    def transform(v):return (.125-v.x,v.z-face,.125+v.y)
    # Each convex segment reaches the square hull. Its inside edge is tangent
    # to the specified bore so no collider cuts across the crew opening.
    count=16
    radius=(1.15 if crew else .48)/math.cos(math.pi/count)
    def edge(index):
        a=math.tau*(index%count)/count
        x,y=math.cos(a),math.sin(a)
        outer=width/(2*max(abs(x),abs(y)))
        return (radius*x,radius*y),(outer*x,outer*y)
    boxes=[]
    for i in range(count):
        inner0,outer0=edge(i)
        inner1,outer1=edge(i+1)
        boxes.append(([.125,.125,face+depth/2],[inner0,outer0,outer1,inner1],depth))
    objects=[o for o in scene.objects if o.type in ('MESH','CURVE','FONT') and not o.hide_render and not o.name.startswith(('Woven sleeve','Drum tracer'))]
    for ob in objects:
        if ob.type=='CURVE':
            ob.data.bevel_resolution=0
            ob.data.resolution_u=2
    bpy.context.view_layer.update()
    deps=bpy.context.evaluated_depsgraph_get()
    # SE2 highlights the FBX object property "section" named by the use dummy.
    # Keep the static ports independently visible when replacing the moving body.
    groups={'Fracture_01':([],[],[])}
    for ob in objects:
        source=ob if ob.type=='MESH' else ob.evaluated_get(deps)
        geo=ob.data if ob.type=='MESH' else source.to_mesh()
        panel=ob.name.split('.')[0]=='Service panel'
        section='Fracture_01'
        if panel:
            x,y,z=ob.matrix_world.translation
            side=('Left' if x>0 else 'Right') if abs(x)>abs(y) else ('Top' if y>0 else 'Bottom')
            section='SmallConveyor_'+side+'_01'
        vertices,faces,slots=groups.setdefault(section,([],[],[]))
        start=len(vertices)
        pose=iris_mount(ob)@ob.matrix_world if crew else ob.matrix_world
        vertices.extend(transform(pose@v.co) for v in geo.vertices)
        mat=('Service_' if panel else '')+palette(ob.active_material,ob.name)
        for tri in geo.loop_triangles:
            if tri.area>1e-14:
                faces.append(tuple(start+j for j in tri.vertices))
                slots.append(mat)
        if ob.type!='MESH':source.to_mesh_clear()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    assert len(groups)==5, 'Expected four service ports and a dock body'
    return ({k:v for k,v in groups.items() if k.startswith('SmallConveyor_')},
            collision(folder/(key+'_collision.gltf'),boxes))

def export_model(folder,key,groups,collider=None):
    if '--walkthrough-ports' in sys.argv and (not key.startswith('Walkthrough') or
            not any(section.startswith('SmallConveyor_') for section in groups)):
        # Keep existing binary assets untouched when only the port centers change.
        model=folder/(key+'.model')
        assert model.is_file()
        return identity(model.relative_to(assets).as_posix())
    used=sorted({name for _,_,slots in groups.values() for name in slots})
    mats={name:bpy.data.materials.new(name) for name in used}
    for section,(vertices,faces,slots) in groups.items():
        mesh=bpy.data.meshes.new(section)
        mesh.from_pydata(vertices,[],faces)
        mesh.update()
        obj=bpy.data.objects.new(section,mesh)
        bpy.context.collection.objects.link(obj)
        if section!='Fracture_01':obj['section']=section
        names=sorted(set(slots))
        for name in names:mesh.materials.append(mats[name])
        uv=mesh.uv_layers.new(name='UVMap')
        for face,name in zip(mesh.polygons,slots):
            face.material_index=names.index(name)
            axis=max(range(3),key=lambda i:abs(face.normal[i]))
            for j in face.loop_indices:
                pos=mesh.vertices[mesh.loops[j].vertex_index].co
                uv.data[j].uv=(pos[(axis+1)%3],pos[(axis+2)%3])
    fbx=folder/(key+'.fbx')
    bpy.ops.export_scene.fbx(filepath=str(fbx),object_types={'MESH'},use_mesh_modifiers=False,bake_anim=False,
        axis_forward='-Z',axis_up='Y',apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',use_tspace=True,use_custom_props=True)
    ref=metadata(fbx)
    zero=dict(X=0,Y=0,Z=0)
    model=folder/(key+'.model')
    doc={'$Bundles':{'System.Runtime':'1.0.0.0','VRage':'4.1.1.97'},'$Type':'VRage:Keen.VRage.ContentPipeline.Models.ModelAssetData','$Value':{
      'MaterialAssignments':[{'MaterialName':s,'MaterialReference':materials['PaintedMetalColorable' if s=='PaintedMetalGrey' and ('Leaf' in key or key.endswith(('FixedClosed','TelescopingClosed'))) else s.removeprefix('Service_')]} for s in used],
      'MaterialStateOverrides':[],'GeometryAssets':[{'AssetReference':ref,'UsedMaterials':used,
          'Transformations':{'Translation':zero,'Rotation':zero,'Scale':1}}],
      'SuggestedModelSize':None}}
    doc['$Value']['CollisionShapesAsset']={'AssetReference':collider,'GroupsByFracture':[]}
    write(model,doc)
    asset_id=metadata(model)
    print(key,asset_id,sum(len(f) for _,f,_ in groups.values()),'triangles')
    for obj in list(bpy.data.objects):bpy.data.objects.remove(obj,do_unlink=True)
    for mat in mats.values():bpy.data.materials.remove(mat,do_unlink=True)
    return asset_id.removeprefix('{G}')

placements={file.stem:export(file) for file in sorted((root/'models/blocks').glob('*/*.blend'))}
from motion import bake_motion
bake_motion(root,assets,metadata,export_model,placements)


