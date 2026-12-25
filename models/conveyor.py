"""Generate the five-port housing, nested sleeves and small connector flange in Blender."""
import bpy, sys
from pathlib import Path
from mathutils import Vector
sys.path.insert(0,str(Path(__file__).resolve().parent))
import arm_sdk as sdk
from small_dock import BASE,generate,assets
COUNT=9
def offset(i):return .040+.001875*(i-1)
def width(i):return .438-.036*min(2,i-1)-.028*max(0,i-3)
P,G,D,Y='PaintedMetalColorable','PaintedMetalGrey','PaintedMetalDarker','PaintedMetalYellow'

# A face frame maps horizontal, vertical, depth to game XYZ. Blender uses Z up.
def frame(s,u,v,d):
    return [(u,v,d),(-d,v,u),(-u,v,-d),(d,v,-u),(u,d,-v),(u,-d,v)][s]
def point(x,y,z):return x+.125,-z-.125,y+.125
def bevel(a,b,c):
    if c==0:return [(-a,-b),(a,-b),(a,b),(-a,b)]
    assert 0<c<min(a,b)
    return [(-a+c,-b),(a-c,-b),(a,-b+c),(a,b-c),(a-c,b),(-a+c,b),(-a,b-c),(-a,-b+c)]

class Section(str):
    def __new__(cls,material,name):
        tag=super().__new__(cls,material)
        tag.section='SmallConveyor_'+name+'_01'
        return tag

class Mesh:
    def mark(self,start,name):
        self.m[start:]=[Section(mat,name) for mat in self.m[start:]]
    def __init__(self):
        self.v,self.f,self.m=[],[],[]
    def data(self):return self.v,self.f,self.m
    def layer(self,side,mat,x,y,profiles,ring=False):
        first=len(self.v)
        for d,w,h,c in profiles:
            pts=bevel(w*.5,h*.5,c)
            for u,v in pts:self.v.append(point(*frame(side,x+u,y+v,d)))
        n=len(pts)
        def tri(i,j,k):
            self.f.append((first+i,first+j,first+k))
            self.m.append(mat)
        for k in range(len(profiles)-1+int(ring)):
            a=k*n;b=(a+n)%(len(profiles)*n)
            for i in range(n):
                j=(i+1)%n
                tri(a+i,a+j,b+j);tri(a+i,b+j,b+i)
        if not ring:
            b=(len(profiles)-1)*n
            for i in range(1,n-1):
                tri(0,i+1,i);tri(b,b+i,b+i+1)
    def plate(self,side,mat,x,y,w,h,c,d0,d1):
        self.layer(side,mat,x,y,[(d0,w,h,c),(d1,w,h,c)])
    def ring(self,side,mat,y,levels):
        self.layer(side,mat,0,y,[(d,w,w,c) for d,w,c in levels],True)
    def add(self,data,z):
        v,f,m=data
        start=len(self.v)
        self.v.extend((x,y,h+z) for x,y,h in v)
        self.f.extend(tuple(start+i for i in tri) for tri in f)
        self.m.extend(m)

def port(mesh,side,y,face,lod,scale=1):
    # Recess the shutters and raised lock bars behind the contact plane.
    def pad(mat,x,t,w,h,c,a,b):
        mesh.plate(side,D if lod and mat==G else mat,x*scale,y+t*scale,w*scale,h*scale,c*scale,face+a,face+b)
    def ring(mat,levels):
        mesh.ring(side,mat,y,[(face+d,w*scale,c*scale) for d,w,c in levels])
    if lod:
        pad(D,0,0,.488,.488,.065,-.014,-.0108)
        ring(Y,[(-.011,.42,.05),(-.001,.42,.05),(-.001,.37,.04),(-.011,.37,.04)])
        for sign in (-1,1):
            pad(P,0,.09*sign,.352,.17,.024,-.011,-.007)
            pad(Y,0,.036*sign,.266,.042,.01,-.008,-.002)
        return
    pad(D,0,0,.488,.488,.067,-.014,-.0108)
    ring(P,[(-.011,.49,.069),(-.006,.49,.069),(-.002,.478,.064),
            (-.002,.444,.054),(-.005,.43,.05),(-.011,.43,.05)])
    ring(Y,[(-.011,.424,.05),(-.004,.424,.05),(-.0006,.414,.046),
            (-.0006,.377,.041),(-.004,.368,.039),(-.011,.365,.037)])
    for j in (-1,1):
        pad(G,0,.091*j,.354,.175,.028,-.011,-.0078)
        pad(D,0,.036*j,.301,.062,.015,-.008,-.0059)
        pad(Y,0,.033*j,.27,.044,.012,-.006,-.0014)
        pad(D,0,.119*j,.202,.05,.012,-.008,-.0062)
        pad(P,0,.119*j,.178,.027,.006,-.0064,-.004)
        for k in (-1,1):
            pad(D,k*.14,.109*j,.027,.027,.007,-.008,-.005)
            pad(P,k*.14,.109*j,.014,.014,.004,-.0055,-.0038)
            pad(D,k*.143,.070*j,.032,.007,.002,-.008,-.0052)
            pad(D,k*.201,.204*j,.016,.016,.005,-.003,-.001)

