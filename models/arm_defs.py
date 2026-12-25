"""Create two hollow piston pairs from installed native component schemas."""
from pathlib import Path
import json,sys,uuid,copy

root=Path(__file__).resolve().parents[1]
assets=root/'Mod/HaxMechanical/Assets'
namespace=uuid.UUID(json.loads((assets.parent/'HaxMechanical.vrgproj').read_text())['$Value']['ProjectID']['Guid'])
def uid(path):return str(uuid.uuid5(namespace,str(path)))
def read(path):return json.loads(path.read_text(encoding='utf-8-sig'))
def write(path,data):path.write_text(json.dumps(data,indent=2,ensure_ascii=False)+'\n',encoding='utf8')
def doc(t,v):return {'$Bundles':{'System.Runtime':'1.0.0.0','VRage':'4.1.1.97','Game2':'4.1.1.97'},'$Type':t,'$Value':v}
def asset(path,data=None):
    p=assets/path
    if data is None:p.mkdir(exist_ok=True,parents=True)
    else:write(p,data)
    write(Path(str(p)+'.meta'),doc('VRage:Keen.VRage.ContentPipeline.Metafiles.MetaData',{'AssetID':uid(path),'InternalItems':[]}))
    return uid(path)
def geom(key,name):return '{G}'+uid(f'{key}/Geometry/{name}.model')
def xyz(x,y,z):return dict(X=x,Y=y,Z=z)
def buttons(radius,y,z):
    for side in (-1,1):
        for direction in (-1,1):
            name=('HaxExtend' if direction>0 else 'HaxRetract')+('Left' if side<0 else 'Right')
            yield dict(Name=name,Type='b15d441f-88d0-4722-a377-7adfd75579e7',SupportingFracture=None,
                Transform=dict(Transform=dict(Position=xyz(.125+side*(radius-.025),y+direction*.104,z),
                    Orientation=dict(xyz(0,side*.70710678,0),W=.70710678)),EulerHint=xyz(0,side*90,0)),
                Scale=xyz(.174,.178,.096))
def dummies(key,r,head,original):
    pivot=copy.deepcopy(original['Changed'][0]['Value'])
    assert pivot['Name']=='Pivot' and pivot['Transform']['EulerHint']['X']==-90
    pivot['Transform']['Transform']['Position']=xyz(.125,.125 if head else 1.625,.125)
    items=[pivot]
    w=1 if r==1 else 1.25
    y=.375 if head else .875
    for name,x,z,angle in [('Left',-w,0,90),('Right',w,0,-90),('Front',0,-r,0),('Back',0,r,180)]:
        q={90:.70710678,-90:-.70710678,0:0,180:1}[angle]
        items.append({'Name':'Conveyor'+name,'Transform':{'Transform':{'Position':xyz(.125+x,y,.125+z),
            'Orientation':dict(xyz(0,q,0),W=0 if angle==180 else 1 if not angle else .70710678)},
            'EulerHint':xyz(0,angle,0)},'Scale':xyz(.5,.5,.05),'SupportingFracture':None,
            'Type':'29d45e5b-2ddf-4ba5-9031-885260550947'})
    for i,(x,z) in enumerate([(.25-w,0),(w-.25,0),(0,.25-r),(0,r-.25)]):
        items.append(dict(Name='ConveyorEnd'+str(i),Type='29d45e5b-2ddf-4ba5-9031-885260550947',SupportingFracture=None,
            Transform=dict(Transform=dict(Position=xyz(.125+x,.625 if head else .125,.125+z),
                Orientation=dict(xyz(.70710678 if head else -.70710678,0,0),W=.70710678)),
                EulerHint=xyz(90 if head else -90,0,0)),Scale=xyz(.5,.5,.05)))
    items.extend(buttons(w-.5,y,.125))
    if head:
        # Two slim rim targets stay reachable with the centre fully open.
        for side,name in [(-1,'HaxHatchBack'),(1,'HaxHatchFront')]:
            items.append(dict(Name=name,Type='b15d441f-88d0-4722-a377-7adfd75579e7',SupportingFracture=None,
                Transform=dict(Transform=dict(Position=xyz(.125+w-.452,.375+side*.238,.125+.31),
                    Orientation=dict(xyz(side*.70710678,0,0),W=.70710678)),EulerHint=xyz(side*90,0,0)),
                Scale=xyz(.143,.215,.066)))
    return {'$DeltaEncoded':True,'Keys':[uid(key+'/'+i['Name']) for i in items],
        'Changed':[dict(Kind='Insert',Index=i,Value=d) for i,d in enumerate(items)],'Removed':[]}
