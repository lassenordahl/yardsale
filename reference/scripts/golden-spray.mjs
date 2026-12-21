// Snow in the air and the light through a day, for the C# port (Ski.Sim.Look) to match.
// Writes goldens/spray.json:
//   lights  lights.mjs lightAt and hourName every 1/8 hour from -1 to 25
//   kinds   spray.mjs createSpray fed skier.mjs's looks (BURST, CHIPS, PLUME, EDGE, CLOUD) and stepped
//   ride    skier.mjs's "snow in the air" block (cut out of skier.mjs at run time, so this is the web's own code)
//           run over scripted rider states: a carve, a skid stop, ice, a powder turn, rock
// Math.random is replaced by a seeded LCG (the C# SprayRandom), so every puff is the same puff in both.
import {readFileSync,writeFileSync} from 'node:fs'
import {lightAt,hourName} from '../web/src/mountain/lights.mjs'
import {createSpray} from '../web/src/mountain/spray.mjs'
import {clamp,lerp} from '../web/src/skier/physics/body/math.mjs'

const M=.075
let seed=1
let draws=0
const imul=Math.imul
Math.random=()=>{draws++;seed=(imul(seed,1664525)+1013904223)>>>0;return seed/4294967296}
const reseed=s=>{seed=s>>>0;draws=0}

const lights=[]
for(let h=-1;h<=25;h+=.125){const {tint,lamps}=lightAt(h);lights.push({h,r:tint[0],g:tint[1],b:tint[2],lamps,name:hourName(h)})}

// skier.mjs, as text: the looks and the block that throws snow from the skis.
const src=readFileSync(new URL('../web/src/mountain/skier.mjs',import.meta.url),'utf8')
const cut=(from,to)=>{const a=src.indexOf(from),b=src.indexOf(to,a);if(a<0||b<0)throw Error('skier.mjs moved: '+from);return src.slice(a,b)}
const looks=cut('  const EDGE = {','  // --- State ---')
const block=cut('    emitDebt = Math.min(3, emitDebt + dt * 60);','    snowfield.flush(renderer);\n  }\n\n  function stampRagdoll')
const make=new Function('M','clamp','lerp','spray','shade',`
 function emitSpray(x, y, z, vx, vy, vz, count, spread = 3.4, grey = 1, look = {}) {
   spray.emit(x, y, z, vx, vy, vz, count, { spread, grey, ...look });
 }
 ${looks}
 let emitDebt = 0;
 return {
  looks: { EDGE, PLUME, CLOUD, BURST, CHIPS },
  emitSpray,
  ride(s, slip, out, prevSki, wp, surfaceY, dt) {
   ${block}
  },
  debt: () => emitDebt,
 };`)

const dump=pool=>{
 const g=pool.points.geometry.attributes
 return {pos:Array.from(g.position.array),info:Array.from(g.info.array),tint:Array.from(g.tint.array),live:pool.count()}
}

// A scripted set of throws of each kind, stepped at uneven frames.
const kinds=(()=>{
 const spray=createSpray({metre:M,max:400})
 const host=make(M,clamp,lerp,spray,createSpray({metre:M,max:16}))
 reseed(178) // after the pools: three draws from Math.random for every object's uuid
 const {EDGE,PLUME,CLOUD,BURST,CHIPS}=host.looks
 const frames=[]
 for(let f=0;f<64;f++){
  const dt=[1/60,1/45,1/120,1/30][f%4]
  if(f===0)host.emitSpray(1,2,3,.4,.1,-.2,30,4.5,1,BURST)
  if(f===5)host.emitSpray(1.2,2,3.1,.3,.105,-.1,40,6,.34,CHIPS)
  if(f===10)host.emitSpray(.9,2.1,2.9,.2,.045,-.15,12,2.4,1,PLUME)
  if(f===12)host.emitSpray(.95,2.05,2.95,.25,.045,-.1,6,2.4,1,EDGE)
  if(f===20)host.emitSpray(1,2,3,.1,.045,-.05,10,3,1,CLOUD)
  if(f===40)host.emitSpray(1,2,3,.2,.1,.2,50,7)
  spray.step(dt)
  frames.push(spray.count())
 }
 return {...dump(spray),frames,draws}
})()

