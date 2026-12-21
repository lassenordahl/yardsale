// The world as world.mjs prepareWorld builds it, for the C# port to match, seeds 178 and 42.
// Writes goldens/world-<seed>.json: a SHA-256 of the core mesh's positions and snow after every stage of the
// pipeline (so a mismatch points at the stage), the same for the groom attribute, and every placement.
// The stages are a mirror of prepareWorld; the script checks the mirror ends where prepareWorld itself does.
import {readFileSync,writeFileSync} from 'node:fs'
import {createHash} from 'node:crypto'
import {regenerate} from '../web/src/mountain/terrain.mjs'
import {unpack} from '../web/src/mountain/core.mjs'
import {prepareWorld,sampler} from '../web/src/mountain/world.mjs'
import {winter} from '../web/src/mountain/winter.mjs'
import {forestSites,guardSites,liftPlan} from '../web/src/mountain/placements.mjs'
import {seedRuns} from '../web/src/mountain/seed-runs.mjs'
import {lowerRuns} from '../web/src/mountain/lower-runs.mjs'
import {seedCabins} from '../web/src/mountain/seed-cabins.mjs'
import {plantCore} from '../web/src/mountain/trees.mjs'
import {incise,inIce} from '../web/src/mountain/chute.mjs'
import {gradeCatwalks} from '../web/src/mountain/catwalks.mjs'
import {shapeMoguls} from '../web/src/mountain/moguls.mjs'
import {gradeRuns,planRuns,onRun} from '../web/src/mountain/groom.mjs'
import {shapeWindLip} from '../web/src/mountain/wind-lip.mjs'
import {settle} from '../web/src/mountain/benches.mjs'
import {fitSupports,extraRoutes} from '../web/src/mountain/lifts.mjs'
import {originalGuards} from '../web/src/mountain/guard.mjs'
import {pondSites,shapePonds,pondField} from '../web/src/mountain/ponds.mjs'
import {planPark,buildPark,joinParks} from '../web/src/mountain/park.mjs'
import {cliffSites,shapeCliffs,onCliff} from '../web/src/mountain/cliffs.mjs'

const read=file=>readFileSync(new URL('../web/static/tools/ski/'+file,import.meta.url))
const load=file=>JSON.parse(read(file))
const sha=a=>createHash('sha256').update(Buffer.from(a.buffer,a.byteOffset,a.byteLength)).digest('hex')
const strip=(key,value)=>{
  if(typeof value==='function')return undefined
  if(value&&(value.isObject3D||value.isBufferGeometry||value.isTexture||value.isMaterial))return undefined
  if(typeof value==='number'&&!Number.isFinite(value))return String(value)
  return value
}
// A run as data: its id, length, survey points and the frame at every quarter unit.
const runData=run=>run&&({id:run.id,length:run.length,width:run.width,points:run.points,
  at:Array.from({length:Math.floor(run.length/.25)+1},(_,i)=>run.at(i*.25))})

function geometryFor(seed){
  const core=read('winter.bin')
  if(seed!==178)regenerate(core.buffer,seed)
  return unpack(core.buffer).geometry
}

