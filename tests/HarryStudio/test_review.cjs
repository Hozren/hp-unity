// Open each local comparison in Edge. Use NODE_PATH to point at playwright-core.
const {chromium}=require("playwright-core");
const path=require("node:path");
const fs=require("node:fs");
const {pathToFileURL}=require("node:url");
const assert=require("node:assert/strict");
(async()=>{
 const base=path.resolve(__dirname,"../../Verification/HarryStudio/V15");
 const browser=await chromium.launch({channel:'msedge',headless:true});
 try {
  const page=await browser.newPage({viewport:{width:1380,height:960}});
  await page.goto(pathToFileURL(path.join(base,"review.html")).href);
  const tabs=page.locator('nav button');
  const packed={};
  assert.equal(await tabs.count(),6);
  for(let i=0;i<6;i++){
   await tabs.nth(i).click();
   const frames=page.locator('figure img');
   assert.equal(await frames.count(),3);
   await frames.evaluateAll(images=>Promise.all(images.map(img=>img.decode())));
   assert.ok(await frames.evaluateAll(images=>images.every(img=>img.naturalWidth===1280&&img.naturalHeight===720)));
   for(const rel of await frames.evaluateAll(images=>images.map(img=>img.getAttribute('src')))){
    packed[rel]='data:image/png;base64,'+fs.readFileSync(path.resolve(base,rel)).toString('base64');
   }
   assert.equal(await page.locator('button[aria-pressed=true]').count(),1);
   if(i===0)await page.screenshot({path:path.join(base,"comparison.png"),fullPage:true});
   console.log('PASS',await tabs.nth(i).innerText());
  }
  assert.equal(Object.keys(packed).length,18);
  const source=fs.readFileSync(path.join(base,'review.html'),'utf8');
  const html=source.replace('<script>', '<script>const packed='+JSON.stringify(packed)+';')
    .replace('const path=','const path=packed[').replace("+file+'.png';","+file+'.png'];");
  const file=path.join(base,'Harry-V15.html');
  fs.writeFileSync(file,html);
  await page.goto(pathToFileURL(file).href);
  for(let i=0;i<6;i++){
   await tabs.nth(i).click();
   const frames=page.locator('figure img');
   assert.equal(await frames.count(),3);
   await frames.evaluateAll(images=>Promise.all(images.map(img=>img.decode())));
   assert.ok(await frames.evaluateAll(images=>images.every(img=>img.src.startsWith('data:image/png;'))));
   await frames.last().click();
   assert.ok(await page.locator('dialog').isVisible());
   await page.keyboard.press('Escape');
  }
 }finally {await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
