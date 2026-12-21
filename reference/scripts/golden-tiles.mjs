// Outer tiles as the tile worker builds them (before grooming): tiles.mjs generate plus the wild lift.
// goldens/tiles-178.json: { axis strips, tilesNear lists, tiles: {key: {positions, snow}}, wild: {lift samples, features} }
import {readFileSync,writeFileSync} from 'node:fs'
import {winter} from '../web/src/mountain/winter.mjs'
import {axisStrip,tilesNear,generate} from '../web/src/mountain/tiles.mjs'
import {wildField} from '../web/src/mountain/wild.mjs'

const file=readFileSync(new URL('../web/static/tools/ski/winter.bin',import.meta.url))
const axis=new Float32Array(file.buffer.slice(file.byteOffset,file.byteOffset+512*4))
const out={strips:{},near:[],tiles:{},lift:[],features:[]}
for(const k of [-3,-1,0,7,14,15,17])out.strips[k]=Array.from(axisStrip(axis,k))
for(const [x,z,r] of [[0,0,20],[-28,5,14],[31,-33,18],[45,40,10]])
  out.near.push({x,z,r,tiles:tilesNear(axis,x,z,r).map(({i,j,distance})=>[i,j,distance])})
const h=winter(178), wild=wildField(h)
for(const [i,j] of [[-1,7],[15,3],[-2,-2],[16,15]]){
  const fresh=winter(178), w=wildField(fresh)
  const tile=generate(fresh,axisStrip(axis,i),axisStrip(axis,j))
  for(let v=0;v<tile.positions.length;v+=3)tile.positions[v+1]+=w.lift(tile.positions[v],tile.positions[v+2])
  out.tiles[i+':'+j]={positions:Array.from(tile.positions),snow:Array.from(tile.snow)}
}
for(let k=0;k<400;k++){
  const a=k*2.39996,r=30+k*.09,x=r*Math.cos(a),z=r*Math.sin(a)
  out.lift.push([x,z,wild.lift(x,z),wild.clear(x,z)?1:0])
}
for(const [x,z] of [[40,0],[-40,10],[0,-45],[30,35]])
  out.features.push(...wild.near(x,z,12).map(f=>({kind:f.kind,x:f.x,z:f.z,dx:f.dx,dz:f.dz,grade:f.grade,size:f.size,i:f.i,j:f.j})))
writeFileSync(new URL('../goldens/tiles-178.json',import.meta.url),JSON.stringify(out)+'\n')
