"""Emit HaxCollars' native rotor bindings from the local SDK's component schema.
Run with python models/definitions.py "path/to/Mod SDK/GameData".
No geometry, prefabs or shaders are read from the retail game.
"""
import sys,uuid,json
from pathlib import Path

root=Path(__file__).resolve().parent.parent/'Mod/HaxCollars'
assets=root/'Assets'
namespace=uuid.UUID(json.loads((root/'HaxCollars.vrgproj').read_text())['$Value']['ProjectID']['Guid'])
bundles={'System.Runtime':'1.0.0.0','VRage':'4.1.1.97','Game2':'4.1.1.97'}
def uid(s):return str(uuid.uuid5(namespace,s))
def doc(kind,value):return {'$Bundles':bundles,'$Type':kind,'$Value':value}
def write(path,j):path.write_text(json.dumps(j,indent=2,ensure_ascii=False)+'\n',encoding='utf-8')
def asset(rel,data=None,items=None):
    path=assets/rel
    if data is not None:write(path,data)
    else:path.mkdir(exist_ok=True,parents=True)
    write(Path(str(path)+'.meta'),doc('VRage:Keen.VRage.ContentPipeline.Metafiles.MetaData',
        {'AssetID':uid(rel or 'Assets'),'InternalItems':items or []}))

sizes={'Small':(1.5,1,.302,'Small Spin Collar'),'Medium':(3,1.5,.51,'Medium Spin Collar'),
       'Large':(6,2.5,1.81,'Walk-through Spin Collar'),'Fly':(6,2,1.75,'Fly-through Spin Collar')}
angles={'Top':(90,0,.70710677,0,.70710677),'Bottom':(-90,0,-.70710677,0,.70710677),
        'Left':(0,90,0,.70710677,.70710677),'Right':(0,-90,0,-.70710677,.70710677),
        'Front':(0,0,0,0,1),'Back':(0,180,0,1,0)}
def xyz(x,y,z):return {'X':x,'Y':y,'Z':z}
def dummies(key,width,height,t,head):
    a=[]
    def add(name,face,x,y,z,kind,scale):
        ax,ay,qx,qy,qw=angles[face]
        a.append({'Name':name,'Transform':{'Transform':{'Position':xyz(x+.125,y+.125,z+.125),
            'Orientation':dict(xyz(qx,qy,0),W=qw)},'EulerHint':xyz(ax,ay,0)},'Scale':xyz(*scale),
            'Type':kind,'SupportingFracture':None})
    add('Pivot','Top',0,0,0,'b80cb7d1-126f-406e-a1c7-6410109f3c1d',(1,1,1))
    add('BlockEffects','Front',0,0,0,'e9f28118-a0cf-4c6c-b6ad-2e0719e6cf5a',(.1,.1,.1))
    def port(face,x,y,z,suffix=''):
        add('Conveyor'+face+suffix,face,x,y,z,'29d45e5b-2ddf-4ba5-9031-885260550947',(.5,.5,.05))
    if head:
        r=width/2
        port('Left',-r,.25 if width==6 else 0,.25 if width==6 else 0)
        port('Right',r,.25 if width==6 else 0,-.25 if width==6 else 0)
        if width!=6:
            port('Front',0,0,-r)
            port('Back',0,0,r)
    if width==6:
        # Both pairs use the same cross-shaped port layout.
        half=1.5 if 'Large' in key else .75
        rim=height/2-.25
        for sign in (-1,1):
            face=('Front' if sign<0 else 'Back') if head else ('Bottom' if sign<0 else 'Top')
            for n,(x,v) in enumerate([(half,0),(-half,0),(0,rim),(0,-rim)]):
                port(face,x,v if head else sign*height/2,3*sign if head else v,str(n))
        if not head:
            for sign in (-1,1):
                add('ParkLock'+('A' if sign<0 else 'B'),'Front' if sign>0 else 'Back',0,rim-.105,sign*1.35,
                    'b15d441f-88d0-4722-a377-7adfd75579e7',(.24,.22,.085))
    if not head:
        if width!=6:
            port('Top',0,height/2,0)
            port('Bottom',0,-height/2,0)
        add('TerminalTop','Top',0,height/2-.01,-t,'b15d441f-88d0-4722-a377-7adfd75579e7',
            (.266,.082,.046) if width==1.5 else (.41,.18,.05))
    if width==6:
        for sign,label in [(-1,'Front'),(1,'Rear')]:
            # A fixed jamb target remains operable after the moving leaves clear.
            # The client also uses this terminal type for a live shutter hit.
            add('Transfer'+label,'Front' if sign<0 else 'Back',0,.41-height/2,sign*(2.995 if head else 1.385),
                'b15d441f-88d0-4722-a377-7adfd75579e7',(.84,.16,.09))
    return {'$DeltaEncoded':True,'Keys':[uid(key+'/'+d['Name']) for d in a],
        'Changed':[{'Kind':'Insert','Index':i,'Value':d} for i,d in enumerate(a)],'Removed':[]}

