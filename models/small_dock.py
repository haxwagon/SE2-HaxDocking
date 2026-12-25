"""Build the small size of the telescoping dock from the installed Connector50 templates."""
from pathlib import Path
import copy, json, sys, uuid
sys.path.insert(0,str(Path(__file__).parent))
from arm_defs import assets, asset, geom, read, uid, write, xyz, doc

BASE='SmallDock'
def generate(game):
    sdk=Path(game)/'Vanilla/Assets/Blocks/Connectors/50'
    asset(BASE)
    # Retain stock Connector50, inventory, ejector and lock indicator components.
    # Only the block, model and prefab graph receive new identities.
    sources=dict(Binding='',Model='_BlockModelDefinition',Block='_ConnectorsPowerableBlockDefinition',
        Client='_Client',Server='_Server',ClientComposition='_ClientComposition',
        ServerComposition='_ServerComposition',Breakable='_BreakableBlockDefinition')
    docs={}
    remap={}
    for name,suffix in sources.items():
        v=read(sdk/f'Connector50{suffix}.partialdef')
        path=f'{BASE}/{BASE}_{name}.partialdef'
        m=v['$Value']['Manipulator']
        remap[m['Guid']]=uid(path)
        docs[name]=(path,v)
    def edit(key):return docs[key][1]['$Value']['Manipulator']
    # Stock Connector50 lacks the terrain constraint component. As on the
    # larger docks, both prefabs must append its matching empty builder.
    for side in ('Client','Server'):
        graph=edit(side+'Composition')
        slots=graph['Components']
        n=len(slots['Keys'])
        slots['Keys'].append(str(uuid.uuid5(uuid.UUID(graph['Guid']),'terrain-anchor')))
        slots['Changed'].append(dict(Kind='Insert',Index=n,Value=dict(Definition=None,
            Type='VRage:Keen.VRage.Physics.Components.SharedMotionPhysicsConstraintComponent')))
        edit(side)['_entity']['ObjectBuilders']={'$DeltaEncoded':True,'Keys':slots['Keys'],
            'Changed':[dict(Kind='Insert',Index=n,Value=None)],'Removed':[]}
    placement='SmallDock/SmallDock_Placement.def'
    asset(placement,doc('Game2:Keen.Game2.Simulation.WorldObjects.CubeBlocks.PlacementDefinitionObjectBuilder',
        dict(Guid=uid(placement),BestSnapSize=2,SizeGroup='254cdfd1-5bbb-470c-b240-1810df783408',
             AllowSquareSnapping=True,AlignWithMountPoints=False,MaxInVoxelRatio=.5,SnapAlignment=0)))
    kind=read(assets/'CompactTelescoping/CompactTelescoping_Kind.def')['$Value']['Guid']
    edit('Block').update(UIData=dict(Name='HaxMechanical_SmallDockName',Icon='{G}'+uid('SmallDock/SmallDock_Icon.png')),
        BlockKind=kind,PlacerDefinition=uid(placement),
        MountPointGeneratorSettings=dict(Directions='Up, Down, Left, Right, Backward'))
    edit('Breakable')['CriticalFractures']['Added']=[dict(Id='Fracture_01')]
    model=edit('Model')
    model.update(Model=geom(BASE,BASE),DamagedModel=geom(BASE,BASE),FractureModel=geom(BASE,BASE+'Fractured'),
        BuildProgressModels=[dict(Key=uid(BASE+'/stage'),Value=dict(BuildRatioLowerBound=0,Model=geom(BASE,BASE),PartChanges={'_data':[]}))])
    original={e['Value']['Name']:e['Value'] for e in model['Dummies']['Changed']}
    items=[original[k] for k in ('Pivot','ConnectorVolumeDetector','Particles','ItemEjector')]
    # Keep the detector centred halfway through the three-metre stroke.
    detector=items[1]
    detector['Transform']['Transform']['Position']['Z']-=1.5
    detector['Scale']['Z']+=3
    items.append(copy.deepcopy(original['SmallConveyor_Front_01']))
    for name,x,y,z,rx,ry in [('Back',0,0,1,0,180),('Left',-1,0,0,0,90),('Right',1,0,0,0,-90),
                              ('Top',0,1,0,90,0),('Bottom',0,-1,0,-90,0)]:
        p=copy.deepcopy(original['SmallConveyor_Back_01'])
        p['Name']='SmallConveyor_'+name+'_01'
        p['HighlightSection']=dict(Id=p['Name'])
        q=.70710678
        p['Transform']=dict(Transform=dict(Position=xyz(.125+.25*x,.125+.25*y,.125+.25*z),
            Orientation=dict(xyz(y*q,1 if z else -x*q,0),W=0 if z else q)),EulerHint=xyz(rx,ry,0))
        items.append(p)
    model['Dummies']={'$DeltaEncoded':True,'Keys':[uid(BASE+'/'+i['Name']) for i in items],
        'Changed':[dict(Kind='Insert',Index=i,Value=d) for i,d in enumerate(items)],'Removed':[]}
    for path,v in docs.values():
        v['$Bundles']=doc('',{})['$Bundles']
        raw=json.dumps(v)
        for old,new in remap.items():raw=raw.replace(old,new)
        asset(path,json.loads(raw))
    labels=read(assets/'HaxDocking.loc-texts')
    for k in list(labels):
        if k=='HaxMechanical_Conveyors' or k.startswith('HaxMechanical_SmallConveyor'):del labels[k]
    labels['HaxMechanical_SmallDockName']='Hax Small Connector (Telescoping)'
    labels['HaxDocking_CompactTelescopingDescription']='R switches between the 0.5 m small connector and the 1.5 m compact dock. Match the stock connector size. The small connector extends 3 m and the compact dock extends 2 m. Both support terrain locking. Only the compact dock has a hatch.'
    write(assets/'HaxDocking.loc-texts',labels)

if __name__=='__main__':generate(sys.argv[1])
