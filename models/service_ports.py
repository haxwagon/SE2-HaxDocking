"""Rebuild the four side ports with physical depth instead of coplanar decals."""
import bpy, math

def rebuild_ports(scene):
    crew=any(o.name.startswith('Side service port') for o in scene.objects)
    edge=1.25 if crew else .75
    # Both docks end at local Z=.625. A 50 cm port centered at .375
    # occupies exactly the last two 25 cm grid cells.
    center=-1.0 if crew else -.75
    names=('Side service port','Feeder','Gate','Gate mark') if crew else ('Small rear network port','Blue insert','Recess','Catch','Feed','Conveyor link')
    # These older panels have baked vertex offsets and can share the rig origin.
    # Checking their object origins left a second face under each new port.
    for obj in list(scene.objects):
        if obj.name.split('.')[0] in names:
            bpy.data.objects.remove(obj,do_unlink=True)
    colors=[(.042,.055,.075,1),(.95,.54,.07,1),(.29,.34,.41,1),(.6,.68,.74,1)]
    mats=[]
    for i,c in enumerate(colors):
        m=bpy.data.materials.new('Service port '+str(i));m.diffuse_color=c;mats.append(m)
    for i in range(4):
        a=math.pi*i/2
        # Local X is outward. All profiles stay inside the 50 mm use dummy.
        # Wind each contour counterclockwise as seen from outside.
        def profile(y,z,levels,mat,hollow=False):
            vertices=[]
            faces=[]
            for depth,width,height,cut in levels:
                u,v=width/2,height/2
                assert 0<cut<min(u,v) and -.025<=depth<=.025
                vertices.extend((depth,p,q) for p,q in [
                    (-u+cut,-v),(u-cut,-v),(u,-v+cut),(u,v-cut),
                    (u-cut,v),(-u+cut,v),(-u,v-cut),(-u,-v+cut)])
            for n in range(len(levels) if hollow else len(levels)-1):
                b=n*8
                f=(b+8)%len(vertices)
                for j in range(8):
                    k=(j+1)%8
                    faces.append((b+j,b+k,f+k,f+j))
            if not hollow:
                faces.extend((tuple(reversed(range(8))),tuple(range(len(vertices)-8,len(vertices)))))
            mesh=bpy.data.meshes.new('Service panel')
            mesh.from_pydata(vertices,[],faces)
            mesh.materials.append(mats[mat])
            mesh.update()
            ob=bpy.data.objects.new('Service panel',mesh)
            scene.collection.objects.link(ob)
            ob.location=(math.cos(a)*edge-math.sin(a)*y,math.sin(a)*edge+math.cos(a)*y,center+z)
            ob.rotation_euler.z=a
        def plate(y,z,w,h,c,back,front,b,mat):
            profile(y,z,[(back,w,h,c),(front-b,w,h,c),
                          (front,w-2*b,h-2*b,c-.5*b)],mat)
        def rim(levels,mat):
            profile(0,0,[(d,w,w,c) for d,w,c in levels],mat,True)

        # Gasket below a machined surround. The yellow bevel returns down
        # into the socket, leaving a real shadow gap around the sliding doors.
        plate(0,0,.494,.494,.071,-.017,.001,.003,0)
        rim([(-.007,.498,.072),(.008,.498,.072),(.017,.480,.066),
             (.017,.462,.061),(.012,.452,.058),(-.007,.452,.058)],3)
        rim([(.000,.450,.058),(.017,.450,.058),(.022,.440,.055),
             (.022,.400,.044),(.017,.390,.041),(.000,.383,.039)],1)
        for sign in (-1,1):
            # Opposing door leaves with recessed pull slots and yellow jaws.
            plate(0,sign*.094,.372,.181,.035,.000,.007,.003,2)
            plate(0,sign*.126,.202,.052,.016,.006,.009,.001,0)
            plate(0,sign*.126,.186,.036,.011,.008,.011,.002,3)
            plate(0,sign*.034,.295,.064,.021,.006,.012,.003,0)
            plate(0,sign*.031,.269,.043,.014,.011,.020,.004,1)
            for side in (-1,1):
                plate(side*.141,sign*.105,.023,.023,.0067,.006,.011,.002,3)
                plate(side*.141,sign*.105,.012,.012,.0035,.010,.012,.0007,0)
                plate(side*.155,sign*.047,.038,.012,.003,.006,.009,.001,3)
    bpy.context.view_layer.update()
    from solid_walls import solidify_dock
    solidify_dock(scene)