def generate(sdk):
    catalog=sdk/'Vanilla/Assets/Blocks/Rotor/250'
    group='RotorSmall/RotorSmall_Group.def'
    texts={'HaxCollarsGroup':'HaxMechanisms · Spin Collars'}
    asset('',items=[{'$Type':'VRage:Keen.VRage.ContentPipeline.Definitions.DefinitionSetItem','DefinitionSetName':'World'}])
    for number,(size,(w,h,t,title)) in enumerate(sizes.items()):
        base='Rotor'+size
        defs={}
        remap={}
        for head in (False,True):
            key=base+('Head' if head else '')
            prefix='RotorHead250' if head else 'Rotor250'
            names={'Binding':'','Server':'_Server','Client':'_Client','ServerComposition':'_ServerComposition',
                   'ClientComposition':'_ClientComposition','Model':'_BlockModelDefinition',
                   'Block':'_RotorHeadFunctionalBlockDefinition' if head else '_RotorsPowerableBlockDefinition'}
            if not head:names['Hinge']='_Rotors_HingeDefinition'
            asset(key)
            for part,suffix in names.items():
                d=json.loads((catalog/(prefix+suffix+'.partialdef')).read_text(encoding='utf-8-sig'))['$Value']
                path=f'{key}/{key}_{part}.partialdef'
                remap[d['Manipulator']['Guid']]=uid(path)
                defs[key,part]=(d,path)
            name='HaxCollars_'+key
            texts[name+'Name']=title+(' Ring' if head else '')
            texts[name+'Description']=('Rotating outer ring. Mount pods on the four radial small ports.' if head else
                'Build along the fixed axle. The concentric ring drives attached pods. '+(
                'Fit a matching extendable passage flush to the ring. Align and lock at zero degrees before opening the two gates.' if w==6 else 'Use the axial conveyor for cargo.'))
            kind=key+'/'+key+'_Kind.def'
            asset(kind,doc('Game2:Keen.Game2.Simulation.StreamedUI.Categories.BlockKindDefinitionObjectBuilder',
                {'Guid':uid(kind),'Name':name+'Name','Description':name+'Description',
                 'OrderingPriority':1+number+4*int(head),'BlockGroups':[{'Key':uid(key+'/Group'),'Value':uid(group)}]}))
        for (key,part),(d,path) in defs.items():
            m=d['Manipulator']
            # Inherit native controller, inventory, recipe and network configuration.
            # Only redirect the references unique to this stator/output pair.
            if part=='Model':
                geo=key+'/Geometry/'+key
                m={'Guid':uid(path),'Model':'{G}'+uid(geo+'.model'),
                   'Dummies':dummies(key,w,h,t,key.endswith('Head')),
                   'BuildProgressModels':[{'Key':uid(key+'/stage/'+str(i)),
                       'Value':{'BuildRatioLowerBound':ratio,'Model':'{G}'+uid(geo+suffix+'.model'),
                                'PartChanges':{'_data':[]}}}
                       for i,(suffix,ratio) in enumerate([('_Foundation',0),('_Assembly',.5333),('',1)])]}
            elif part=='Block':
                if w==6 and key!=base:m['MountPointGeneratorSettings']={'Directions':'Forward, Backward, Left, Right'}
                if key==base:m['ConsumedResource']={'Type':'bcded093-f5c0-4997-af3a-a6fbd853ad66','Amount':.5}
                m['UIData']={'Name':'HaxCollars_'+key+'Name','Icon':'{G}'+uid(key+'/'+key+'_Icon.png')}
                m['BlockKind']=uid(key+'/'+key+'_Kind.def')
            elif part=='Hinge':
                # The stock 1 m sphere can sit entirely inside a hollow collar.
                # Reach the rotating rim for manual reattachment. Native pivot
                # alignment, permissions and collision checks remain in force.
                m['AttachQuerySize']=max(1,w/2)
                m['VerticalOffsetMin']=0
                m['VerticalOffsetMax']=0
            elif part.endswith('Composition') or part in ('Client','Server'):
                removed='bc5652a0-1296-4040-adc3-a2b9c35d5afc'
                if part.endswith('Composition'):
                    tags=m.setdefault('TagSlots',{'$DeltaEncoded':True,'RemovedKeys':[],'ModifiedKeys':[]})
                    tags['RemovedKeys'].extend(['IBlockPhysicsColliderProvider','PhysicsColliderProvider',
                        'IMountPointModifier','IIntegrityModifier','BreakableBlockComponent'])
                    # The rigid block owns its bounds after stripping the fracture slot.
                    if not any(t['$Key']=='IBoundsProvider' for t in tags['ModifiedKeys']):
                        tags['ModifiedKeys'].append({'$Key':'IBoundsProvider','$Value':
                            '4f2bc5f9-6a6d-4347-a1eb-5937cbce6727' if key==base else '91e12dcf-837b-4bec-8269-cf48c52a1e1f'})
                    slots=m['Components']
                else:
                    inherited=defs[key,part+'Composition'][0]['Manipulator']['Components']['Keys']
                    slots=m['_entity'].setdefault('ObjectBuilders',{'$DeltaEncoded':True,'Keys':inherited.copy(),'Changed':[],'Removed':[]})
                idx=slots['Keys'].index(removed)
                slots['Keys'].pop(idx)
                slots['Removed'].append(removed)
                slots['Changed']=[e for e in slots['Changed'] if e['Index']!=idx]
                for e in slots['Changed']:
                    if e['Index']>idx:e['Index']-=1
            s=json.dumps(m)
            for a,b in remap.items():s=s.replace(a,b)
            d['Manipulator']=json.loads(s)
            assert d['Manipulator']['Guid']==uid(path)
            asset(path,doc('VRage:Keen.VRage.ContentPipeline.Definitions.PartialDefinitionDiff',d))
    asset(group,doc('Game2:Keen.Game2.Simulation.StreamedUI.Categories.BlockGroupDefinitionObjectBuilder',
        {'Guid':uid(group),'Name':'HaxCollarsGroup','Order':114,'Subcategories':[
        {'Key':uid('Mechanical'),'Value':'371a3ac1-2e00-4ee1-a9cf-7277ff97a603'}],'BlockKinds':[]}))
    asset('HaxCollars.loc-texts',texts)
    asset('HaxCollars_Locale.def',doc('VRage:Keen.VRage.Library.Localization.CultureInfoAssetDefinitionObjectBuilder',
        {'Guid':uid('HaxCollars_Locale.def'),'CultureId':'f59b9226-51d4-4fe7-9479-dfd24c60a387',
         'Resources':[{'Key':uid('Text'),'Value':{'ContentId':'HaxCollarsLabels','Asset':'{G}'+uid('HaxCollars.loc-texts')}}]}))

if __name__=='__main__':generate(Path(sys.argv[1]))
