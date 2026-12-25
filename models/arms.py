"""Independent rectangular, open-centre habitat pistons. Blender 5 headless."""
from pathlib import Path
import bpy,sys,math
from mathutils import Vector
sys.path.insert(0,str(Path(__file__).resolve().parent))
import arm_sdk as sdk
from arm_defs import assets
white,grey,dark,yellow,light='PaintedMetalColorable','PaintedMetalGrey','PaintedMetalDarker','PaintedMetalYellow','EmissiveWhite'
def rotate(x,z,n):
    return [(x,z),(-z,x),(-x,-z),(z,-x)][n]
def shell(outer,inner,length,sleeve,lod,controls=False):
    v=[];f=[];m=[]
    def box(material,x,y,w,h,lo,hi,c=0):
        assert min(w,h,hi-lo)>0
        a=w/2;b=h/2
        pts=[(-a,-b),(a,-b),(a,b),(-a,b)]
        if c and not lod:
            pts=[(-a+c,-b),(a-c,-b),(a,-b+c),(a,b-c),(a-c,b),(-a+c,b),(-a,b-c),(-a,-b+c)]
        count=len(pts);start=len(v)
        for d in (lo,hi):
            for u,t in pts:
                # x across a wall, y along stroke, d along the outward normal.
                px,pz=rotate(x+u,d,side)
                v.append((px+.125,-pz-.125,.125+y+t))
        def tri(i,j,k):
            f.append((start+i,start+j,start+k));m.append(material)
        for i in range(1,count-1):
            tri(0,i+1,i);tri(count,count+i,count+i+1)
        for i in range(count):
            if lod==3 and i%2:continue
            if lod==4:continue
            j=(i+1)%count
            tri(i,j,j+count);tri(i,j+count,i+count)
    def terminal(end):
        # Local tangent plane and outward normal for both wall and rim.
        def point(u,t,d):
            if end:
                px,pz=rotate(u,r-.25+(t if length>1 else -t),side)
                y0=-d if length>1 else length+d
            else:
                px,pz=rotate(u,r+d,side)
                y0=y+t
            return (px+.125,-pz-.125,.125+y0)
        def shape(material,u,t,sections,ring=False):
            start=len(v)
            for d,w,h,c in sections:
                a=w/2;b=h/2
                for x0,y0 in [(-a+c,-b),(a-c,-b),(a,-b+c),(a,b-c),(a-c,b),(-a+c,b),(-a,b-c),(-a,-b+c)]:
                    v.append(point(u+x0,t+y0,d))
            def tri(i,j,k):
                f.append((start+i,start+j,start+k));m.append(material)
            for layer in range(len(sections) if ring else len(sections)-1):
                a=8*layer;b=(a+8)%(8*len(sections))
                for i in range(8):
                    j=(i+1)%8
                    tri(a+i,a+j,b+j);tri(a+i,b+j,b+i)
            if not ring:
                b=(len(sections)-1)*8
                for j in range(1,7):
                    tri(0,j+1,j);tri(b,b+j,b+j+1)
        def pad(c,u,t,w,h,cut,d0,d1):
            shape(c,u,t,[(d0,w,h,cut),(d1,w,h,cut)])
        pad(dark,0,0,.487,.487,.066,-.028,-.013)
        shape(white,0,0,[(-.018,.483,.483,.062),(-.009,.483,.483,.062),(-.004,.466,.466,.056),(-.004,.429,.429,.05),(-.017,.429,.429,.05)],True)
        shape(yellow,0,0,[(-.016,.412,.412,.046),(-.005,.412,.412,.046),(-.0005,.404,.404,.043),(-.0005,.369,.369,.037),(-.006,.358,.358,.036),(-.015,.358,.358,.036)],True)
        for j in (-1,1):
            pad(grey,0,.087*j,.346,.167,.024,-.015,-.009)
            pad(dark,0,.114*j,.192,.051,.014,-.011,-.007)
            pad(white,0,.114*j,.168,.026,.007,-.008,-.005)
            pad(yellow,0,.031*j,.263,.042,.012,-.011,-.002)
            for k in (-1,1):pad(dark,.135*k,.104*j,.023,.023,.007,-.011,-.006)
    def panel(y,d):
        box(dark,0,y,.194,.404,d-.018,d+.004,.018)
        for sign in (-1,1):
            t=y+sign*.104
            box(yellow if sign>0 else grey,0,t,.166,.166,d-.024,d-.016,.014)
            box(dark,0,t,.142,.142,d-.028,d-.022,.012)
            for j in range(-4,5):
                box(light,j*.013,t+sign*(.034-abs(j)*.014),.012,.029,d-.031,d-.027)
    if controls:
        # Local +X here maps to -Z in game. The out arrow follows the stroke.
        side=3
        y=d=-.125
        box(white,0,y,.558,.194,d-.018,d+.004,.016)
        for sign in (-1,0,1):
            x=.18*sign
            box(yellow if sign==1 else grey,x,y,.162,.166,d-.024,d-.016,.014)
            box(dark,x,y,.142,.142,d-.028,d-.022,.012)
            if sign:
                for j in range(-4,5):
                    box(light,x+sign*(.034-abs(j)*.014),y+j*.013,.029,.012,d-.031,d-.027)
            else:
                # Two leaves separated by the centre seam.
                for k in (-1,1):
                    box(light,k*.025,y,.036,.094,d-.031,d-.027,.006)
        return v,f,m
    for side in range(4):
        r=outer[side%2]; inside=inner[side%2]
        w=2*(outer[0] if side%2 else inner[1])
        y=length/2
        # Closed solids with separated surface layers, including inward-facing walls.
        box(grey if sleeve else dark,0,y,w,length if sleeve or lod>=2 else length-.04,inside,r-.004 if sleeve else r-.014)
        if not sleeve and lod<2:
            # Continue each wall to both exact end planes. The service end
            # uses a recessed backing under the terminals on the two stiles.
            for sign in (-1,1):
                service=(length<1)==(sign>0) and not lod
                thick=.003 if service else .021
                box(dark,0,y+sign*(y-.021+thick/2),w,thick,inside,r)
        if lod>=2:continue
        if sleeve:
            box(white,0,y,w-.048,length-.078,r-.005,r-.002,.012)
            for s in [-1,1]:
                if not lod:box(dark,s*(w/2-.046),y,.046,length-.02,r-.004,r)
                box(yellow,0,y+s*(y-.016),w-.12,.022,r-.005,r)
                if lod==0:
                    box(light,s*(w/2-.102),y,.021,length-.19,inside-.001,inside+.001)
                    for j in range(5):
                        box(grey,s*(w/2-.159),.19+j*.25,.055,.04,r-.003,r,.007)
            continue
        for s in (-1,1):
            span=w/2-.30
            if span<.02:continue
            box(white,s*(.27+span/2),y,span,length-.045,r-.015,r-.003,.034)
            box(grey,s*(w/2-.05),y,.071,length-.01,r-.018,r,.010)
            if lod==0:
                box(dark,s*(.27+span/2),y,span*.68,.21,r-.004,r-.002,.024)
                for i in range(5):box(grey,s*(.27+span/2),y+(i-2)*.033,span*.51,.014,r-.0025,r-.001)
                box(light,s*(w/2-.12),y,.021,length*.6,inside-.001,inside+.002)
                for t in (-1,1):
                    box(yellow,s*(.27+span/2),y+t*(y-.059),span*.76,.028,r-.004,r-.001,.006)
        if lod==0:
            terminal(False)
            terminal(True)
        else:
            box(grey,0,y,.49,.49,r-.015,r-.009)
            for s in (-1,1):
                box(yellow,s*.195,y,.022,.41,r-.010,r-.0005)
                box(yellow,0,y+s*.195,.365,.022,r-.010,r-.0005)
                box(grey,0,y+s*.09,.344,.163,r-.009,r-.005)
        for s in (-1,1):
            if length>1:
                box(white,0,y+s*.492,.51,.452,r-.015,r-.002,.033)
                if lod==0:
                    for j in range(6):box(dark,(j-2.5)*.06,y+s*.49,.028,.31,r-.003,r-.001,.005)
        if side%2 and not lod:panel(y,inside)
    return v,f,m