async function mirror(seed){
  const g=geometryFor(seed),stages=[]
  const stage=name=>stages.push({name,position:sha(g.attributes.position.array),snow:sha(g.attributes.snow.array),
    groom:g.attributes.groom?sha(g.attributes.groom.array):null})
  // --- world.mjs prepareWorld, line for line ---
  const h=sampler(g)
  const original=seed===178
  const sites=winter(seed).sites
  const site=id=>sites.find(p=>p.id===id)
  const lip=site(11)
  const chute=original?undefined:{...site(3),floor:h(site(3).x,site(3).z)-.18}
  shapeWindLip(g,h,original?undefined:lip); stage('windLip')
  const {routes,blocked}=original?{routes:load('routes.json'),blocked:()=>false}:liftPlan(h,seed,lip,chute)
  settle(g,h,routes); stage('settle')
  const huts=original?load('huts.json'):null
  const surveyed=original?planRuns():seedRuns(h,seed,blocked)
  const keepClear=[...(huts??[]),...(original?originalGuards:[]),[lip.x,lip.z],[site(3).x,site(3).z]]
  const sunk=site(2)
  const added=extraRoutes(h,seed,(x,z,pad)=>blocked(x,z,pad)||onRun(surveyed,x,z,pad+.3)||inIce(x,z,chute)||
    keepClear.some(([u,v])=>Math.hypot(x-u,z-v)<1.4+pad)||(sunk&&Math.hypot(x-sunk.x,z-sunk.z)<4.6+pad)||Math.hypot(x-lip.x,z-lip.z)<5,routes)
  settle(g,h,added); stage('settleAdded')
  for(const route of added)for(const p of route)p.y=h(p.x,p.z)
  routes.push(...added)
  const nearLift=(x,z,pad=0)=>routes.some(line=>{
    const a=line[0],b=line.at(-1),dx=b.x-a.x,dz=b.z-a.z
    const t=Math.max(0,Math.min(1,((x-a.x)*dx+(z-a.z)*dz)/(dx*dx+dz*dz)))
    return Math.hypot(x-a.x-t*dx,z-a.z-t*dz)<pad+.3
  })
  const keepOut=[...(huts??[]),...(original?originalGuards:[]),[lip.x,lip.z],[site(3).x,site(3).z]]
  const powder=site(2)
  const cliffs=cliffSites(h,seed,(x,z,pad)=>blocked(x,z,pad)||onRun(surveyed,x,z,pad+.6)||nearLift(x,z,pad+.4)||inIce(x,z,chute)||
    keepOut.some(([u,v])=>Math.hypot(x-u,z-v)<1.6+pad)||(powder&&Math.hypot(x-powder.x,z-powder.z)<4.6+pad)||Math.hypot(x-lip.x,z-lip.z)<5)
  shapeCliffs(g,cliffs); stage('cliffs')
  const cliffy=(x,z,pad=0)=>onCliff(cliffs,x,z,pad)
  const baseRuns=lowerRuns(h,surveyed,(x,z,pad)=>blocked(x,z,pad)||cliffy(x,z,pad+.3)||nearLift(x,z,pad+.3)||inIce(x,z,chute)||
    keepOut.some(([u,v])=>Math.hypot(x-u,z-v)<1.1+pad)||(powder&&Math.hypot(x-powder.x,z-powder.z)<4.6+pad)||z<-27.5)
  const parkRuns=[]
  for(let k=0;k<4;k++){
    const run=planPark(h,seed,(x,z,pad)=>blocked(x,z,pad)||cliffy(x,z,pad)||onRun(baseRuns,x,z,pad)||nearLift(x,z,pad)||
      (powder&&Math.hypot(x-powder.x,z-powder.z)<4+pad)||onRun(parkRuns,x,z,pad+6),keepOut,k?26.5:20.5)
    if(!run)break
    parkRuns.push(run)
  }
  const runs=gradeRuns(g,h,[...baseRuns,...parkRuns]); stage('gradeRuns')
  const links=gradeCatwalks(g,h,runs); stage('catwalks')
  const managed=runs.concat(links)
  const excluded=(x,z,pad)=>onRun(managed,x,z,pad)
  const ponds=pondField(pondSites(h,seed,(x,z,pad)=>blocked(x,z,pad)||cliffy(x,z,pad)||excluded(x,z,pad)||nearLift(x,z,pad),keepOut))
  shapePonds(g,ponds.sites); stage('ponds')
  const {mesh,surface:carved}=incise(g,h,chute)
  const meshStage=name=>stages.push({name,position:sha(mesh.attributes.position.array),snow:sha(mesh.attributes.snow.array),
    groom:mesh.attributes.groom?sha(mesh.attributes.groom.array):null})
  meshStage('chute')
  const bare=shapeMoguls(mesh,runs,carved); meshStage('moguls')
  const lakeLevel=(x,z)=>ponds.cap(bare(x,z),x,z)
  const park=joinParks(parkRuns.map(run=>buildPark(run,lakeLevel)))
  const surface=park?(x,z)=>park.cap(lakeLevel(x,z),x,z):lakeLevel
  for(const route of routes)for(const p of route)p.y=surface(p.x,p.z)
  fitSupports(original?added:routes,surface)
  return {stages,surface,routes,surveyed,baseRuns,parkRuns,cliffs,ponds,mesh}
}

for(const seed of [178,42]){
  const m=await mirror(seed)
  const g=geometryFor(seed)
  const w=await prepareWorld(g,seed,load)
  const finalPosition=sha(w.mesh.attributes.position.array)
  if(finalPosition!==m.stages.at(-1).position)throw Error(`seed ${seed}: the mirror ends at a different mesh than prepareWorld`)
  // The ground every later stage stands on, sampled on a grid off the lattice.
  const surface=[],bare=[]
  for(let j=0;j<81;j++)for(let i=0;i<81;i++){
    const x=-29+i*.725+.0113*j,z=-29+j*.725-.0067*i
    surface.push([x,z,w.surface(x,z),w.h(x,z)])
  }
  const out={
    seed,stages:m.stages,
    final:{position:finalPosition,snow:sha(w.mesh.attributes.snow.array),groom:sha(w.mesh.attributes.groom.array)},
    surface,
    routes:w.routes,
    surveyed:m.surveyed.map(runData),
    baseRuns:m.baseRuns.map(runData),
    parkRuns:m.parkRuns.map(runData),
    runs:w.runs.map(runData),
    links:w.links.map(runData),
    cliffs:w.cliffs,
    ponds:w.resort.ponds.sites,
    cabins:w.cabins,
    guards:w.guards,
    ramps:w.ramps,
    trees:{count:w.trees.length,list:w.trees},
    moguls:w.mesh.userData.moguls??null,
    landmarks:w.landmarks,
    gates:w.courses.map(c=>c.userData.gates),
    lamps:w.resort.lamps,
    chute:w.chute??null,
  }
  writeFileSync(new URL(`../goldens/world-${seed}.json`,import.meta.url),JSON.stringify(out,strip)+'\n')
  console.log(`seed ${seed}: ${m.stages.length} stages, ${w.runs.length} runs, ${w.links.length} links, ${w.trees.length} trees, `+
    `${w.ramps.length} ramps, ${w.cliffs.length} cliffs, ${w.resort.ponds.sites.length} ponds, ${w.cabins.length} cabins`)
}
