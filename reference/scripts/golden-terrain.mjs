// Height and snow samples of the winter terrain on a grid, for the C# Winter port to match.
// Writes goldens/terrain-<seed>.bin: header int32 [count, gridN], float64 [x0, step], then per sample
// float64 [x, z, grade(x,z), rawBed, rawDepth, bed, depth, surface] for an N x N grid from x0 with step.
// Plus goldens/terrain-sites.json: every seed's landform sites.
import {writeFileSync} from 'node:fs'
import {winter} from '../web/src/mountain/winter.mjs'

const N=97, x0=-42, step=84/(N-1)
const seeds=[178,42,7,2024]
const sites={}
for(const seed of seeds){
  const H=winter(seed)
  sites[seed]=H.sites.map(s=>({id:s.id,name:s.name,seed:s.seed,d:s.d,u:s.u,tilt:s.tilt,x:s.x,z:s.z,base:s.base}))
  const values=new Float64Array(N*N*8+2)
  values[0]=x0;values[1]=step
  let k=2
  for(let j=0;j<N;j++)for(let i=0;i<N;i++){
    // Off the lattice by an irrational fraction, so samples do not sit on knots.
    const x=x0+i*step+.0137*j, z=x0+j*step-.0071*i
    const raw=H.rawLayers(x,z), cooked=H.layers(x,z)
    values.set([x,z,H.grade(x,z),raw.bed,raw.depth,cooked.bed,cooked.depth,H(x,z)],k)
    k+=8
  }
  const header=new Int32Array([N*N,N])
  writeFileSync(new URL(`../goldens/terrain-${seed}.bin`,import.meta.url),
    Buffer.concat([Buffer.from(header.buffer),Buffer.from(values.buffer)]))
}
writeFileSync(new URL('../goldens/terrain-sites.json',import.meta.url),JSON.stringify(sites,null,1)+'\n')
