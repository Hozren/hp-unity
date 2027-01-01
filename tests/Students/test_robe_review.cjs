// Match actual Windows captures by class, view and version, including the two Walk phases.
const {chromium}=require('playwright-core');
const path=require('node:path'),fs=require('node:fs'),assert=require('node:assert/strict');
const {pathToFileURL}=require('node:url');
const root=path.resolve(__dirname,'../../Verification');
const folder=path.join(root,'RobesV16');
const before='cast-20261231-180212';
const after=process.env.HP2_ROBE_RUN;
const hall=process.env.HP2_ROBE_HALL;
assert.match(after,/^cast-\d+-\d+$/);
assert.match(hall,/^light-\d+-\d+$/);
function actors(dir){
 const log=fs.readFileSync(path.join(root,'Students',dir,'player.log'),'utf8');
 assert.ok(log.includes('SCHOOL END count=71 errors=0'));
 return [...log.matchAll(/^SCHOOL (\w+) (\w+) [0-3] \d+ True .*School\/wool/gm)].map(m=>m[1]).sort();
}
const names=actors(after);
assert.deepEqual(names,actors(before));
assert.ok(names.includes('Ron')&&names.includes('Goyle')&&names.length>=18);
function pair(name,shot){
 const hero=name==='Гарри';
 const url=(v,run)=>hero?'../LightingTrial/'+run+'/'+run+'-studio/drape.png':'../Students/'+v+'/'+name+'-'+shot+'.png';
 return '<section><h2>'+name+'</h2>'+[url(before,'light-1231-171737'),url(after,hall)].map((src,i)=>'<figure><figcaption>V'+(15+i)+'</figcaption><img src="'+src+'"></figure>').join('')+'</section>';
}
const views=['Шаг','Вторая фаза','Со спины','Спереди'];
const html=`<!doctype html><meta charset="utf-8"><title>Хогвартс · Мантии</title>
<style>body{background:#171c23;color:#eee;font:16px system-ui;margin:auto;max-width:1200px;padding:20px}
nav{position:sticky;top:0;background:#171c23;padding:12px 0;z-index:2}
button{background:#333e4b;color:white;border:none;padding:12px;cursor:pointer}button[aria-pressed=true]{background:#904737}
section{display:grid;grid-template-columns:1fr 1fr;gap:4px}h2{grid-column:span 2}figure{margin:0}img{width:100%}
figcaption{margin-bottom:6px}main{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,480px),1fr));gap:18px}</style>
<h1>Школьные мантии</h1>Windows · ${names.length} вариантов формы · Одинаковые ракурсы
${pair('Гарри')}<nav>${views.map(t=>'<button>'+t+'</button>').join('')}</nav>
<main>${['Ron','Draco','FredWeasley','TomRiddle','Goyle',...names.filter(x=>!['Ron','Draco','FredWeasley','TomRiddle','Goyle'].includes(x))].map(n=>pair(n,2)).join('')}</main>
<script>let buttons=[...document.querySelectorAll('button')];buttons.forEach((b,i)=>b.onclick=()=>{
buttons.forEach(v=>v.setAttribute('aria-pressed',v===b));
document.querySelectorAll('main img').forEach(x=>x.src=x.src.slice(0,-5)+[2,3,1,0][i]+'.png')
});buttons[0].click()</script>`;
const target=path.join(folder,'review.html');
fs.writeFileSync(target,html);
(async()=>{
 const browser=await chromium.launch({channel:'msedge',headless:true});
 try{
  const p=await browser.newPage();
  await p.goto(pathToFileURL(target).href);
  for(const view of views){
   await p.getByRole('button',{name:view,exact:true}).click();
   const sizes=await p.evaluate(()=>Promise.all([...document.images].map(async x=>{await x.decode();return x.naturalWidth})));
   assert.deepEqual(sizes,[1280,1280,...Array(names.length*2).fill(384)]);
   console.log(view,sizes.length);
  }
 }finally{await browser.close()}
})();