def hulls(outer,inner,length):
    shapes=[]
    for n in range(4):
        a=outer[0] if n%2 else inner[1]
        lo=inner[n%2];hi=outer[n%2]
        pts=[rotate(x,z,n) for x,z in [(-a,lo),(a,lo),(a,hi),(-a,hi)]]
        shapes.append(([.125,.125,.125],[(-x,y,z) for y in (0,length) for x,z in pts]))
    return shapes
def icon(key,geom,width):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene=bpy.context.scene
    v,f,m=geom
    mesh=bpy.data.meshes.new('Passage');mesh.from_pydata(v,[],f);mesh.update()
    obj=bpy.data.objects.new('Passage',mesh);scene.collection.objects.link(obj)
    names=[dark,grey,white,light,yellow]
    for name,color in zip(names,[(.055,.08,.105),(.23,.28,.34),(.75,.8,.85),(.65,.95,1),(1,.55,.01)]):
        mat=bpy.data.materials.new(name);mat.diffuse_color=(*color,1);mat.use_nodes=True
        shader=mat.node_tree.nodes.get('Principled BSDF')
        shader.inputs['Base Color'].default_value=(*color,1)
        shader.inputs['Roughness'].default_value=.35
        shader.inputs['Metallic'].default_value=.32
        mesh.materials.append(mat)
    for p,mat in zip(mesh.polygons,m):p.material_index=names.index(mat)
    scene.render.engine='CYCLES';scene.cycles.samples=5
    scene.render.resolution_percentage=100
    scene.render.film_transparent=True;scene.render.image_settings.color_mode='RGBA'
    scene.world=bpy.data.worlds.new('Studio');scene.world.color=(.55,.59,.64)
    for loc,power in [((2,-4,5),3),((-2,1,3),1.8)]:
        bpy.ops.object.light_add(type='SUN');lamp=bpy.context.object
        lamp.rotation_euler=(-Vector(loc)).to_track_quat('-Z','Y').to_euler();lamp.data.energy=power
    bpy.ops.object.camera_add();cam=bpy.context.object;scene.camera=cam
    center=Vector((.125,-.125,(max(p[2] for p in v)+.125)/2))
    cam.location=center+Vector((2,-3,6))
    cam.rotation_euler=(center-cam.location).to_track_quat('-Z','Y').to_euler()
    cam.data.type='ORTHO';cam.data.ortho_scale=width*1.64+(.32 if width<2 else 0)
    path=assets/key/(key+'_Icon.png')
    scene.render.resolution_x=scene.render.resolution_y=200;scene.render.filepath=str(path)
    bpy.ops.render.render(write_still=True);sdk.metadata(path)
