const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const root=process.argv[2] || path.join(__dirname,'../Mod/HaxMechanical/Assets');
const value=f=>JSON.parse(fs.readFileSync(path.join(root,f),'utf8').replace(/^\uFEFF/,'')).$Value;
const def=n=>value('SmallDock/SmallDock_'+n+'.partialdef').Manipulator;
const dock=def('Block'),housing=def('Model'),group=value('CompactTelescoping/CompactTelescoping_Kind.def');
const placement=value('SmallDock/SmallDock_Placement.def');
assert.equal(dock.BlockKind,group.Guid);
assert.equal(dock.PlacerDefinition,placement.Guid);
assert.equal(placement.SizeGroup,'254cdfd1-5bbb-470c-b240-1810df783408');
assert.equal(value('SharedPlacement.partialdef').Manipulator.SizeGroup,'ec8fad91-ffdc-4d54-b403-a6a07fd5cce9');
assert.equal(dock.MountPointGeneratorSettings.Directions,'Up, Down, Left, Right, Backward');
assert.equal(def('Binding').ServerComposite,def('ServerComposition').Guid);
assert.equal(def('Binding').ClientPrefab,def('Client').Guid);
for(const side of ['Server','Client']){
    const composite=def(side+'Composition');
    assert.equal(def(side)._entity.Definition,composite.Guid);
    const slots=composite.Components;
    const anchors=slots.Changed.filter(c=>c.Value.Type==='VRage:Keen.VRage.Physics.Components.SharedMotionPhysicsConstraintComponent');
    assert.equal(anchors.length,1);
    assert.equal(anchors[0].Index,slots.Keys.length-1);
    const builders=def(side)._entity.ObjectBuilders;
    assert.deepEqual(builders.Keys,slots.Keys);
    assert.deepEqual(builders.Changed,[{Kind:'Insert',Index:anchors[0].Index,Value:null}]);
    const refs=composite.Components.Changed.map(e=>e.Value.Definition);
    for(const id of [dock.Guid,housing.Guid,'cea9e94c-d3f5-473e-9371-8f6f0614113b',def('Breakable').Guid])
        assert(refs.includes(id),side+' missing Connector50 dependency '+id);
    if(side==='Server')assert(refs.includes('ea51881b-d3df-428b-9321-19ca4b06887a'));
}
const dummies=housing.Dummies.Changed.map(e=>e.Value);
const front=dummies.find(d=>d.Name==='SmallConveyor_Front_01');
assert.equal(front.Type,'29d45e5b-2ddf-4ba5-9031-885260550947');
assert.deepEqual(front.Scale,{X:.35,Y:.35,Z:.25});
const ports=dummies.filter(d=>d!==front).filter(d=>d.Type==='29d45e5b-2ddf-4ba5-9031-885260550947');
assert.equal(ports.length,5);
for (const d of [front,...ports])assert.equal(d.HighlightSection.Id,d.Name);
for (const [key,list] of [['SmallDock',[...ports,front]],['Housing',ports],['Stage9',[front]]]){
    const fbx=fs.readFileSync(path.join(root,'SmallDock/Geometry/'+key+'.fbx'),'latin1');
    const sections=Array.from(fbx.matchAll(/sectionS[\s\S]{0,42}?(SmallConveyor_[A-Za-z]+_01)/g),m=>m[1]);
    assert.deepEqual(sections.sort(),list.map(d=>d.Name).sort(),key);
}
const needed=new Set(['0,0,1','1,0,0','-1,0,0','0,1,0','0,-1,0']);
for(const port of ports){
    const {Position:p,Orientation:q}=port.Transform.Transform;
    const normal=[-2*q.W*q.Y,2*q.W*q.X,2*(q.X**2+q.Y**2)-1].map(n=>Math.round(n)||0);
    assert(needed.delete(normal.join()),port.Name);
    assert.deepEqual([p.X,p.Y,p.Z],normal.map(n=>.125+.25*n));
    assert.deepEqual(port.Scale,{X:.5,Y:.5,Z:.05});
}
const pivot=dummies.find(d=>d.Name==='Pivot').Transform.Transform.Position;
assert.deepEqual(pivot,{X:.125,Y:.125,Z:-.1469402});
const detector=dummies.find(d=>d.Name==='ConnectorVolumeDetector');
for(const extension of [0,1,2,3])
    assert(Math.abs(pivot.Z-extension-detector.Transform.Transform.Position.Z)<detector.Scale.Z/2);
const readSource=f=>fs.readFileSync(path.join(__dirname,'../Plugin/Game',f+'.cs'),'utf8');
const visual=readSource('DockVisual');
assert(visual.includes(dock.Guid));
assert(readSource('DockPersistence').includes(def('ServerComposition').Guid));
for(const part of ['Housing',...Array.from({length:9},(_,i)=>'Stage'+(i+1))])
    assert(visual.includes(value('SmallDock/Geometry/'+part+'.model.meta').AssetID),part);
for(const kind of ['Small','Compact','Walk'])for(const suffix of ['Lamp','LampBase']){
    const name='SmallDock/Geometry/'+kind+suffix+'.model';
    assert(readSource('TravelPanel').includes(value(name+'.meta').AssetID));
    assert.deepEqual(value(name).MaterialAssignments,[{MaterialName:'EmissiveOff',MaterialReference:'d2648963-ef2b-442d-af7b-ee3d79dad677'}]);
    for(const lod of value(name).GeometryAssets)assert.deepEqual(lod.UsedMaterials,['EmissiveOff']);
}
const cube=JSON.parse(fs.readFileSync(path.join(root,'SmallDock/Geometry/SmallDock_collision.gltf'),'utf8'));
assert.deepEqual(cube.accessors[0].min,[-.25,-.25,-.25]);
assert.deepEqual(cube.accessors[0].max,[.25,.25,.25]);
for(const retired of ['SmallConveyor','SmallConveyorHead'])assert(!fs.existsSync(path.join(root,retired)));
console.log('PASS telescoping size pair, native Connector50 and inventory, 5 fixed ports, 9 moving models, alignment volume');
