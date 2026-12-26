const fs=require("node:fs"),p=require("node:path"),assert=require("node:assert/strict")
const root=p.resolve(__dirname,"..")
const project="HaxMechanical",area="Docking",expected=4
const read=file=>JSON.parse(fs.readFileSync(file,"utf8").replace(/^\uFEFF/,"")).$Value
const folder=p.join(root,"Mod",project), assets=p.join(folder,"Assets")
const vrg=read(p.join(folder,project+".vrgproj"))
assert.equal(vrg.Type,"Mod")
assert.equal(vrg.Name,project)
assert.deepEqual(vrg.ProjectDependencies.map(x=>x.Guid),["56dacb76-e25e-468a-9432-21964a9a0569"])
assert.equal(read(assets+".meta").InternalItems[0].DefinitionSetName,"World")
const ids=new Set([vrg.ProjectID.Guid])
const size=read(p.join(assets,"WalkthroughSize.def"))
const joint=read(p.join(assets,"WalkthroughConnector.partialdef"))
for(const [file,id] of [["WalkthroughSize.def",size.Guid],["WalkthroughConnector.partialdef",joint.Manipulator.Guid]]){
 assert.equal(read(p.join(assets,file+".meta")).AssetID,id)
 assert(!ids.has(id));ids.add(id)
}
assert.equal(joint.BaseDefinition,"4e471e2e-d300-4391-a87a-a85234d038a6")
assert.equal(joint.Manipulator.ConnectorSize,size.Guid)
assert(!["72ab3e89-f4f9-48bc-8045-97cd7b5d31a7","d268b52a-8a64-4a04-be52-bcc5b5df800e"].includes(size.Guid))
const dirs=fs.readdirSync(assets,{withFileTypes:true}).filter(x=>x.isDirectory())
const blocks=dirs.filter(x=>/^(Compact|Walkthrough)/.test(x.name)&&!x.name.includes("Arm"))
assert.deepEqual(dirs.filter(x=>x.name.includes("Arm")).map(x=>x.name).sort(),["CompactArm","CompactArmHead","WalkthroughArm","WalkthroughArmHead"])
assert.equal(blocks.length,expected)
const labels=JSON.parse(fs.readFileSync(p.join(assets,"HaxDocking.loc-texts"),"utf8"))
const group=read(p.join(assets,"CompactFixed","CompactFixed_Group.def"))
assert(labels[group.Name])
for(const {name} of blocks){
 const blockdir=p.join(assets,name)
 function load(part){
   const file=p.join(blockdir,name+"_"+part+(["Group","Kind"].includes(part)?".def":".partialdef"))
   const doc=read(file)
   const value=doc.Manipulator??doc
   assert.equal(value.Guid,read(file+".meta").AssetID)
   assert(!ids.has(value.Guid));ids.add(value.Guid)
   if(doc.Manipulator){
     assert.equal(doc.PartialDefinitionKind,"Copy")
     assert.notEqual(doc.BaseDefinition,value.Guid)
   }
   return value
 }
 const kind=load("Kind"),def=load("Block"),bind=load("Binding")
 const model=load("Model"),geometry=p.join(blockdir,"Geometry",name)
 const walk=name.startsWith("Walkthrough"),sliding=name.endsWith("Telescoping")
 const block=read(p.join(blockdir,name+"_Block.partialdef"))
 assert.equal(block.BaseDefinition,"b233adfb-7daa-493b-bdb6-b32b2011a271")
 assert(block.DefinitionType.endsWith(".PowerableBlockDefinition"))
 const dummy=key=>model.Dummies.Changed.find(d=>d.Value.Name===key)?.Value
 const pos=d=>d.Transform.Transform.Position
 const front=walk?-.625:-.375
 if(walk){
   assert.equal(dummy("Pivot").Type,"b80cb7d1-126f-406e-a1c7-6410109f3c1d")
   assert.deepEqual(pos(dummy("Pivot")),{X:.125,Y:.125,Z:-.64414036})
   assert.equal(dummy("ItemEjector").Type,"3cf3a38d-1700-4012-b871-7a5eb76258d1")
 }
 if(walk || sliding){
   const detector=walk?dummy("ConnectorVolumeDetector"):model.Dummies.Changed.find(d=>d.Kind==="Update" && model.Dummies.Keys[d.Index]==="af40e764-0f4e-493f-a7da-e97646c846e9").Value
   if(walk)assert.equal(detector.Type,"eb7869c7-2636-435b-8b86-bdda145f4737")
   assert.equal(detector.Scale.Z,sliding?7:3)
   // Both extended collars can span 4 m before either grid reaches the other.
   assert(pos(detector).Z-detector.Scale.Z/2 < front-(sliding?4:0))
   assert(pos(detector).Z+detector.Scale.Z/2 > front)
 }
 const targets=["HaxHatchFront","HaxHatchBack"]
 for(const target of targets){
   const d=model.Dummies
   assert.equal(new Set(d.Keys).size,d.Keys.length)
   const hits=d.Changed.filter(x=>x.Value.Name===target)
   assert.equal(hits.length,1,name+" "+target)
   assert.equal(hits[0].Kind,"Insert")
   assert(d.Keys[hits[0].Index])
   assert.equal(hits[0].Value.Type,"b15d441f-88d0-4722-a377-7adfd75579e7")
 }
 const ref=file=>"{G}"+read(file+".meta").AssetID
 assert.equal(model.Model,ref(geometry+".model"))
 assert(model.BuildProgressModels.every(x=>x.Value.Model===model.Model))
 const source=read(geometry+".model")
 const body=source.GeometryAssets[0].UsedMaterials.filter(x=>!x.startsWith("Service_"))
 assert.deepEqual(body,["PaintedMetalColorable","PaintedMetalDarker","PaintedMetalGrey","PaintedMetalYellow"])
 assert.equal(source.MaterialAssignments.find(m=>m.MaterialName==="PaintedMetalYellow").MaterialReference,"d74fe97a-dbf1-4b0f-8e1b-90f6fa3b1b27")
 const fbx=fs.readFileSync(geometry+".fbx","latin1")
 const sections=Array.from(fbx.matchAll(/sectionS[\s\S]{0,42}?(SmallConveyor_[A-Za-z]+_01)/g),m=>m[1])
 assert.equal(new Set(sections).size,4,name+" FBX conveyor sections")
 assert.equal(source.GeometryAssets[0].AssetReference,ref(geometry+".fbx"))
 assert(fs.statSync(geometry+".fbx").size>1024)
 assert.equal(source.CollisionShapesAsset.AssetReference,ref(geometry+"_collision.gltf"))
 const collision=JSON.parse(fs.readFileSync(geometry+"_collision.gltf","utf8"))
 assert.equal(collision.extensions.MSFT_collision_primitives.colliders.length,16)
 const bytes=fs.readFileSync(geometry+"_collision.bin")
 const radius=name.startsWith("Compact")?0.48:1.15
 const bounds=[0,1,2].map(axis=>{
   const coords=collision.nodes.flatMap(node=>{
     const attr=collision.meshes[node.mesh].primitives[0].attributes.POSITION
     return ["min","max"].map(extreme=>collision.accessors[attr][extreme][axis]+node.translation[axis])
   })
   return [Math.min(...coords),Math.max(...coords)]
 })
 const edge=walk?[-1.125,1.375]:[-.625,.875]
 assert.deepEqual(bounds,[edge,edge,[front,.625]],name+" collision footprint")
 // Verify the stock UseConveyor dummy faces outward, lines up with a physical
 // side, has its own mesh section and leaves the hatch targets clear.
 for(const [side,axis,sign] of [["Right",0,1],["Left",0,-1],["Top",1,1],["Bottom",1,-1]]){
   const id="SmallConveyor_"+side+"_01",port=dummy(id)
   const at=edge[sign>0?1:0],z=bounds[2][1]-.25
   // A 50 cm port must span two full grid cells on both transverse axes.
   for (const coord of [pos(port).Z,axis===0?pos(port).Y:pos(port).X])
     assert(Number.isInteger((coord-.125)/.25),name+" "+id+" half-cell offset")
   assert.equal(port.Type,"29d45e5b-2ddf-4ba5-9031-885260550947")
   assert.deepEqual(pos(port),{X:axis===0?at:.125,Y:axis===1?at:.125,Z:z})
   assert.deepEqual(port.Scale,{X:.5,Y:.5,Z:.05})
   assert.equal(port.HighlightSection.Id,id)
   assert(sections.includes(id))
   const q=port.Transform.Transform.Orientation
   const forward=axis===0?-2*(q.X*q.Z+q.W*q.Y):2*(q.W*q.X-q.Y*q.Z)
   assert(Math.abs(forward-sign)<1e-6)
   for(const h of targets.map(dummy)){
     assert(h.Scale.X/2+port.Scale.Z/2<Math.abs(at-.125),id+" intersects hatch")
   }
   // Sample the flat face of the convex collision wedges at the centre
   // and near all four corners of the usable 45 cm square.
   for(const [u,v] of [[0,0],[-.22,-.22],[.22,-.22],[-.22,.22],[.22,.22]]){
     assert(collision.nodes.some(node=>{
       const acc=collision.accessors[collision.meshes[node.mesh].primitives[0].attributes.POSITION]
       const offset=collision.bufferViews[acc.bufferView].byteOffset
       const verts=Array.from({length:acc.count},(_,i)=>[0,1,2].map(j=>bytes.readFloatLE(offset+i*12+j*4)+node.translation[j]))
       const face=verts.filter(p=>Math.abs(p[axis]-at)<1e-6)
       const covers=(i,x)=>face.some(p=>p[i]<=x+1e-6)&&face.some(p=>p[i]>=x-1e-6)
       return face.length>=4 && covers(1-axis,.125+u) && covers(2,z+v)
     }),name+" "+side+" missing interaction surface")
   }
 }
 for(const mesh of collision.meshes){
    const acc=collision.accessors[mesh.primitives[0].attributes.POSITION]
    const offset=collision.bufferViews[acc.bufferView].byteOffset
    const x=bytes.readFloatLE(offset),y=bytes.readFloatLE(offset+4)
    const u=bytes.readFloatLE(offset+36),v=bytes.readFloatLE(offset+40)
    const clear=Math.abs(x*v-y*u)/Math.hypot(x-u,y-v)
    assert(Math.abs(clear-radius)<1e-6,name+" bore radius "+clear)
 }
 assert.equal(collision.buffers[0].uri,name+"_collision.bin")
 assert.equal(collision.buffers[0].byteLength,fs.statSync(geometry+"_collision.bin").size)
 assert.equal(def.BlockKind,kind.Guid)
 assert.equal(def.UIData.Name,kind.Name)
 assert(labels[def.UIData.Name] && labels[kind.Description])
 assert.equal(def.PlacerDefinition,read(p.join(assets,"SharedPlacement.partialdef")).Manipulator.Guid)
 const icon=p.join(blockdir,name+"_Icon.png")
 assert.equal(def.UIData.Icon,"{G}"+read(icon+".meta").AssetID)
 assert.equal(fs.readFileSync(icon).readUInt32BE(16),200)
 assert.equal(kind.BlockGroups[0].Value,group.Guid)
 assert.equal(group.Subcategories[0].Value,"60ccbebe-d1e2-4ff5-8c01-13b9c711a998")
 for(const side of ["Server","Client"]){
   const prefab=load(side),comp=load(side+"Composition")
   const changes=comp.Components.Changed
   const native=read(p.join(blockdir,name+"_"+side+"Composition.partialdef"))
   assert.equal(native.BaseDefinition,side==="Server"?"86c1fa1c-e6a0-44d8-bbdc-f5604202151c":"c3acaa37-17a9-4140-9ae9-746ac8be71c9")
   const keys=comp.Components.Keys
   const slots=changes.filter(c=>c.Value.Type==="VRage:Keen.VRage.Physics.Components.SharedMotionPhysicsConstraintComponent")
   assert.equal(slots.length,1,name+" "+side+" terrain constraint")
   assert.equal(slots[0].Kind,"Insert")
   assert.equal(slots[0].Index,keys.length-1)
   const builders=prefab._entity.ObjectBuilders
   assert.deepEqual(Object.keys(builders),["$DeltaEncoded","Keys","Changed","Removed"])
   assert.deepEqual(builders.Keys,keys,name+" "+side+" prefab and component keys must match")
   assert.deepEqual(builders.Removed,[])
   assert.deepEqual(builders.Changed,[{Kind:"Insert",Index:slots[0].Index,Value:null}],name+" "+side+" terrain constraint builder")
   assert.equal(new Set(keys).size,keys.length)
   for(const key of ["a5c6ffb9-0fd1-446f-9cca-55be35350dbc","2f0bdcd9-210a-466c-b820-f92b542a205d"]){
     assert(keys.includes(key) && !comp.Components.Removed.includes(key),name+" conveyor")
   }
   const connector=changes.find(change=>keys[change.Index]==="7cc3fa45-bb6b-4257-ac47-39c67aad958d")
   if(walk)assert.equal(connector.Value.Definition,joint.Manipulator.Guid)
   else assert.equal(connector,undefined,"compact docks inherit the standard connector")
   assert.equal(prefab._entity.Definition,comp.Guid)
   assert(changes.some(change=>change.Value.Definition===def.Guid && comp.Components.Keys[change.Index]))
   assert(changes.some(change=>change.Value.Definition===model.Guid && comp.Components.Keys[change.Index]))
   if(side==="Server")assert.equal(bind.ServerComposite,comp.Guid)
   else assert.equal(bind.ClientPrefab,prefab.Guid)
 }
 for(const file of [p.join(root,"models/blocks",area,name+".blend"),p.join(root,"models/inspection",name+".hli")])assert(fs.statSync(file).size>1024)
 console.log("PASS",name,"menu, block, binding, geometry, connector, ports")
}