# A single interior panel on the starboard wall.
points=[(x,y,z) for y in (-.097,.097) for x,z in [(-.031,.154),(.004,.154),(.004,-.404),(-.031,-.404)]]
sdk.build(assets/'CompactArm/Geometry','TravelButtons',[shell(None,None,0,False,i,True) for i in (0,1)],[([0,0,0],points)])
if "--panel" in sys.argv:sys.exit(0)
for base,outer in [('CompactArm',1.),('WalkthroughArm',1.75)]:
    if '--walk-only' in sys.argv and outer==1:continue
    for i in range(6):
        sleeve=0<i<5
        key=base+'Head' if i==5 else base
        name=key+('S'+str(i) if sleeve else '')
        folder=assets/key/'Geometry';folder.mkdir(exist_ok=True);sdk.metadata(folder)
        length=1.42 if sleeve else .5 if i==5 else 1.5
        # Z is crew height. X spans the outlet width across the shaft.
        # Four smaller tubes retract into the fixed frame on the same body.
        inset=.1*i+.002 if sleeve else 0
        thickness=.090 if i==4 else .098 if sleeve else .5
        r=(outer-inset,(1 if outer==1 else 1.25)-inset)
        inner=tuple(v-thickness for v in r)
        levels=[0,1,2,3]
        if (outer==1 and 3<=i<5) or (sleeve and outer>1 and i<=2):levels=[0,1,3]
        if i==0 or (i==5 and outer>1):levels.append(4)
        geo=[shell(r,inner,length,sleeve,lod) for lod in levels]
        boxes=hulls(r,inner,length)
        if '--icons' in sys.argv:
            if not sleeve:icon(key,geo[0],outer*2)
            continue
        sdk.build(folder,name,geo,boxes)
        if not sleeve:
            sdk.build(folder,name+'Fractured',[geo[levels.index(3)]],boxes)
            icon(key,geo[0],outer*2)
