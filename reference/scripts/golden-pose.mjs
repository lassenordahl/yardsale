// The skier's body for the C# port: the pose library (poses.json run through buildLibrary), a trace of the
// animator, and the ski meshes.
//   goldens/pose-library.json  every library key: its 14 local rotations and stance correction ([x, y, z, w]),
//                              and its joints in the stance frame. The game loads this (the library build is a
//                              one-off: positions to rotations, feet settled, skis planted).
//   goldens/pose-animator.json scripted rider states run through createAnimator.update for each style: the joints.
//   goldens/ski-meshes.json    skiGeometry for each ski (positions, normals, indices, bounding box).
import {readFileSync,writeFileSync} from 'node:fs'
import {buildLibrary} from '../web/src/skier/pose/library.mjs'
import {LOCALS,JOINTS} from '../web/src/skier/pose/skeleton.mjs'
import {createAnimator} from '../web/src/skier/ride/animate.mjs'
import {SKIS,SKI_IDS} from '../web/src/skier/ride/skis.mjs'
import {PRESETS} from '../web/src/skier/ski/presets.mjs'
import {meshData} from '../web/src/skier/ski/mesh.mjs'

const data=JSON.parse(readFileSync(new URL('../web/static/tools/ski/poses/poses.json',import.meta.url)))
const library=buildLibrary(data)
const q=r=>[r.x,r.y,r.z,r.w]
const poses={}
for(const key of library.keys){
  const p=library.poses[key]
  poses[key]={local:Object.fromEntries(LOCALS.map(n=>[n,q(p.local[n])])),stance:q(p.stance),joints:p.joints}
}
const out=new URL('../goldens/',import.meta.url)
writeFileSync(new URL('pose-library.json',out),JSON.stringify({locals:LOCALS,joints:JOINTS,poses}))

// A scripted run of rider states: straight, linked turns, a slide, skating, poling, a tuck, a crouch and pop, air
// with a spin, a landing, a backseat recovery, and a gate cue. Feet on a gently rolling snow.
function state(t){
  const s={grounded:true,speed:8,edge:0,turnSign:1,sink:0.05,slide:0,skid:0,beta:0,pushing:0,skatePhase:0,poling:0,tuck:0,
    crouchTime:0,landT:5,stumble:0,backseat:0,spinRate:0,airTime:0,load:1}
  if(t<2){s.speed=2+3*t}
  else if(t<6){s.edge=0.7*Math.sin((t-2)*Math.PI);s.load=1+0.6*Math.abs(s.edge)}
  else if(t<7){s.slide=0.8;s.skid=0.6;s.beta=0.5;s.edge=0.3}
  else if(t<8.5){s.speed=1.5;s.pushing=1;s.skatePhase=(t-7)*6}
  else if(t<9){s.speed=1;s.poling=1}
  else if(t<10){s.tuck=1;s.speed=15}
  else if(t<10.5){s.tuck=0.8;s.crouchTime=t-10}
  else if(t<11.5){s.grounded=false;s.airTime=t-10.5;s.spinRate=3}
  else if(t<12.2){s.landT=t-11.5;s.load=1.8}
  else if(t<13){s.backseat=0.5*Math.sin((t-12.2)*4);s.stumble=0.3}
  else {s.edge=-0.5;s.sink=0.3}
  return s
}
const cueAt=t=>t>=13.5&&t<14.5?{w:Math.min(1,(t-13.5)*3),punch:Math.max(0,(t-14)*4),right:true,kind:t<14?'slalom':'gs',how:'block'}:null
const footLift=t=>(side,a)=>0.04*Math.sin(3*a.z+(side==='l'?0.5:0)+t)
const trace={}
for(const style of ['race','allMountain','powder']){
  const anim=createAnimator(library)
  const rows=[]
  const dt=1/60
  for(let i=0;i<900;i++){
    const t=i*dt
    const s=state(t)
    const up=[0.1*Math.sin(t),Math.cos(0.1*Math.sin(t)),-0.25]
    const {J,drop}=anim.update(s,style,dt,s.grounded?footLift(t):null,up,cueAt(t))
    if(i%5===0)rows.push({i,drop,J:Object.fromEntries(JOINTS.map(k=>[k,J[k].toArray()]))})
  }
  trace[style]=rows
}
writeFileSync(new URL('pose-animator.json',out),JSON.stringify({dt:1/60,trace}))

const skis={}
for(const id of SKI_IDS){
  const m=meshData(PRESETS[SKIS[id].preset])
  let min=[Infinity,Infinity,Infinity],max=[-Infinity,-Infinity,-Infinity]
  for(let i=0;i<m.positions.length;i+=3)for(let k=0;k<3;k++){min[k]=Math.min(min[k],m.positions[i+k]);max[k]=Math.max(max[k],m.positions[i+k])}
  skis[id]={preset:SKIS[id].preset,positions:Array.from(m.positions),normals:Array.from(m.normals),indices:Array.from(m.indices),min,max}
}
writeFileSync(new URL('ski-meshes.json',out),JSON.stringify(skis))
console.log(`pose library ${library.keys.length} keys; animator ${Object.keys(trace).length} styles; skis ${SKI_IDS.join(', ')}`)