// The SDK exporter removes these exact triangles from a telescoping model before
// attaching the fixed model's iris tracks.
function triangles(name,irisOnly){
 const bytes=require("node:zlib").gunzipSync(fs.readFileSync(p.join(root,"models/inspection",name+".hli")))
 assert.equal(bytes.toString("ascii",0,4),"HLI2")
 const frames=bytes.readInt32LE(4),count=bytes.readInt32LE(8)
 let offset=12
 const faces=new Set()
 const stages=new Map()
 let yellow=0
 for(let i=0;i<count;i++){
   offset+=frames*28
   const iris=Math.abs(bytes.readFloatLE(offset-8))>.01
   if(iris && name==="WalkthroughFixed"){
     // The fixed dock shares the telescoping head's 575 mm shutter shift.
     for(let frame=1;frame<=frames;frame++)
       assert(Math.abs(bytes.readFloatLE(offset-frame*28+8))<1e-6,"walk-through blade moved axially")
   }
   const travel=Math.round(bytes.readFloatLE(offset-20)*1000)
   const n=bytes.readInt32LE(offset)
   offset+=4
   for(let j=0;j<n;j++,offset+=40){
     assert(bytes[offset+39]<4,"Unexpected dock body material")
     if(bytes[offset+39]===3){
       yellow++
       assert.equal(travel,name.endsWith("Telescoping")?2000:0,"Yellow must follow the mating head")
       assert(!iris)
     }
     if(iris && name==="WalkthroughFixed"){
       for(const k of [8,20,32]){
         const recess=-bytes.readFloatLE(offset+k)-.575
         assert(recess>=.013899 && recess<=.075001,"walk-through blade outside face recess")
       }
     }
     if(travel>0){
       const bounds=stages.get(travel)??[Infinity,-Infinity]
       for(const k of [8,20,32]){
         const z=bytes.readFloatLE(offset+k)
         bounds[0]=Math.min(bounds[0],z)
         bounds[1]=Math.max(bounds[1],z)
       }
       stages.set(travel,bounds)
     }
     if(!irisOnly || iris)faces.add(bytes.toString("hex",offset,offset+36)+bytes[offset+39])
   }
 }
 assert(yellow>=512,name+" missing connector yellow")
 if(name.endsWith("Telescoping")){
   // Match the five Sleeve.Build collision sections, including the 1 mm face trim.
   assert.deepEqual([...stages.keys()].sort((a,b)=>a-b),[400,800,1200,1600,2000])
   for(let i=0;i<5;i++){
     const [back,front]=stages.get(400*(i+1))
     const lip=i===4?0:name.startsWith("Walk")?.092-.023*i:.198-.021*i
     assert(Math.abs(back+.769-.024*i)<.0001 && Math.abs(front+lip)<.0011,name+" sleeve "+i)
   }
 }
 assert.equal(offset,bytes.length)
 return faces
}
for(const family of ["Compact","Walkthrough"]){
 const shutters=triangles(family+"Fixed",true),arm=triangles(family+"Telescoping",false)
 assert(shutters.size>0)
 for(const tri of shutters)assert(arm.has(tri),family+" missing shutter face")
 console.log("PASS",family,shutters.size,"matching shutter faces")
}
// Every baked part referenced by the plugin must resolve to an SDK asset
// with the right blade index and travel. Both variants share one iris.
const manifest=fs.readFileSync(p.join(root,"Plugin/Game/DockAssets.cs"),"utf8")
const expectedParts=[],expectedShells=[]
for(const family of ["Compact","Walkthrough"]){
 for(const variant of ["Fixed","Telescoping"]){
   const key=family+variant
   function part(owner,name,travel,index){
     const path=p.join(assets,owner,"Geometry/Motion",name)
     const model=read(path+".model")
     const id=read(path+".model.meta").AssetID
     assert.equal(model.CollisionShapesAsset.AssetReference,null)
     assert.equal(model.GeometryAssets[0].AssetReference,"{G}"+read(path+".fbx.meta").AssetID)
     assert(model.GeometryAssets[0].UsedMaterials.every(x=>!x.startsWith("Service_")))
     assert(fs.statSync(path+".fbx").size>1024)
     expectedParts.push([id,travel,index])
   }
   const shells=["Stage0","Closed"]
   if(variant==="Telescoping"){
     shells.push("TravelOpen","TravelClosed","Extended","ExtendedClosed")
     for(let mm=400;mm<=2000;mm+=400)part(key,key+"Stage"+mm,mm,-1)
   }
   for(const shell of shells){
     const path=p.join(assets,key,"Geometry/Motion",key+shell)
     const model=read(path+".model")
     assert.equal(model.CollisionShapesAsset.AssetReference,null)
     assert.equal(model.GeometryAssets[0].AssetReference,"{G}"+read(path+".fbx.meta").AssetID)
     const fbx=fs.readFileSync(path+".fbx","latin1")
     const sections=[...fbx.matchAll(/sectionS[\s\S]{0,42}?(SmallConveyor_[A-Za-z]+_01|HaxIris)/g)].map(m=>m[1])
     for(const side of ["Top","Bottom","Left","Right"])assert.equal(sections.includes("SmallConveyor_"+side+"_01"),shell!=="Closed",path)
     assert.equal(sections.includes("HaxIris"),shell!=="Stage0",path)
     expectedShells.push(read(path+".model.meta").AssetID)
   }
   for(let i=0;i<(family==="Compact"?20:48);i++)part(family+"Fixed",family+"Leaf"+i,0,i)
 }
}
const parts=[...manifest.matchAll(/new\(new Guid\("([a-f0-9-]+)"\),(\d+),(-?\d+)\)/g)]
assert.deepEqual(parts.map(([,id,travel,index])=>[id,+travel,+index]),expectedParts)
const shells=[...manifest.split("Shell[] Shells")[1].matchAll(/new Guid\("([a-f0-9-]+)"\)/g)].map(m=>m[1])
assert.deepEqual(shells,expectedShells)
assert.equal(new Set([...expectedParts.map(p=>p[0]),...shells]).size,94)
console.log("PASS 78 moving models, 4 independent shutters and 12 assemblies with native ports")

