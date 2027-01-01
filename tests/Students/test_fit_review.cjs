// Produce a local viewer with matched camera, actor and phase from two full audits.
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const {pathToFileURL}=require('node:url');
const {chromium}=require('playwright-core');
const root=path.resolve(__dirname,'../../Verification/Fit17');
const dirs=['poses-20261231-185026',process.env.HP2_FIT_RUN];
const list=dirs.map(dir=>{
 assert.match(dir,/^poses-\d{8}-\d{6}$/);
 const log=fs.readFileSync(path.join(root,dir,'player.log'),'utf8');
 assert.ok(log.includes('errors=0'));
 return [...log.matchAll(/^FIT (\w+) (\w+) (16|32)/gm)].map(([,name,mesh,count])=>[name,+count]);
});
assert.deepEqual(...list);
const roster=list[0];
assert.equal(roster.length,19);
for(const dir of dirs)for(const [actor,n] of roster){
 const ids=[30,31,32,...Array.from({length:n*2},(_,i)=>i<32?100+i:168+i)];
 for(const id of ids)assert.ok(fs.statSync(path.join(root,dir,actor+'-'+id+'.png')).size>1024);
}
const file=path.join(root,'review.html');
fs.writeFileSync(file,`<!doctype html><html lang="ru"><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1"><title>Школьная форма · Проверка движения</title>
<style>body{background:#171c23;color:#f7f4ed;font:16px system-ui;margin:3vh auto;padding:0 14px;max-width:910px}
h1{font-size:24px}button,select{font:inherit;background:#394553;color:white;border:none;padding:8px 12px;border-radius:6px;cursor:pointer}
button:hover{background:#795040}nav,section{display:flex;gap:8px;flex-wrap:wrap;margin:12px 0}
main{display:grid;grid-template-columns:1fr 1fr;gap:10px}figure{margin:0}figcaption{margin-bottom:8px}img{width:100%;border-radius:8px}
input{width:42%;accent-color:#e19d7f}small{color:#c1c9d4}</style>
<h1>Шеи и движение мантий</h1>
<small>Кадры Windows · одинаковые позы и ракурсы · 19 моделей</small>
<nav><button data-pick="Ginny,31">Джинни · шея</button><button data-pick="Harry,208">Гарри · бег</button>
<button data-pick="Ron,200">Рон · пятка</button><button data-pick="Ginny,231">Джинни · бег</button></nav>
<section><select aria-label="Персонаж" id="actor">${roster.map(([n,k])=>'<option data-n="'+k+'">'+n+'</option>').join('')}</select>
<select aria-label="Поза" id="pose"><option value="30">В покое</option><option value="31">Наклон головы</option><option value="32">Наклон в три четверти</option><option value="100">Ходьба</option><option value="200">Бег</option></select>
<select aria-label="Ракурс" id="angle"><option value="0">Со спины</option><option value="1">В три четверти</option></select></section>
<section><input aria-label="Фаза" id="phase" type="range" min="0" max="15" value="0"><span id="info"></span></section>
<main>${dirs.map((d,i)=>'<figure><figcaption>'+(i?'После исправления':'До исправления')+'</figcaption><a><img data-dir="'+d+'"></a></figure>').join('')}</main>
<small>Нажмите на кадр для просмотра в исходном размере. Для наклона головы использован поворот на 29°.</small>
<script>
const [actor,pose,angle]=document.querySelectorAll('select'),phase=document.querySelector('input');
function show(){
 const walkOnly=actor.selectedOptions[0].dataset.n==='16';
 pose.lastElementChild.disabled=walkOnly;
 if(walkOnly&&pose.value==='200')pose.value='100';
 const moving=+pose.value>=100;
 angle.disabled=phase.disabled=!moving;
 const id=+pose.value+(moving?+angle.value+phase.value*2:0);
 document.querySelector('#info').textContent=moving?'Фаза '+(+phase.value+1)+' из 16':'Крупный план';
 for(const im of document.images)im.parentNode.href=im.src=im.dataset.dir+'/'+actor.value+'-'+id+'.png';
}
for(const el of [actor,pose,angle,phase])el.oninput=show;
for(const el of document.querySelectorAll('button'))el.onclick=()=>{
 const [name,id]=el.dataset.pick.split(',');
 actor.value=name;pose.value=id<100?id:'200';phase.value=id<100?0:Math.floor((id-200)/2);angle.value=id%2;show()
};
document.querySelector('button').click();
</script></html>`);
(async()=>{
 const browser=await chromium.launch({channel:'msedge',headless:true});
 try{
 const p=await browser.newPage();await p.goto(pathToFileURL(file).href);
 for(const button of await p.locator('button').all()){
  await button.click();
  const sizes=await p.evaluate(()=>Promise.all([...document.images].map(async i=>{await i.decode();return i.naturalWidth})));
  assert.deepEqual(sizes,[384,384]);
 }
 await p.selectOption('#actor','TomRiddle');
 assert.equal(await p.inputValue('#pose'),'100');
 await p.locator('#phase').press('End');
 assert.ok((await p.locator('img').first().getAttribute('src')).endsWith('TomRiddle-131.png'));
 console.log('PASS 19 rigs, 1177 matched pairs, four presets, walk-only fallback');
 }finally{await browser.close()}
})();