def generate(game):
    for key,radius in [('CompactTelescoping',.48),('WalkthroughTelescoping',1.154)]:
        path=assets/key/(key+'_Model.partialdef')
        docdata=read(path)
        changes=docdata['$Value']['Manipulator']['Dummies']
        # Replace only our trailing travel dummies. Preserve every stock entry.
        old=[e for e in changes['Changed'] if e['Value'].get('Name','').startswith(('HaxExtend','HaxRetract','HaxIrisToggle'))]
        for e in sorted(old,key=lambda e:-e['Index']):
            assert e['Index']==len(changes['Keys'])-1
            changes['Keys'].pop()
            changes['Changed'].remove(e)
        for direction,name in [(-1,'HaxRetractRight'),(0,'HaxIrisToggle'),(1,'HaxExtendRight')]:
            button=dict(Name=name,Type='b15d441f-88d0-4722-a377-7adfd75579e7',SupportingFracture=None,
                Transform=dict(Transform=dict(Position=xyz(.125+radius-.025,.125,.125-direction*.18),
                    Orientation=dict(xyz(0,.70710678,0),W=.70710678)),EulerHint=xyz(0,90,0)),
                Scale=xyz(.164,.17,.096))
            id=uid(key+'/'+button['Name'])
            if id not in changes['Keys']:changes['Keys'].append(id)
            i=changes['Keys'].index(id)
            changes['Changed']=[e for e in changes['Changed'] if e['Index']!=i]
            changes['Changed'].append(dict(Kind='Insert',Index=i,Value=button))
        write(path,docdata)
    vanilla=game/'Vanilla/Assets'
    sdk=vanilla/'Blocks/Pistons/150'
    texts=read(assets/'HaxDocking.loc-texts')
    texts['HaxDocking_Arms']='HaxMechanical · Telescoping Passages'
    group='CompactArm/CompactArm_Group.def'
    for base,r,title in [('CompactArm',1,'Fly-through Telescoping Passage'),('WalkthroughArm',1.75,'Walk-through Telescoping Passage')]:
        remap={}
        docs={}
        for head in [False,True]:
            key=base+('Head' if head else '')
            asset(key)
            prefix='PistonHead150' if head else 'Piston150'
            names=dict(Binding='',Model='_BlockModelDefinition',Block='_PistonHeadFunctionalBlockDefinition' if head else '_PistonsPowerableBlockDefinition',
                       Client='_Client',Server='_Server',ClientComposition='_ClientComposition',ServerComposition='_ServerComposition',Breakable='_BreakableBlockDefinition')
            if not head:names.update(Piston='_PistonDefinition',Collider='_PistonBlockColliderDefinition')
            for part,suffix in names.items():
                path=f'{key}/{key}_{part}.partialdef'
                v=read(sdk/(prefix+suffix+'.partialdef'))
                remap[v['$Value']['Manipulator']['Guid']]=uid(path)
                docs[key,part]=path,v
            name='HaxDocking_'+key
            texts[name+'Name']=title+(' Head' if head else '')
            texts[name+'Description']=('Paint the head to match the hull. Press F at the rim or on the iris to open or close it.' if head else
                'Telescoping passage with a buildable head and 5 m of travel. Its end hatch operates independently of the paired collar doors.')
            kind=f'{key}/{key}_Kind.def'
            asset(kind,doc('Game2:Keen.Game2.Simulation.StreamedUI.Categories.BlockKindDefinitionObjectBuilder',
                dict(Guid=uid(kind),Name=name+'Name',Description=name+'Description',OrderingPriority=(1 if r==1 else 2)+2*int(head),
                    BlockGroups=[dict(Key=uid(key+'/group'),Value=uid(group))])))
        for i in range(1,5):
            stem=base+'S'+str(i)
            for part,path in [('Visual',f'Piston150_S{i}_BlockModelComponentDefinition.def'),
                              ('Collision',f'Piston150S{i}_ModelComponentDefinition.def'),('Part',f'Piston150_S{i}.def')]:
                source=sdk/path
                if not source.exists():source=sdk/path.replace('150S','150s')
                v=read(source);m=v['$Value']
                dest=f'{base}/{stem}_{part}.def'
                remap[m['Guid']]=uid(dest)
                if part!='Part':
                    v['$Value']=dict(Guid=m['Guid'],Model=geom(base,stem),Dummies=[])
                    if part=='Visual':
                        v['$Value'].update(SubpartColliderOffset=xyz(0,0,0),BuildProgressModels=[dict(Key=uid(stem+'stage'),
                            Value=dict(BuildRatioLowerBound=0,Model=geom(base,stem),PartChanges={'_data':[]}))])
                docs[stem,part]=dest,v
        for (key,part),(path,v) in docs.items():
            head=key.endswith('Head')
            m=v['$Value'].get('Manipulator')
            if part=='Model':
                model=geom(key,key)
                # Four named convex wall fractures preserve the native piston
                # collider provider without filling in the passage.
                v['$Value']['Manipulator']=dict(Guid=m['Guid'],Model=model,DamagedModel=model,FractureModel=geom(key,key+'Fractured'),
                    Dummies=dummies(key,r,head,m['Dummies']),BuildProgressModels=[dict(Key=uid(key+'stage'),
                    Value=dict(BuildRatioLowerBound=0,Model=model,PartChanges={'_data':[]}))])
            elif part=='Block':
                m['MountPointGeneratorSettings']={'Directions':'Forward, Backward, Left, Right, '+('Up' if head else 'Down')}
                m['UIData']=dict(Name='HaxDocking_'+key+'Name',Icon='{G}'+uid(f'{key}/{key}_Icon.png'))
                m['BlockKind']=uid(f'{key}/{key}_Kind.def')
            elif part=='Piston':m.update(DistanceMax=5,AttachQuerySize=1.5,VelocityMin=-2,VelocityMax=2)
            elif part=='Collider':
                for i,s in enumerate(m['SubParts']['Changed']):
                    s['Value']['BaseTransform']['Transform']['Position']=xyz(0,.04+.012*i,0)
            elif part=='Client' and not head:
                children=m['_entity']['ObjectBuilders']['Changed'][0]['Value']['Children']['Changed']
                for i,child in enumerate(children):
                    child['Value']['ObjectBuilders'][1]['Value']['TransformWithEulerHint']['Transform']['Position']=xyz(0,.04+.012*i,0)
            v['$Bundles']=doc('',{})['$Bundles']
            raw=json.dumps(v)
            for orig,new in remap.items():raw=raw.replace(orig,new)
            asset(path,json.loads(raw))
    asset(group,doc('Game2:Keen.Game2.Simulation.StreamedUI.Categories.BlockGroupDefinitionObjectBuilder',
        dict(Guid=uid(group),Name='HaxDocking_Arms',Order=113,Subcategories=[dict(Key=uid('PistonArms'),Value='371a3ac1-2e00-4ee1-a9cf-7277ff97a603')],BlockKinds=[])))
    write(assets/'HaxDocking.loc-texts',texts)
    # Include native template dependencies in the trimmed offline build.
    manifest=root/'tools/sdk-inputs.txt'
    files=set(manifest.read_text().splitlines())
    for p in (vanilla/'Templates').rglob('*'):
        if p.suffix in ('.partialdef','.def') and any(k in p.name for k in ['Piston','BaseFunctionalBlockBreakable','FunctionalBlockDefinition','MechanicalBlockAudio']):
            files.add(p.relative_to(game).as_posix())
    for name in ('Piston150_Client_PistonDecalReceiverComponentDefinition.def','Piston150_MechanicalBlockAudioDefinition.partialdef','Piston150_BlockEffectsComponentDefinition.partialdef','PistonHead150t_PistonHead_BlockEffectsComponentDefinition.partialdef'):
        files.add((sdk/name).relative_to(game).as_posix())
    # References to vanilla effects on compositions resolve in the game.
    # No custom partial definition derives from an effect.
    files={f for f in files if '/BlockEffects/' not in f and '/Blocks/Pistons/150/' not in f}
    files.add('Vanilla/Assets/Templates/Blocks/BaseDefinitions/BreakableBlockDefinition.def')
    write_text='\n'.join(sorted(files))+'\n'
    manifest.write_text(write_text,encoding='utf8')

if __name__=='__main__':generate(Path(sys.argv[1]))
