// What world.mjs build() hands the ground shader, for seed 178: the axis pieces behind coreIndex, the two sun cameras
// of bake(), the padded cover grid (apronCover → coverTexture), the horizon march's padded heights, the race dye's
// per-course constants (racePaint), the catwalk turn arcs (turnArcs), the gate shadows, the tree contacts and the
// windrow texture. Writes goldens/ground-178.json; arrays as SHA-256 of their bytes.
import {readFileSync,writeFileSync} from 'node:fs'
import {createHash} from 'node:crypto'
import * as T from '../web/node_modules/three/build/three.module.js'
import {unpack,apronCover,coverTexture,axisIndex,gridSize} from '../web/src/mountain/core.mjs'
import {prepareWorld} from '../web/src/mountain/world.mjs'
import {winter} from '../web/src/mountain/winter.mjs'
import {racePaint,gateShadows} from '../web/src/mountain/race.mjs'
import {turnArcs} from '../web/src/mountain/catwalks.mjs'
import {contacts} from '../web/src/mountain/trees.mjs'
import {buildBerms,bermTexture} from '../web/src/mountain/berms.mjs'
import {deckAt} from '../web/src/mountain/ramps.mjs'
import {onRun} from '../web/src/mountain/groom.mjs'

const read=file=>readFileSync(new URL('../web/static/tools/ski/'+file,import.meta.url))
const load=file=>JSON.parse(read(file))
const sha=a=>createHash('sha256').update(Buffer.from(a.buffer,a.byteOffset,a.byteLength)).digest('hex')
const numbers=s=>[...s.matchAll(/-?\d+\.\d+|-?\d+/g)].map(m=>Number(m[0]))

const seed=178
const g=unpack(read('winter.bin').buffer).geometry
const w=await prepareWorld(g,seed,load)
const {mesh,runs,links,surface,trees,courses,ramps}=w
const H=winter(seed)
const axis=Float32Array.from({length:gridSize},(_,i)=>mesh.attributes.position.getX(i))

// bake(r, scene, size, width, slope): the orthographic sun camera.
const view=(width,slope)=>{
  const cam=new T.OrthographicCamera(-width,width,width,-width,.1,150)
  cam.position.set(.9,slope,-.44).normalize().multiplyScalar(74)
  cam.lookAt(0,0,0)
  cam.updateMatrixWorld()
  const m=cam.projectionMatrix.clone().multiply(cam.matrixWorldInverse)
  return m.clone().transpose().elements // row-major
}

// core.mjs axisIndex, as data: the GLSL it writes, read back.
const pieces=[]
for(let i=1;i<axis.length;i++){
  const d=axis[i]-axis[i-1]
  if(!pieces.length||Math.abs(d-pieces.at(-1).d)>1e-4)pieces.push({i:i-1,x:axis[i-1],d})
}
const indexSamples=[-31,-30.5,-26.44,-20,-15.47,0,.123,15.56,20,26.53,29.6,31].map(x=>{
  for(let k=1;k<pieces.length;k++)if(x<pieces[k].x)return [x,pieces[k-1].i+(x-pieces[k-1].x)/pieces[k-1].d]
  const p=pieces.at(-1)
  return [x,p.i+(x-p.x)/p.d]
})

const cover=apronCover(mesh.attributes.snow.array,axis,axis,(x,z)=>H.layers(x,z).depth)
const coverBytes=coverTexture(cover.grid,cover.w,cover.h).image.data

// horizonShadow's height texture.
const n=axis.length,hw=n+2
const X=i=>i<0?2*axis[0]-axis[1]:i>=n?2*axis[n-1]-axis[n-2]:axis[i]
const heights=new Float32Array(hw*hw),pos=mesh.attributes.position
for(let j=-1;j<=n;j++)for(let i=-1;i<=n;i++)
  heights[(j+1)*hw+i+1]=i>=0&&j>=0&&i<n&&j<n?pos.getY(j*n+i):(({bed,depth})=>bed+depth)(H.layers(X(i),X(j)))

// racePaint: `if(abs(track.w-ID.)<.01){course=vec3(END,FIRST,SECOND);swing=S;ladder=L;rhythm=R;}` per course.
const race=[...racePaint(runs,surface).matchAll(/if\(abs\(track\.w-(\d+)\.\)<\.01\)\{course=vec3\(([^)]*)\);swing=([^;]*);ladder=([^;]*);rhythm=([^;]*);\}/g)]
  .map(m=>({id:Number(m[1]),course:m[2].split(',').map(Number),swing:Number(m[3]),ladder:Number(m[4]),rhythm:Number(m[5])}))

// turnArcs: each block's centre, radius, axis, turn and sweep, read back from its GLSL.
const arcs=[...turnArcs(links,runs).matchAll(/\{\s*vec2 d=q-vec2\(([^;]*)\);\s*float ang=atan\(([^;]*)\);\s*float u=length\(d\)-([^;]*);\s*float w=([^;]*);/g)]
  .map(m=>({centre:numbers(m[1]),ang:numbers(m[2]),radius:numbers(m[3])[0],w:numbers(m[4])}))

const gates=gateShadows(courses)
const roots=contacts(trees)

const cut=runs.filter(run=>run.id!==2)
const onDeck=(x,z)=>ramps.some(site=>{const d=deckAt(site,x,z,0);return d&&(d.lane>.02||d.blend>.02)})
const berms=buildBerms(cut,surface,(x,z,run)=>!onDeck(x,z)&&!onRun(runs.concat(links).filter(r=>r!==run),x,z,.05))
const windrow=bermTexture(berms)

const out={
  seed,
  pieces,indexSamples,
  structureView:view(13,2.2),reliefView:view(28,.81),
  cover:{w:cover.w,h:cover.h,grid:sha(cover.grid),bytes:sha(coverBytes)},
  heights:{w:hw,sha:sha(heights),corner:[heights[0],heights[hw+1],heights[hw*hw-1]]},
  race,arcs,
  gates:{w:gates.texture.image.width,h:gates.texture.image.height,frame:gates.frame.toArray(),sha:sha(gates.texture.image.data)},
  roots:{sha:sha(roots.image.data)},
  berms:{nx:windrow.texture.image.width,nz:windrow.texture.image.height,frame:windrow.frame.toArray(),info:windrow.info.toArray(),sha:sha(windrow.texture.image.data)},
}
writeFileSync(new URL(`../goldens/ground-${seed}.json`,import.meta.url),JSON.stringify(out)+'\n')
console.log(`ground-${seed}: ${pieces.length} axis pieces, ${race.length} courses, ${arcs.length} turn arcs, gates ${out.gates.w}x${out.gates.h}, berms ${out.berms.nx}x${out.berms.nz}`)
