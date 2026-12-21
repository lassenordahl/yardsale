// The forest's five forms as trees.mjs builds them (treeForms, then detailLevels at 29, or 19 for the pine), for the
// C# port to match. Writes goldens/trees.json (counts and the far level's vertex map per form and level) and
// goldens/trees.bin: per form, near then far, the float32 position, normal and paint arrays and the uint32 index,
// back to back in the order trees.json lists them.
import {writeFileSync} from 'node:fs'
import {treeForms} from '../web/src/mountain/trees.mjs'
const T=await import(new URL('../web/node_modules/three/build/three.module.js',import.meta.url))

// trees.mjs detailLevels is not exported; this is a verbatim copy, checked below against plantBatches's batches.
function detailLevels(full,resolution){
 const {position,paint,normal}=full.attributes
 const buckets=new Map(),ids=[]
 const points=[],colors=[],normals=[],indices=[]
 for(let i=0;i<position.count;i++){
  const v=new T.Vector3().fromBufferAttribute(position,i)
  const key=full.userData.cluster?.[i] ?? [paint.getX(i),...v.toArray().map(x=>Math.round(x*resolution))].join(':')
  if(!buckets.has(key))buckets.set(key,{id:buckets.size,sum:new T.Vector3(),wash:new T.Vector3(),n:new T.Vector3(),count:0})
  const b=buckets.get(key)
  ids.push(b.id)
  b.count++
  b.sum.add(v)
  b.wash.add(new T.Vector3().fromBufferAttribute(paint,i))
  b.n.add(new T.Vector3().fromBufferAttribute(normal,i))
 }
 for(const b of buckets.values()){
  points.push(...b.sum.divideScalar(b.count).toArray())
  colors.push(...b.wash.divideScalar(b.count).toArray())
  if(b.n.lengthSq()<1e-10)b.n.set(0,1,0)
  normals.push(...b.n.normalize().toArray())
 }
 delete full.userData.cluster
 const index=full.index.array
 for(let i=0;i<index.length;i+=3){
  const a=ids[index[i]],b=ids[index[i+1]],c=ids[index[i+2]]
  if(a!==b&&a!==c&&b!==c)indices.push(a,b,c)
 }
 const far=new T.BufferGeometry()
 for(const [name,data] of Object.entries({position:points,normal:normals,paint:colors})){
  const attr=new T.Float32BufferAttribute(data,3)
  far.setAttribute(name,attr)
 }
 far.setIndex(indices)
 return [full,far,ids]
}

// Check the copy against the real thing: plantBatches builds the same meshes.
const added=[]
const scene={add:(...m)=>added.push(...m)}
const {plantBatches}=await import('../web/src/mountain/trees.mjs')
plantBatches(scene,new Map(),1)

const meta={forms:[]},chunks=[]
for(const [form,generate] of Object.entries(treeForms)){
 const [near,far,ids]=detailLevels(generate(),form==='pine'?19:29)
 const entry={form,levels:[]}
 for(const [level,g] of [['near',near],['far',far]]){
  const real=added.find(m=>m.name===`forest/${form}/${level}`).geometry
  for(const name of ['position','normal','paint']){
   const a=g.attributes[name].array,b=real.attributes[name].array
   if(a.length!==b.length||a.some((x,i)=>x!==b[i]))throw new Error(`${form} ${level} ${name} differs from plantBatches`)
  }
  entry.levels.push({level,vertices:g.attributes.position.count,indices:g.index.count})
  for(const name of ['position','normal','paint'])chunks.push(Buffer.from(new Float32Array(g.attributes[name].array).buffer))
  chunks.push(Buffer.from(new Uint32Array(g.index.array).buffer))
 }
 chunks.push(Buffer.from(new Uint32Array(ids).buffer))
 meta.forms.push(entry)
}
const out=new URL('../goldens/',import.meta.url)
writeFileSync(new URL('trees.json',out),JSON.stringify(meta,null,1)+'\n')
writeFileSync(new URL('trees.bin',out),Buffer.concat(chunks))
console.log(meta.forms.map(f=>f.form+' '+f.levels.map(l=>`${l.level} ${l.vertices}v ${l.indices/3}t`).join(', ')).join('\n'))
