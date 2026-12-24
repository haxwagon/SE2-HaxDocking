const fs = require('node:fs'), path = require('node:path'), assert = require('node:assert/strict');
const root = process.argv[2] || path.join(__dirname,'../Mod/HaxMechanical/Assets');
const read = f => JSON.parse(fs.readFileSync(path.join(root,f),'utf8').replace(/^\uFEFF/,''));
const def = (k,n) => read(k+'/'+k+'_'+n+'.partialdef').$Value.Manipulator;
const base='SmallConveyor', head=base+'Head';
const piston=def(base,'Piston'), parts=def(base,'Collider').SubParts.Changed;
const children=def(base,'Client')._entity.ObjectBuilders.Changed[0].Value.Children.Changed;
assert.equal(piston.TopPrefab,def(head,'Server').Guid);
assert.equal(piston.DistanceMax,2);
assert.equal(parts.length,6);
assert.equal(children.length,parts.length);
assert.equal(def(base,'Block').MountPointGeneratorSettings.Directions,'Forward, Backward, Left, Right, Down');
assert.equal(def(head,'Block').MountPointGeneratorSettings.Directions,'Up');
const mounts = [
    [-.125,.375,.125,-1,0,0],[.375,.375,.125,1,0,0],
    [.125,.375,-.125,0,0,-1],[.125,.375,.375,0,0,1],
    [.125,.125,.125,0,-1,0],[.125,.375,.125,0,1,0]
];
function hulls(k,name){
    const doc=read(k+'/Geometry/'+name+'_collision.gltf');
    return doc.nodes.map(node=>{
        const a=doc.accessors[doc.meshes[node.mesh].primitives[0].attributes.POSITION];
        return [0,1,2].map(i=>[a.min[i]+node.translation[i]-.125,a.max[i]+node.translation[i]-.125]);
    });
}
for(const k of [base,head]){
    const block=def(k,'Block');
    assert.ok(!block.Permeability);
    assert.ok(block.UIData.Name.startsWith('HaxMechanical_'));
    const labels=read('HaxDocking.loc-texts');
    assert.match(labels[block.UIData.Name],/Extendable Small Conveyor/);
    const model=def(k,'Model'), d=model.Dummies.Changed.map(e=>e.Value);
    assert.equal(d.length,k===base?6:2);
    assert.equal(d.shift().Transform.Transform.Position.Y,k===head?.125:.375);
    for(const port of d){
        const {Position:p,Orientation:q}=port.Transform.Transform;
        assert.equal(port.Type,'29d45e5b-2ddf-4ba5-9031-885260550947');
        assert.deepEqual(port.Scale,{X:.5,Y:.5,Z:.05});
        const normal=[-2*q.W*q.Y,2*q.W*q.X,2*(q.X**2+q.Y**2)-1].map(n=>Math.round(n)||0);
        assert.deepEqual([p.X,p.Y,p.Z,...normal],mounts.shift());
    }
    assert.equal(hulls(k,k).length,hulls(k,k+'Fractured').length);
    assert.equal(model.FractureModel,'{G}'+read(k+'/Geometry/'+k+'Fractured.model.meta').$Value.AssetID);
}
assert.equal(mounts.length,0);
const walls=hulls(base,base), nose=hulls(head,head);
assert.deepEqual(walls[0],[[-.25,.25],[0,.032],[-.25,.25]]);
assert.equal(Math.max(...walls.map(w=>w[1][1])),.5);
const tubes=parts.map(({Value:v},i)=>{
    const stem=base+'S'+(i+1),get=s=>read(base+'/'+stem+'_'+s+'.def').$Value;
    const child=children[i].Value,visual=get('Visual'),shape=get('Collision'),part=get('Part');
    assert.equal(child.$ObjectId,i);
    assert.equal(child.Definition,part.Guid);
    assert.equal(v.Model,shape.Guid);
    assert.equal(visual.Model,shape.Model);
    assert.equal(visual.Model,'{G}'+read(base+'/Geometry/'+stem+'.model.meta').$Value.AssetID);
    assert.ok(JSON.stringify(part).includes(visual.Guid));
    assert.deepEqual(child.ObjectBuilders[1].Value.TransformWithEulerHint,v.BaseTransform);
    const [box]=hulls(base,stem);
    return {box,start:v.BaseTransform.Transform.Position.Y};
});
function shift(box,dy){return [box[0],box[1].map(y=>y+dy),box[2]];}
function overlaps(a,b){return a.every(([lo,hi],i)=>hi>b[i][0]+1e-6 && lo<b[i][1]-1e-6);}
for(let mm=0;mm<=2000;mm++){
    const pos=mm/1000;
    const top=nose.map(h=>shift(h,.25+pos));
    let end=.5;
    for(const [i,tube] of tubes.entries()){
        const b=shift(tube.box,tube.start+Math.min(pos,(i+1)*2/tubes.length));
        assert.ok(b[1][0]<end,'sleeve gap');
        assert.ok(!walls.some(w=>overlaps(w,b)),'fixed wall interference');
        end=b[1][1];
    }
    assert.ok(end>Math.min(...top.map(b=>b[1][0])),'disconnected moving head');
    assert.ok(!top.some(b=>walls.some(w=>overlaps(w,b))),'head hits fixed housing');
    assert.ok(Math.abs(Math.max(...top.map(b=>b[1][1]))-(.5+pos))<1e-6);
}
console.log('PASS 0.5 m receiver, six small ports, fixed bulkhead, matched moving collision and 2,001 stroke positions');