def receiver(lod):
    m=Mesh()
    if lod>=2:
        m.plate(4,P,0,0,.494,.494,0,.003,.472)
        if lod==2:
            m.ring(4,P,0,[(.464,.5,0),(.5,.5,0),(.5,.462,0),(.464,.462,0)])
            for side in [0,1,2,3,5]:
                t,d=(.25,.247) if side!=5 else (0,-.003)
                m.ring(side,Y,t,[(d-.002,.422,0),(d+.001,.422,0),(d+.001,.37,0),(d-.002,.37,0)])
                for s in (-1,1):m.plate(side,Y,0,t+.036*s,.27,.04,0,d-.001,d+.002)
        return m.data()
    # A continuous fixed bulkhead behind the retracted shaft.
    m.plate(4,D,0,0,.472,.472,0,.012,.032)
    start=len(m.f)
    port(m,5,0,0,lod)
    m.mark(start,'Back')
    for s in range(4):
        w=.462 if s%2==0 else .476
        m.plate(s,D,0,.25,w,.5,0,.231,.238)
        start=len(m.f)
        port(m,s,.25,.25,lod)
        m.mark(start,('Top','Left','Bottom','Right')[s])
        for sign in [-1,1]:
            m.plate(s,P,sign*.226,.25,.020,.356,.006,.2385,.249)
            if lod==0:
                for k in range(3):
                    m.plate(s,D,sign*.226,.361+.018*k,.016,.008,.002,.248,.2495)
        # Short yellow index marks identify the moving face.
        m.plate(s,Y,0,.494,.114,.009,.002,.236,.249)
    for a in (-1,1):
        for b in (-1,1):
            m.plate(4,P,a*.233,b*.233,.034,.034,.006,0,.496)
    m.ring(4,P,0,[(.477,.498,.014),(.498,.498,.014),(.5,.494,.012),
        (.5,.467,.012),(.495,.462,.011),(.477,.462,.011)])
    return m.data()

def nose(lod):
    m=Mesh()
    m.plate(4,D,0,0,.158,.158,.024,0,.18)
    m.layer(4,P,0,0,[(.166,.322,.322,.042),(.184,.434,.434,.059),
                     (.225,.434,.434,.059),(.232,.415,.415,.057)])
    # Yellow capture flange with grooved gasket, inner throat and four jaw pads.
    m.ring(4,Y,0,[(.229,.41,.055),(.245,.41,.055),(.25,.398,.053),
                  (.25,.342,.072),(.246,.33,.07),(.229,.33,.07)])
    m.plate(4,D,0,0,.334,.334,.071,.231,.234)
    if lod<2:
        m.ring(4,G,0,[(.233,.318,.069),(.244,.318,.069),(.244,.257,.066),(.233,.257,.066)])
        m.ring(4,P,0,[(.233,.249,.073),(.239,.249,.073),(.239,.218,.068),(.233,.218,.068)])
        for i in (-1,1):
            for x,y in [(i*.146,0),(0,i*.146)]:
                m.plate(4,Y,x,y,.03 if x else .084,.084 if x else .03,.005,.241,.248)
            m.plate(4,G,0,i*.046,.141,.084,.013,.233,.236)
            if not lod:
                for j in (-1,1):
                    m.plate(4,D,i*.145,j*.145,.021,.021,.005,.241,.249)
                    m.plate(4,P,i*.145,j*.145,.012,.012,.003,.248,.2495)
        for side in range(4):
            m.plate(side,D,0,.205,.266,.032,.008,.216,.218)
            m.plate(side,Y,0,.205,.116,.011,.003,.217,.219)
    m.mark(0,'Front')
    return m.data()

