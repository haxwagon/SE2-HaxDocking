const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const collarSources=path.join(__dirname,'../Plugin/Game/Collars');
for(const file of fs.readdirSync(collarSources).filter(f=>f.endsWith('.cs'))){
    const source=fs.readFileSync(path.join(collarSources,file),'utf8');
    assert.doesNotMatch(source,/[\u00c2\u00c3\ufffd]|\u00e2[\u20ac\u2020\u02c6]/u,file+' contains corrupted UTF-8');
}
// A transfer holds the hinge, never the independent passage piston.
const gates=fs.readFileSync(path.join(collarSources,'PortHooks.cs'),'utf8');
assert.match(gates,/typeof\(HingeComponent\),\s*"SetLocked"/);
assert.doesNotMatch(gates,/typeof\(PistonComponent\),\s*"SetLocked"|\.(?:SetLocked|SetVelocity)\s*\(|\b(?:p|piston)\.Locked\b/);
assert.match(gates,/Complete\(PistonComponent p\)=>p\.IsConnected&&\s*p\.ConnectedEntity/);
for(const file of ['PortHooks.cs','Hooks.cs','GateUse.cs','Controls.cs']){
    const collar=fs.readFileSync(path.join(collarSources,file),'utf8');
    assert.doesNotMatch(collar,/\b(?:DockAction|DockMotion|DockPersistence|DockVisual|SetHatch|ToggleHatch)\b/,
        file+' must not control the separate passage iris');
}
console.log('PASS collar gates independent of passage iris and piston lock');
const root=process.argv[2]||path.join(__dirname,'../Mod/HaxMechanical/Assets');
const read=name=>JSON.parse(fs.readFileSync(path.join(root,name),'utf8').replace(/^\uFEFF/,''));
const def=(key,part)=>read(key+'/'+key+'_'+part+'.partialdef').$Value.Manipulator;
function collisionBoxes(k,part=k){
    const shape=read(k+'/Geometry/'+part+'_collision.gltf');
    const buffer=fs.readFileSync(path.join(root,k,'Geometry',shape.buffers[0].uri));
    return shape.nodes.map(node=>{
        const a=shape.accessors[shape.meshes[node.mesh].primitives[0].attributes.POSITION];
        const view=shape.bufferViews[a.bufferView];
        const corners=Array.from({length:a.count},(_,i)=>[0,1,2].map(d=>buffer.readFloatLE(view.byteOffset+12*i+4*d)));
        return [0,1,2].map(d=>[Math.min(...corners.map(v=>v[d])),Math.max(...corners.map(v=>v[d]))]);
    });
}
// Collar Y and passage X share the bearing axis. Neither ring rotation
// nor extension along passage Y changes these projections.
function span(k,axis,part=k){
    const ranges=collisionBoxes(k,part).map(box=>box[axis]);
    return [Math.min(...ranges.map(r=>r[0])),Math.max(...ranges.map(r=>r[1]))];
}
const core=span('RotorLarge',1),ring=span('RotorLargeHead',1);
assert.deepEqual(core,[-1.5,1.5]);
assert.deepEqual(ring,[-1.25,1.25]);
const pitch=core[1]-core[0];
for(const part of ['WalkthroughArm','WalkthroughArmHead','WalkthroughArmS1','WalkthroughArmS2','WalkthroughArmS3','WalkthroughArmS4']){
    const [left,right]=span(part.endsWith('Head')?part:'WalkthroughArm',0,part);
    assert.ok(left>=ring[0]&&right<=ring[1],part);
    assert.ok(pitch+left-right>=.5,part+' lacks axial clearance');
}
console.log('PASS 3 m core, 2.5 m ring and adjacent passage clearance at every stroke');
for(const base of ['CompactArm','WalkthroughArm']){
    const head=base+'Head',stroke=def(base,'Piston'),walls=def(base,'Collider').SubParts.Changed;
    assert.equal(stroke.TopPrefab,def(head,'Server').Guid);
    assert.equal(stroke.DistanceMax,5);
    assert.equal(walls.length,4);
    for(const k of [base,head]){
        const model=def(k,'Model');
        const ports=model.Dummies.Changed.map(d=>d.Value).filter(d=>d.Name.startsWith('Conveyor'));
        assert.equal(ports.length,8);
        const width=base==='CompactArm'?2:2.5,height=base==='CompactArm'?2:3.5,length=k===head?.5:1.5;
        const ends=ports.filter(p=>p.Name.startsWith('ConveyorEnd'));
        assert.deepEqual(ends.map(p=>{const {X,Z}=p.Transform.Transform.Position;return [X-.125,Z-.125]}),
            [[.25-width/2,0],[width/2-.25,0],[0,.25-height/2],[0,height/2-.25]]);
        assert.equal(model.Dummies.Changed.filter(d=>/^Hax(Extend|Retract)/.test(d.Value.Name)).length,4);
        for(const p of ports){
            const {X,Y,Z}=p.Transform.Transform.Position;
            const local=[X-.125+width/2,Y-.125,Z-.125+height/2];
            const faces=[width,length,height];
            assert.equal(local.filter((v,i)=>v===0||v===faces[i]).length,1);
            if(!ends.includes(p)){
                assert.equal(local[1],length/2,'longitudinal centre');
                assert.equal(local[p.Name==='ConveyorLeft'||p.Name==='ConveyorRight'?2:0],
                    p.Name==='ConveyorLeft'||p.Name==='ConveyorRight'?height/2:width/2,'transverse centre');
                continue;
            }
            for(const [i,v] of local.entries())if(v!==0&&v!==faces[i]){
                assert.ok(v>=.25&&v<=faces[i]-.25);
                if(ends.includes(p)&&v===faces[i]/2)continue;
                assert.equal((v-.25)%.5,0,'port off 0.5 m pitch');
            }
        }
        if(k===head){
            const handles=model.Dummies.Changed.filter(d=>d.Value.Name.startsWith('HaxHatch'));
            assert.equal(handles.length,2);
            for(let i=0;i<(width===2?4:8);i++){
                const blade=read(k+'/Geometry/Iris'+i+'.model').$Value;
                assert.deepEqual(blade.GeometryAssets[0].UsedMaterials,['PaintedMetalColorable']);
                const shape=read(k+'/Geometry/Iris'+i+'_collision.gltf');
                assert.equal(shape.nodes.length,1);
            }
        }
        const mount=k===head?'Up':'Down';
        assert.ok(def(k,'Block').MountPointGeneratorSettings.Directions.split(', ').includes(mount));
        const walls=collisionBoxes(k);
        for(let x=.125-width/2;x<width/2;x+=.25)for(let z=-height/2+.125;z<height/2;z+=.25){
            const expected=Math.abs(x)>width/2-.5||Math.abs(z)>height/2-.5;
            for(const y of [0,length]){
                const solid=walls.some(w=>[x,y,z].every((v,i)=>v>=w[i][0]&&v<=w[i][1]));
                assert.equal(solid,expected,'mounting frame boundary');
            }
        }
        assert.ok(model.DamagedModel,"SE2 requires a damaged replacement on breakable blocks");
        assert.equal(model.FractureModel,'{G}'+read(k+'/Geometry/'+k+'Fractured.model.meta').$Value.AssetID);
        assert.equal(read(k+'/Geometry/'+k+'Fractured_collision.gltf').nodes.length,4);
        for(const side of ['Client','Server']){
            const comp=def(k,side+'Composition');
            assert.equal(def(k,side)._entity.Definition,comp.Guid);
            assert.ok(JSON.stringify(comp).includes(def(k,'Block').Guid));
        }
    }
    const children=def(base,'Client')._entity.ObjectBuilders.Changed[0].Value.Children.Changed;
    for(const [i,entry] of walls.entries()){
        const k=base+'/'+base+'S'+(i+1);
        const part=read(k+'_Part.def').$Value,collision=read(k+'_Collision.def').$Value,mesh=read(k+'_Visual.def').$Value;
        assert.equal(collision.Guid,entry.Value.Model);
        assert.equal(mesh.Model,collision.Model);
        assert.equal(children[i].Value.Definition,part.Guid);
        assert.ok(JSON.stringify(part).includes(mesh.Guid));
        assert.deepEqual(children[i].Value.ObjectBuilders[1].Value.TransformWithEulerHint,entry.Value.BaseTransform);
    }
    for(let mm=0;mm<=5000;mm+=5){
        let end=1.5;
        walls.forEach(({Value},i)=>{
            const start=Value.BaseTransform.Transform.Position.Y+Math.min(mm/1000,(i+1)*stroke.DistanceMax/4);
            assert.ok(start<end,'open joint between sleeves');
            end=start+1.42;
        });
        assert.ok(Math.abs(end-(1.5+mm/1000))<.005);
    }
    console.log('PASS',base,'native head, ports, collider references and 1001 stroke positions');
}
for(const key of ['CompactTelescoping','WalkthroughTelescoping']){
    const controls=def(key,'Model').Dummies.Changed.map(e=>e.Value)
      .filter(d=>/^Hax(Extend|Retract|IrisToggle)/.test(d.Name))
      .sort((a,b)=>a.Transform.Transform.Position.Z-b.Transform.Transform.Position.Z);
    assert.deepEqual(controls.map(d=>d.Name),['HaxExtendRight','HaxIrisToggle','HaxRetractRight']);
    assert.equal(new Set(controls.map(d=>d.Transform.Transform.Position.X)).size,1);
    assert.ok(controls.every(d=>d.Transform.Transform.Position.Y===.125));
}
for(const [crew,passage] of [['RotorFly','CompactArm'],['RotorLarge','WalkthroughArm']]){
    const points=(k,prefix)=>def(k,'Model').Dummies.Changed.map(d=>d.Value)
        .filter(d=>d.Name.startsWith(prefix)).map(d=>d.Transform.Transform.Position);
    const layout=coords=>coords.map(p=>p.map(v=>v-.125).join(',')).sort();
    if(crew==='RotorLarge'){
        for(const [face,sign] of [['Left',-1],['Right',1]]){
            const p=points(crew+'Head','Conveyor'+face);
            assert.deepEqual(p,[{X:.125+sign*3,Y:.125,Z:.125}]);
        }
        console.log('PASS walk-through ring top and bottom sockets centered in both orientations');
    }
    const rim=layout(points(passage,'ConveyorEnd').map(p=>[p.Z,p.X]));
    assert.equal(rim.length,4);
    assert.deepEqual(layout(points(passage+'Head','ConveyorEnd').map(p=>[p.Z,p.X])),rim);
    for(const side of ['Front','Back']){
        assert.deepEqual(layout(points(crew+'Head','Conveyor'+side).map(p=>[p.X,p.Y])),rim);
    }
    for(const side of ['Top','Bottom']){
        const face=(side==='Top'?1:-1)*(crew==='RotorLarge'?1.5:1);
        assert.ok(points(crew,'Conveyor'+side).every(p=>Math.abs(p.Y-.125-face)<1e-6));
        assert.deepEqual(layout(points(crew,'Conveyor'+side).map(p=>[p.X,p.Z])),rim);
    }
    for(const removed of ['MotorStop','KeyFront','KeyRear','KeyClose'])assert.equal(points(crew,removed).length,0);
    for(const action of ['ParkLock','ResumeSpin']){
        const keys=points(crew,action);
        assert.equal(keys.length,2);
        assert.ok(keys.every(p=>Math.abs(p.X-.125-(action==='ParkLock'?.084:-.084))<.00001));
        assert.ok(keys.every(p=>Math.abs(Math.abs(p.Z-.125)-1.259)<.00001));
    }
    console.log('PASS',crew,'paired controls and four matching conveyor centres on each outlet');
}
for(const k of ['RotorSmall','RotorMedium','RotorFly','RotorLarge'])
    assert.equal(def(k,'Block').MountPointGeneratorSettings.Directions,'Up, Down');
