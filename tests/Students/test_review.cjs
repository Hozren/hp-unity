// Rebuild the local gallery from the three completed capture runs and exercise it in Edge.
const {chromium}=require('playwright-core');
const path=require('node:path'),fs=require('node:fs'),assert=require('node:assert/strict');
const {pathToFileURL}=require('node:url');
const base=path.resolve(__dirname,'../../Verification/CastV15');
const versions=['original','before','after'];
const catalog=dir=>JSON.parse(fs.readFileSync(path.resolve(__dirname,'../../Art/'+dir+'/catalog.json'),'utf8'));
const faculty=new Set(catalog('Faculty').map(x=>x.mesh));
const pupils=new Set(catalog('Students').filter(x=>x.house>=0).map(x=>x.mesh));
const list=versions.map(dir=>{
 const log=fs.readFileSync(path.join(base,dir,'player.log'),'utf8');
 assert.ok(log.includes('SCHOOL END count=82 errors=0'));
 return [...log.matchAll(/^PORTRAIT (\w+) (\w+) (True|False)/gm)].map(([,label,mesh,classic])=>{
  assert.equal(classic==='True',dir==='original');
  return [label,mesh];
 }).sort();
});
assert.deepEqual(list[0],list[2]);assert.deepEqual(list[1],list[2]);
const roster=list[2].map(([name,mesh])=>[name,faculty.has(mesh)?'Взрослые':mesh.includes('hp2_gen')?'Другие ученики':pupils.has(mesh)?'Ученики':'Сюжет и квиддич']);
assert.equal(new Set(roster.map(x=>x[0])).size,82);
const html=fs.readFileSync(path.join(__dirname,'cast_review.html'),'utf8').replace('ROSTER_DATA',JSON.stringify(roster));
const target=path.join(base,'review.html');
fs.writeFileSync(target,html);
(async()=>{
 const browser=await chromium.launch({channel:'msedge',headless:true});
 try{
  const page=await browser.newPage({viewport:{width:1280,height:900}});
  await page.goto(pathToFileURL(target).href);
  const decode=async()=>page.evaluate(async()=>{
   const frames=Array.from(document.querySelectorAll('figure img'));
   await Promise.all(frames.map(img=>img.decode()));
   return frames.filter(i=>i.naturalWidth===384&&i.naturalHeight===480).length;
  });
  for(const [name] of roster){
   const result=await page.evaluate(async name=>{
    const select=document.querySelector('select');select.value=name;
    select.dispatchEvent(new Event('change'));
    let count=0;
    for(const button of document.querySelectorAll('nav button')){
     button.click();
     for(const img of document.querySelectorAll('figure img')){
      await img.decode();
      if(img.naturalWidth===384&&img.naturalHeight===480&&img.src.endsWith('/'+name+'-'+button.value+'.png'))count++;
     }
    }
    return count;
   },name);
   assert.equal(result,15,name);
  }
  console.log('PASS 82 actors, 1230 frames');
  for(const [label,view] of [['Hermione',1],['Ron',2],['Draco',1],['skProfDumbledoreMesh',0],['skProfSnapeMesh',1]]){
   await page.selectOption('select',label);
   await page.locator('nav button').nth(view).click();
   assert.equal(await decode(),3);
   await page.screenshot({path:path.join(base,label+'.png'),fullPage:true});
  }
  await page.locator('figure img').last().click();
  assert.ok(await page.locator('dialog').isVisible());
  await page.keyboard.press('Escape');
  await page.keyboard.press('ArrowRight');
  assert.notEqual(await page.inputValue('select'),'skProfSnapeMesh');
  await page.locator('summary').click();
  assert.equal(await page.locator('#grid button').count(),82);
  await page.locator('#grid button').filter({hasText:'Рон Уизли'}).click();
  assert.equal(await page.inputValue('select'),'Ron');
  // Overview pages for reviewing the silhouettes in contact sheets.
  for(const side of [20,21,22]){
   for(let k=0;k<roster.length;k+=30){
    const rows=roster.slice(k,k+30).map(([name])=>'<div><img style="width:180px;display:block" src="after/'+name+'-'+side+'.png">'+name+'</div>');
    await page.evaluate(markup=>{document.body.innerHTML='<div style="display:grid;grid-template-columns:repeat(6,180px);gap:3px;font:13px system-ui">'+markup+'</div>'},rows.join(''));
    await page.evaluate(()=>Promise.all(Array.from(document.images,img=>img.decode())));
    await page.locator('body>div').screenshot({path:path.join(base,'sheet-'+side+'-'+k+'.png')});
   }
  }
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
