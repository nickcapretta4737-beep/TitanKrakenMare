// Read the native southwest octant of the tile containing Pelagos.
import fs from 'node:fs'
import {gunzipSync} from 'node:zlib'
import assert from 'node:assert/strict'
for (let folder of ['Terrain','DeepTerrain']) {
 const raw = gunzipSync(fs.readFileSync(new URL('../../Mod/GameData/Worlds/KrakenMare/'+folder+'/Terrain40.dat',import.meta.url)))
 let cursor=4
 const top = new Map()
 function walk(x,y,z,size){
   if(raw[cursor++]===1){
     const d=raw[cursor++]; cursor++
     if(!d || d<128 || x>312 || z>552 || x+size<88 || z+size<328 || y>42) return
     for(let i=Math.max(x,88);i<=Math.min(312,x+size-1);i++)
     for(let j=Math.max(z,328);j<=Math.min(552,z+size-1);j++)
       top.set(i*1000+j,Math.max(y+size-1,top.get(i*1000+j)||0))
   }else{
     assert.ok(size>1)
     for(let n=0;n<8;n++)walk(x+(n&1)*size/2,y+((n>>1)&1)*size/2,z+(n>>2)*size/2,size/2)
   }
 }
 walk(0,0,0,1024)
 console.log(folder,top.size,Math.min(...top.values()),Math.max(...top.values()))
 const code=fs.readFileSync(new URL('../../runtime/AbyssLab.cs',import.meta.url),'utf8')
 const seams=Array.from(code.matchAll(/\((\d+),(\d+),"(\w+)"\)/g))
 assert.equal(seams.length,6)
 for(let [,a,b,mineral] of seams){
   const x=Number(a), z=Number(b)
   assert.ok((x&~31)>=96 && (x&~31)<=256 && (z&~31)>=384 && (z&~31)<=480)
   for(let i=-2;i<=2;i++)for(let j=-1;j<=1;j++){
     assert.equal((x+i)&~31,x&~31,mineral+' crosses cluster X')
     assert.equal((z+j)&~31,z&~31,mineral+' crosses cluster Z')
     const height=top.get((x+i)*1000+z+j)
     assert.ok(height>=2 && height<12,mineral+' depth')
   }
 }
 for(let [x,z] of [[200,440],[232,440],[168,440],[200,472],[200,408]]){
   const heights=[]
   for(let i=x-6;i<=x+6;i++) for(let j=z-6;j<=z+6;j++) heights.push(top.get(i*1000+j))
   const lo=Math.min(...heights), hi=Math.max(...heights)
   console.log(x,z,lo,hi)
   assert.ok(lo>=2 && hi<=(folder==='Terrain'?12:32))
 }
}