// The ride block over a few seconds of each kind of skiing.
const surfaceY=(x,z)=>.3*Math.sin(x*.7)+.2*Math.cos(z*1.3)-.05*x
const scenarios=[
 {name:'carve',slip:.08,out:1,s:{speed:14,edge:.9,load:1.6,sink:.01,skid:.05,slide:0,yaw:.4,snow:{depth:.02,firm:1,ice:0,rock:0}}},
 {name:'carve-hard',slip:.1,out:-1,s:{speed:16,edge:1,load:2.2,sink:.012,skid:.02,slide:0,yaw:-.3,snow:{depth:.06,firm:.9,ice:0,rock:0}}},
 {name:'skid',slip:.7,out:-1,s:{speed:8,edge:.4,load:1.2,sink:.02,skid:.6,slide:.8,yaw:1.1,snow:{depth:.03,firm:1,ice:0,rock:0}}},
 {name:'ice',slip:.4,out:1,s:{speed:10,edge:.7,load:1,sink:0,skid:.3,slide:.2,yaw:.2,snow:{depth:0,firm:1,ice:1,rock:0}}},
 {name:'powder',slip:.3,out:1,s:{speed:9,edge:.6,load:1.3,sink:.3,skid:.2,slide:.1,yaw:-.6,snow:{depth:.6,firm:.2,ice:0,rock:0}}},
 {name:'rock',slip:.1,out:1,s:{speed:5,edge:.2,load:1,sink:0,skid:.1,slide:0,yaw:.1,snow:{depth:0,firm:1,ice:0,rock:1}}},
]
const ride=scenarios.map((sc,k)=>{
 const spray=createSpray({metre:M,max:1200}),shade=createSpray({metre:M,max:400,order:2})
 const host=make(M,clamp,lerp,spray,shade)
 reseed(1000+k)
 const st=sc.s
 // Travelling along yaw, with a sideways part as the skis slide; the slope's normal leaning downhill.
 const s={...st,p:[0,0,0],v:[0,0,0],n:[.12,.97,-.2]}
 const len=Math.hypot(...s.n);s.n=s.n.map(c=>c/len)
 const frames=[]
 for(let f=0;f<150;f++){
  const dt=[1/60,1/45,1/120,1/30,1/60][f%5]
  const yaw=st.yaw+.3*Math.sin(f*.05)
  const fx=Math.sin(yaw),fz=Math.cos(yaw),lx=Math.cos(yaw),lz=-Math.sin(yaw)
  const side=sc.slip*st.speed*(f%40<20?1:-1)
  s.yaw=yaw
  s.v=[fx*st.speed+lx*side*.5,-.6,fz*st.speed+lz*side*.5]
  s.p=[s.p[0]+s.v[0]*dt,s.p[1]+s.v[1]*dt,s.p[2]+s.v[2]*dt]
  const out=f%60<30?sc.out:-sc.out
  const wp={x:s.p[0]*M,y:surfaceY(s.p[0]*M,s.p[2]*M),z:s.p[2]*M}
  const ski=o=>{const cx=(s.p[0]+lx*o)*M,cz=(s.p[2]+lz*o)*M;return {tail:[cx-fx*.8*M,cz-fz*.8*M],tip:[cx+fx*.85*M,cz+fz*.85*M]}}
  const prevSki={l:ski(.12),r:ski(-.12)}
  host.ride(s,sc.slip,out,prevSki,wp,surfaceY,dt)
  spray.step(dt)
  shade.step(dt)
  frames.push({spray:spray.count(),shade:shade.count(),debt:host.debt(),draws})
 }
 return {name:sc.name,spray:dump(spray),shade:dump(shade),frames}
})

writeFileSync(new URL('../goldens/spray.json',import.meta.url),JSON.stringify({metre:M,lights,kinds,ride}))
console.log(`spray.json: ${lights.length} hours, kinds ${kinds.live} live after ${kinds.draws} draws, ride ${ride.map(r=>r.name+' '+r.spray.live+'/'+r.shade.live).join(', ')}`)
