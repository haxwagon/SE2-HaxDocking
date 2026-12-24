"""Native mechanical conveyor, using the same templates as the passages."""
import copy
import json
from arm_defs import assets, asset, geom, read, uid, write, xyz

BASE='SmallConveyor'
HEAD=BASE+'Head'
COUNT=6
def offset(i):
    return .037+.003*i

def make_ports(key,model):
    head=key==HEAD
    d={e['Value']['Name']:e['Value'] for e in model['Dummies']['Changed']}
    pivot=d['Pivot']
    # Only the forward half of the receiver contains the head when parked.
    pivot['Transform']['Transform']['Position']=xyz(.125,.125 if head else .375,.125)
    entries=[pivot]
    def port(name,x,y,z):
        p=d[name]
        p['Transform']['Transform']['Position']=xyz(.125+x,.125+y,.125+z)
        entries.append(p)
    if not head:
        port('ConveyorLeft',-.25,.25,0)
        port('ConveyorRight',.25,.25,0)
        port('ConveyorFront',0,.25,-.25)
        port('ConveyorBack',0,.25,.25)
    port('ConveyorEnd0',0,.25 if head else 0,0)
    entries[-1]['Name']='ConveyorOutlet' if head else 'ConveyorRear'
    return {'$DeltaEncoded':True,'Keys':[uid(key+'/'+p['Name']) for p in entries],
            'Changed':[dict(Kind='Insert',Index=i,Value=p) for i,p in enumerate(entries)],'Removed':[]}

def generate():
    texts=read(assets/'HaxDocking.loc-texts')
    texts['HaxMechanical_Conveyors']='HaxMechanical · Extendable Conveyors'
    group=BASE+'/'+BASE+'_Group.def'
    docs={}
    mapping={}
    for key in [BASE,HEAD]:
        asset(key)
        old='CompactArm'+('Head' if key==HEAD else '')
        for path in (assets/old).glob('*.*def'):
            name=path.name.replace(old,key)
            dest=key+'/'+name
            v=read(path)
            m=v['$Value']
            m=m.get('Manipulator',m)
            mapping[m['Guid']]=uid(dest)
            docs[dest]=v
        label='HaxMechanical_'+key
        texts[label+'Name']='Extendable Small Conveyor'+(' Head' if key==HEAD else '')
        texts[label+'Description']=('Build onto the forward conveyor face. The piston carries cargo and power while attached.' if key==HEAD else
            'Five small ports in a sealed 0.5 m cube. Use the piston controls to extend the buildable conveyor head up to 2 m.')
        def edit(part):
            return docs[f'{key}/{key}_{part}.partialdef']['$Value']['Manipulator']
        model=edit('Model')
        model.update(Model=geom(key,key),DamagedModel=geom(key,key),FractureModel=geom(key,key+'Fractured'),
            Dummies=make_ports(key,model),BuildProgressModels=[dict(Key=uid(key+'/stage'),Value=dict(
                BuildRatioLowerBound=0,Model=geom(key,key),PartChanges={'_data':[]}))])
        edit('Breakable')['CriticalFractures']['Added']=[dict(Id='Fracture_01')]
        block=edit('Block')
        block['UIData']=dict(Name=label+'Name',Icon='{G}'+uid(f'{key}/{key}_Icon.png'))
        block['MountPointGeneratorSettings']['Directions']='Up' if key==HEAD else 'Forward, Backward, Left, Right, Down'
        # The native piston template inherits zero permeability at full build.
        # Permeability is a runtime field, not a writable partial-def member.
        kind=docs[f'{key}/{key}_Kind.def']['$Value']
        kind.update(Name=label+'Name',Description=label+'Description',OrderingPriority=2 if key==HEAD else 1,
                    BlockGroups=[dict(Key=uid(key+'/group'),Value=uid(group))])
    docs[group]['$Value'].update(Name='HaxMechanical_Conveyors',Order=114)
    def root(part):
        return docs[f'{BASE}/{BASE}_{part}.partialdef']['$Value']['Manipulator']
    root('Piston').update(DistanceMax=2,AttachQuerySize=.5,VelocityMin=-2,VelocityMax=2)
    children=root('Client')['_entity']['ObjectBuilders']['Changed'][0]['Value']['Children']
    colliders=root('Collider')['SubParts']
    for i in range(1,COUNT+1):
        stem=BASE+'S'+str(i)
        def target(k):return f'{BASE}/{stem}_{k}.def'
        if i>4:
            for k in ['Visual','Collision','Part']:
                v=copy.deepcopy(docs[target(k).replace(stem,BASE+'S4')])
                v['$Value']['Guid']=uid(target(k))
                docs[target(k)]=v
            for seq in [children,colliders]:
                e=copy.deepcopy(seq['Changed'][-1])
                e['Index']=i-1
                seq['Changed'].append(e)
                seq['Keys'].append(uid(stem+('/client' if seq is children else '/collision')))
        for k in ['Visual','Collision']:
            m=docs[target(k)]['$Value']
            m['Model']=geom(BASE,stem)
            if k=='Visual':
                step=m['BuildProgressModels'][0]
                step['Key']=uid(stem+'/stage')
                step['Value']['Model']=m['Model']
        part=docs[target('Part')]['$Value']
        for c in part['Components']:
            if c['Value']['Type'].endswith('.BlockModelComponent'):
                c['Value']['Definition']=uid(target('Visual'))
        child=children['Changed'][i-1]['Value']
        child.update({'$ObjectId':i-1,'Definition':uid(target('Part')),'DebugName':'S'+str(i)})
        xform=child['ObjectBuilders'][1]['Value']['TransformWithEulerHint']
        xform['Transform']['Position']=xyz(0,offset(i),0)
        shape=colliders['Changed'][i-1]['Value']
        shape.update(Model=uid(target('Collision')),BaseTransform=copy.deepcopy(xform))
    for path,v in docs.items():
        raw=json.dumps(v)
        for old,new in mapping.items():raw=raw.replace(old,new)
        asset(path,json.loads(raw))
    write(assets/'HaxDocking.loc-texts',texts)

if __name__=='__main__':generate()
