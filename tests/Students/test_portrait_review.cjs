// Show the same pose in the reference and the latest Windows build.
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const {pathToFileURL}=require('node:url');
const {chromium}=require('playwright-core');
const root=path.resolve(__dirname,'../../Verification');
function latest(dir,prefix){
  return fs.readdirSync(path.join(root,dir)).filter(n=>n.startsWith(prefix)).sort().at(-1);
}
const fit=latest('Fit17','poses-'), cast=latest('Students','cast-');
const read=(...names)=>JSON.parse(fs.readFileSync(path.join(root,...names,'version.json')));
const a=read('Fit17',fit),b=read('Students',cast);
for(const key of Object.keys(a))assert.equal(a[key],b[key]);
const poses={};
for(const [id,label] of [[0,'Спереди'],[1,'Сзади'],[16,'Бег спереди'],[17,'Шаг справа'],[19,'Шаг слева']])
  poses[label]=['cast-20261231-185800',cast].map(d=>'../'+d+'/Hermione-'+id+'.png');
for(const [id,label] of [[30,'Лицо'],[31,'Подбородок'],[32,'Три четверти'],[109,'Ходьба'],[204,'Манжеты'],[207,'Бег'],[215,'Подол']])
  poses[label]=['poses-20261231-185609',fit].map(d=>'../../Fit17/'+d+'/Hermione-'+id+'.png');
const file=path.join(root,'Students/Detail18/review.html');
fs.writeFileSync(file,`<!doctype html><html lang="ru"><meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Гермиона · Проверка модели</title>
<style>body{margin:4vh auto;width:min(96%,820px);font:16px system-ui;color:#f6f3ef;background:#181923}
h1{font:32px Georgia}button{font:inherit;background:#32333f;border:none;border-radius:6px;color:inherit;padding:7px 11px;margin:3px;cursor:pointer}
button[aria-pressed=true]{background:#f4ce89;color:#201a18}main{display:grid;grid-template-columns:1fr 1fr;gap:10px}
img{display:block;width:100%;margin-top:8px;border-radius:6px}p{color:#cdcbd5}</style>
<h1>Гермиона · Школьная форма</h1><p>Windows · ${b.stamp}</p>
<nav></nav><main><p>До<img alt="До правок"></p><p>После<img alt="После правок"></p></main>
<script>for(const [name,urls] of Object.entries(${JSON.stringify(poses)})){
 const button=document.createElement('button');button.textContent=name;
 button.onclick=()=>{document.querySelectorAll('button').forEach(x=>x.setAttribute('aria-pressed',x===button));
 document.querySelectorAll('img').forEach((img,i)=>img.src=urls[i])};
 document.querySelector('nav').append(button)
}document.querySelector('button').click()</script></html>`);
(async()=>{
  const browser=await chromium.launch({channel:'msedge',headless:true});
  try{
    const p=await browser.newPage();
    await p.goto(pathToFileURL(file).href);
    for(const name in poses){
      await p.getByRole('button',{name,exact:true}).click();
      assert.deepEqual(await p.evaluate(()=>Promise.all([...document.images].map(async img=>{
        await img.decode();return [img.naturalWidth,img.naturalHeight];
      }))),[[384,480],[384,480]]);
    }
    console.log('PASS',cast,fit,Object.keys(poses).length);
  }finally{await browser.close()}
})();