def sleeve(i,lod):
    m=Mesh()
    w=width(i)
    r=w/2
    if lod:
        m.plate(4,P,0,0,w-.006,w-.006,.034 if lod==1 else 0,0,.359)
        if lod==1:
            m.ring(4,D,0,[(.307,w-.007,.033),(.311,w+.002,.036),(.337,w+.002,.036),(.337,w-.007,.033)])
            m.ring(4,Y,0,[(.321,w+.001,.036),(.321,w+.004,.037),(.328,w+.004,.037),(.328,w+.001,.036)])
        elif lod==2 and i==3:
            m.plate(4,P,0,0,w,w,0,.30,.323)
        return m.data()
    m.ring(4,G,0,[(0,w-.006,.033),(.34,w-.006,.033),(.356,w,.034),
                   (.359,w-.006,.033),(.359,w-.020,.030),(0,w-.020,.030)])
    if lod<2:
        m.ring(4,D,0,[(.307,w-.007,.033),(.311,w+.002,.036),(.337,w+.002,.036),(.337,w-.007,.033)])
        m.ring(4,Y,0,[(.321,w+.001,.036),(.321,w+.004,.037),(.328,w+.004,.037),(.328,w+.001,.036)])
        for side in range(4):
            m.plate(side,P,0,.156,w-.094,.282,.013,r-.004,r-.001)
            for sign in (-1,1):
                m.plate(side,D,sign*(r-.057),.155,.012,.27,.005,r-.002,r+.001)
            if lod==0:
                for j in range(6):
                    m.plate(side,G,0,.256-j*.022,.035 if j%3 else .059,.005,.001,r-.002,r+.0004)
    return m.data()

def hulls(boxes):
    return [([.125,.125,.125],[(x-u,y,z+v) for y in (lo,hi) for u,v in bevel(w/2,h/2,0)]) for x,z,w,h,lo,hi in boxes]
def fractured(boxes,far):
    m=Mesh()
    for x,z,w,h,lo,hi in boxes:
        start=len(m.f)
        m.plate(4,P,x,-z,w,h,0,lo,hi)
        if far and lo>0:
            # Skip only the two wall triangles facing into the backplate.
            for j in (start+10,start+8):
                del m.f[j],m.m[j]
    return m.data()
def render(data,path,res,view=(3,-4,2.7)):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene=bpy.context.scene
    v,f,m=data
    mesh=bpy.data.meshes.new('Conveyor');mesh.from_pydata(v,[],f);mesh.update()
    obj=bpy.data.objects.new('Conveyor',mesh);scene.collection.objects.link(obj)
    names=[D,G,P,Y]
    for name,color in zip(names,[(.037,.052,.074),(.25,.30,.34),(.74,.79,.85),(1,.53,.018)]):
        mat=bpy.data.materials.new(name)
        mat.use_nodes=True
        shader=mat.node_tree.nodes.get('Principled BSDF')
        shader.inputs['Base Color'].default_value=(*color,1)
        shader.inputs['Roughness'].default_value=.36
        shader.inputs['Metallic'].default_value=.38
        mesh.materials.append(mat)
    for p,mat in zip(mesh.polygons,m):p.material_index=names.index(mat)
    scene.render.engine='CYCLES'
    scene.cycles.samples=12
    scene.render.resolution_percentage=100
    scene.render.film_transparent=True
    scene.render.image_settings.color_mode='RGBA'
    scene.world=bpy.data.worlds.new('Studio');scene.world.color=(.57,.63,.7)
    for loc,power in [((2,-4,5),3),((-2,1,3),1.8),((3,4,-2),1.4)]:
        bpy.ops.object.light_add(type='SUN')
        lamp=bpy.context.object
        lamp.rotation_euler=(-Vector(loc)).to_track_quat('-Z','Y').to_euler()
        lamp.data.energy=power
    bpy.ops.object.camera_add()
    cam=bpy.context.object;scene.camera=cam
    cam.rotation_euler=(-Vector(view)).to_track_quat('-Z','Y').to_euler()
    q=cam.rotation_euler.to_quaternion()
    pts=[q.inverted()@Vector(p) for p in v]
    lo,hi=(Vector([fun(p[i] for p in pts) for i in range(3)]) for fun in (min,max))
    cam.location=q@((lo+hi)*.5)+Vector(view)
    cam.data.type='ORTHO';cam.data.ortho_scale=max((hi-lo)[:2])*1.08
    scene.render.resolution_x=scene.render.resolution_y=res
    scene.render.filepath=str(path)
    bpy.ops.render.render(write_still=True)

def stage(i,lod):
    m=Mesh()
    m.add(sleeve(i,lod),offset(i))
    if i==COUNT:m.add(nose(lod),.25)
    if lod==1:m.m=[D if mat==G else mat for mat in m.m]
    if lod>=2:m.m=[P]*len(m.m)
    return m.data()

