import {readFileSync,writeFileSync} from 'node:fs';
const png = readFileSync(new URL('../../Mod/GameData/Worlds/KrakenMare/Textures/Minimap.png', import.meta.url)).toString('base64');
const basinPng = readFileSync(new URL('../../Mod/GameData/Worlds/KrakenMare/Textures/DeepRegions.png', import.meta.url)).toString('base64');
const page = `<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>Kraken Mare • Field chart</title>
<style>
*{box-sizing:border-box}body{background:#0f191f;color:#f7edde;font:16px system-ui;margin:0}main{max-width:1290px;margin:0 auto;padding:3.4vw;display:grid;grid-template-columns:340px 1fr;gap:32px}
h1{font:normal 42px Georgia;margin:.2em 0}p{line-height:1.52;color:#bbc7ca}
small{color:#79dada;text-transform:uppercase;letter-spacing:.13em}button,input{font:inherit;color:inherit;background:#1c3039;border:1px solid #44565b;border-radius:6px;padding:9px 12px}
button:hover{cursor:pointer;border-color:#ffbf75}button{width:100%;margin-top:6px;display:flex;justify-content:space-between;align-items:center;text-align:left}
.active{background:#ffcb8a;color:#142028}span{font:14px ui-monospace,monospace}input{width:102px;margin:6px}section{margin-top:20px}
figure{margin:0;position:relative}canvas{width:100%;aspect-ratio:1;display:block;cursor:crosshair;border:1px solid #52666c}figcaption{padding-top:10px;display:flex;gap:20px;justify-content:space-between}#focus{width:auto;margin:0}#nav{color:#ffe1ae;min-height:4.8em}
@media(max-width:870px){main{grid-template-columns:1fr}figure{grid-row:2}h1{font-size:34px}}
#layers{background:#162832;padding:12px 14px;border-radius:8px;border:1px solid #38515b}
#layers summary{cursor:pointer;color:#f8cf93;font-weight:650}
#layers p{font-size:14px;margin:10px 0;line-height:1.4}
#legend{margin:0;display:grid;gap:6px}#legend div{padding:5px 8px;border-left:5px solid var(--region);font-size:14px}
#legend div.here{background:#304955}#legend dd{margin:1px 0 0;color:#d5e4e7;font-size:13px}
#probe{line-height:1.45;color:#ffdcaa;font-size:14px;margin-top:10px;font-variant-numeric:tabular-nums}
</style><main><aside><small>Titan &nbsp; / &nbsp; New worlds • 0.5.5</small><h1>Kraken Mare</h1>
<p>Story starts at Kraken Landing. Free offers all three sites. Click the map to plot a route from your current position.</p>
<label>X <input type="number" id="sx" value="0"></label><label>Z <input type="number" id="sz" value="0"></label>
<section><details id="layers"><summary>Deep mining basins</summary>
<p>Select a point on the map to survey your starting position. Confirm the drill site with the Deep Miner Cartridge.</p>
<dl id="legend"></dl><div id="probe" aria-live="polite"></div></details></section>
<section><small>Outposts</small><div id="out"></div></section><section><small>Landing zones</small><div id="pads"></div></section>
<p id="nav" aria-live="polite"></p></aside>
<figure><canvas aria-label="Map of Kraken Mare. North is positive Z." id="map" width="1500" height="1500"></canvas>
<figcaption><span>North +Z &nbsp; / &nbsp; East +X<br>0.5.5 • 4,096 m across</span><button id="focus">Show whole map</button></figcaption></figure></main>
<script>
const sites=[['Blackwater HQ',7,71,46],['Service bridge',5,20,46],['Beacon Point',73,35,50],['Gale Watch',-1129,841,70],['Kraken Landing',0,0,46],['Amber Ridge',-736,-532,110],['Knife Island',720,704,84]];
const by=id=>document.getElementById(id),ctx=by('map').getContext('2d'),img=new Image();
let dest=0,zoom=true,mx,mz,scale;
const basins=[
 ['Iron Basin','#d65d16','Iron 70% · Silicon 30%'],
 ['Sulphide Basin','#2ba67d','Copper 70% · Silver 30%'],
 ['Dense Basin','#7866c0','Lead 70% · Gold 26% · Uranium 4%'],
 ['Cobalt Basin','#266ddc','Cobalt 60% · Nickel 40%']
];
const keys=basins.map(([name,color,ores])=>{
 const node=document.createElement('div');node.style.setProperty('--region',color);
 node.innerHTML='<dt>'+name+'</dt><dd>'+ores+'</dd>';by('legend').appendChild(node);return node;
});
const regions=new Image(),mask=document.createElement('canvas'),raster=mask.getContext('2d');
let pixels;
regions.onload=()=>{mask.width=mask.height=256;raster.drawImage(regions,0,0);pixels=raster.getImageData(0,0,256,256).data;draw()};
regions.src='data:image/png;base64,${basinPng}';
by('layers').ontoggle=()=>{if(by('layers').open)zoom=false;draw()};
function nearest(v){
 const lo=Math.floor(v);return v-lo===.5 ? lo+(lo&1) : Math.round(v);
}
function basinAt(x,z){
 // RegionManager rounds to the nearest texel from the bottom left.
 const col=nearest((x+2048)/16),row=255-nearest((z+2048)/16);
 if(col<0||row<0||col>=256||row>=256)return -1;
 const k=4*(row*256+col),rgb=(pixels[k]<<16)|(pixels[k+1]<<8)|pixels[k+2];
 return basins.findIndex(b=>parseInt(b[1].slice(1),16)===rgb);
}
const buttons=sites.map((s,i)=>{let b=document.createElement('button');b.innerHTML=s[0]+'<span>'+s[1]+' / '+s[2]+'</span>';by(i<4?'out':'pads').appendChild(b);b.onclick=()=>{dest=i;zoom=true;draw()};return b});
const sign=v=>(v>0?'+':'')+Math.round(v);
function draw(){
 if(!img.naturalWidth)return;
 let x=Number(by('sx').value)||0,z=Number(by('sz').value)||0; x=Math.max(-2048,Math.min(2048,x));z=Math.max(-2048,Math.min(2048,z));
 const [name,tx,tz,alt]=sites[dest],dx=tx-x,dz=tz-z,d=Math.hypot(dx,dz);
 const span=zoom?Math.min(4096,Math.max(200,1.45*Math.max(Math.abs(dx),Math.abs(dz)))):4096;
 const cap=2048-span/2;
 mx=Math.max(-cap,Math.min(cap,(x+tx)/2));mz=Math.max(-cap,Math.min(cap,(z+tz)/2));scale=1500/span;
 const X=v=>750+(v-mx)*scale,Z=v=>750-(v-mz)*scale;
 ctx.drawImage(img,(2048+mx-span/2)/4,(2048-mz-span/2)/4,span/4,span/4,0,0,1500,1500);
 if(by('layers').open && pixels){
  ctx.save();ctx.globalAlpha=.48;ctx.imageSmoothingEnabled=false;
  ctx.drawImage(mask,(2048+mx-span/2)/16+.5,(2048-mz-span/2)/16-.5,span/16,span/16,0,0,1500,1500);
  ctx.restore();
  const current=basinAt(x,z),target=basinAt(tx,tz);
  keys.forEach((key,i)=>key.classList.toggle('here',i===current));
  by('probe').textContent='Start • '+(basins[current]?.[0]||'Outside survey')+'   /   '+name+' • '+(basins[target]?.[0]||'Outside survey');
 }
 ctx.lineWidth=2;ctx.strokeStyle='#ffffff28';ctx.beginPath();let unit=span>2200?500:span>900?200:span>350?100:25;
 for(let n=-2000;n<=2000;n+=unit){ctx.moveTo(X(n),0);ctx.lineTo(X(n),1500);ctx.moveTo(0,Z(n));ctx.lineTo(1500,Z(n))}ctx.stroke();
 ctx.lineWidth=6;ctx.strokeStyle='#ffecaa';ctx.setLineDash([13,11]);ctx.beginPath();ctx.moveTo(X(x),Z(z));ctx.lineTo(X(tx),Z(tz));ctx.stroke();ctx.setLineDash([]);
 // The service approach is drawn separately from the direct flight line.
 // Interrupt the steel exactly at the missing span.
 const bx=X(5);
 for(const [a,b] of [[20,46],[52,58]]){
  ctx.fillStyle='#18232c';ctx.fillRect(bx-7,Z(b),14,(b-a)*scale);
  ctx.fillStyle='#ffc36d';ctx.fillRect(bx-4,Z(b),8,(b-a)*scale);
 }
 if(scale>1.2){
  ctx.fillStyle='#ff705d';
  for(const edge of [46,52])ctx.fillRect(bx-13,Z(edge)-3,26,6);
  ctx.fillStyle='#95fff5';
  for(const ladder of [43,55])ctx.fillRect(bx-7,Z(ladder)-5,14,10);
 }
 const label=(xx,zz,text,c)=>{ctx.font='bold 29px system-ui';let w=ctx.measureText(text).width;let l=Math.max(10,Math.min(1480-w-20,xx));let y=Math.max(10,Math.min(1448,zz));ctx.fillStyle='#0d1b22e8';ctx.fillRect(l,y,w+22,44);ctx.fillStyle=c;ctx.fillText(text,l+11,y+32)};
 const point=(xx,zz,c,r)=>{ctx.beginPath();ctx.arc(xx,zz,r,0,Math.PI*2);ctx.fillStyle=c;ctx.fill();ctx.lineWidth=5;ctx.strokeStyle='#121c21';ctx.stroke()};
 sites.forEach(([n,a,b],i)=>{if(i==dest||X(a)<0||X(a)>1500||Z(b)<0||Z(b)>1500)return;point(X(a),Z(b),'#eae6de',10); if(Math.hypot(a-x,b-z)*scale>120 && Math.hypot(a-tx,b-tz)*scale>120)label(X(a)+16,Z(b)+9,n,'#eae6de')});
 point(X(x),Z(z),'#95fff5',16);label(X(x)+19,Z(z)+12,'Start','#95fff5');
 point(X(tx),Z(tz),'#ffba6f',19);label(X(tx)+19,Z(tz)-51,name,'#ffcb8a');
 label(20,20,'↑ N   /   +Z','#fff');label(20,1433,'Grid   '+unit+' m','#fff');
 buttons.forEach((b,i)=>b.classList.toggle('active',i===dest));by('focus').textContent=zoom?'Show whole map':'Fit route';
 by('nav').innerHTML='<strong>'+name+'</strong> · Y '+alt+' m<br>'+Math.round(d)+' m straight across the map<br>Change X by '+sign(dx)+' and Z by '+sign(dz)+'.';
 if(dest<=1)by('nav').innerHTML+='<br><br>Walk north from X 5, Z 20. Red marks the 6 m gap between Z 46 and 52. Blue marks the two rescue ladders. Save fuel to cross the gap.';
}
by('map').onclick=e=>{const r=e.target.getBoundingClientRect();by('sx').value=Math.round(mx+((e.clientX-r.left)/r.width-.5)*1500/scale);by('sz').value=Math.round(mz-((e.clientY-r.top)/r.height-.5)*1500/scale);draw()};
by('focus').onclick=()=>{zoom=!zoom;draw()};by('sx').oninput=by('sz').oninput=draw;img.onload=draw;img.src='data:image/png;base64,${png}';
</script></html>`;
new Function(page.split('<script>')[1].split('</script>')[0]);
writeFileSync(new URL('../../Mod/Field-chart.html',import.meta.url), page);