def assembly(travel,lod=0):
    m=Mesh()
    m.add(receiver(lod),0)
    if travel:
        for i in range(1,COUNT+1):m.add(stage(i,lod),travel*i/COUNT)
    elif lod<2:
        # The retracted flange hides the nested stages in the placement mesh.
        m.plate(4,D,0,0,.464,.464,.018,.392,.402)
        m.add(nose(2 if lod else 0),.25)
    return m.data()

def forward(data,moving=False):
    # Rotate the receiver from the piston +Y axis to the connector -Z axis.
    # Runtime stages are relative to the centre of the mating face.
    v,f,m=data
    return ([(x-.125,y-.625,-z-.125) if moving else (x,y-.5,-z) for x,z,y in v],f,m)

def build_lights(folder):
    # A separate emissive lens layer follows the connector lip independently of paint.
    # Four radial lights remain visible from the side even with the face covered.
    for key,radius,length,depth,base in [('SmallLamp',.218,.108,.045,.25),('CompactLamp',.646,.232,.034,.75),('WalkLamp',1.184,.32,.032,1.25)]:
        # Separate housing lights remain visible when the faces are mated.
        for fixed in (False,True):
            levels=[]
            flatOnly=fixed and key=='WalkLamp'
            for lod in range(1 if flatOnly else 2):
                m=Mesh()
                def window(side,x,y,w,h,d0,d1):
                    if lod or flatOnly:
                        # Distant lenses only need the outward plane.
                        i=len(m.v)
                        for u,v in [(-1,-1),(1,-1),(1,1),(-1,1)]:
                            m.v.append(point(*frame(side,x+u*w/2,y+v*h/2,d1)))
                        m.f.extend([(i,i+1,i+2),(i,i+2,i+3)])
                        m.m.extend(['EmissiveOff']*2)
                    else:m.plate(side,'EmissiveOff',x,y,w,h,.004,d0,d1)
                for s in range(4):
                    r=base if fixed else radius
                    window(s,0,.5-(.011 if fixed else depth),length,.013,r-.011,r+.003)
                    if not fixed:
                        inset=.033 if key!='WalkLamp' else .018
                        x,y=[(0,r-inset),(r-inset,0),(0,inset-r),(inset-r,0)][s]
                        w,h=(length,.012) if s%2==0 else (.012,length)
                        window(4,x,y,w,h,.488,.501)
                levels.append(forward(m.data(),True))
            sdk.build(folder,key+('Base' if fixed else ''),levels,[],shared_collider=folder/'Stage9_collision.gltf')

if __name__=='__main__':
    generate(sys.argv[sys.argv.index('--')+1])
    folder=assets/BASE/'Geometry'
    folder.mkdir(exist_ok=True)
    sdk.metadata(folder)
    cube=hulls([(0,0,.5,.5,-.25,.25)])
    for key,func in [(BASE,lambda j:assembly(0,j)),('Housing',receiver)]:
        levels=[]
        for lod in range(4):
            v,f,m=forward(func(lod))
            if lod>=2:m=[P]*len(m)
            if lod==1:m=[D if mat==G else mat for mat in m]
            levels.append((v,f,m))
        sdk.build(folder,key,levels,cube)
    halves=[(x,0,.25,.5,0,.5) for x in (-.125,.125)]
    sdk.build(folder,BASE+'Fractured',[forward(fractured(halves,0))],hulls([(x,0,.25,.5,-.25,.25) for x in (-.125,.125)]))
    for i in range(1,COUNT+1):
        w=width(i)
        levels=[forward(stage(i,j),True) for j in range(4 if i in (3,COUNT) else 3)]
        if i==COUNT:
            mesh=Mesh()
            mesh.plate(4,P,0,0,w,w,0,offset(i),.5)
            levels[-1]=forward(mesh.data(),True)
        sdk.build(folder,'Stage'+str(i),levels,
            [([0,0,0],[(x,y,z) for y in (-w/2,w/2) for x,z in [(-w/2,.5-offset(i)),(w/2,.5-offset(i)),(w/2,.141-offset(i)),(-w/2,.141-offset(i))]])])
    build_lights(folder)
    icon=assets/BASE/(BASE+'_Icon.png')
    render(assembly(.71),icon,256)
    sdk.metadata(icon)
    if '--preview' in sys.argv:
        folder=assets.parents[2]/'docs'
        render(assembly(0),folder/'conveyor-closed.png',640)
        render(assembly(3.0),folder/'conveyor-extended.png',800,(3,-4,3.3))
