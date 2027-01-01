const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const root=path.resolve(__dirname,"../../Verification/Tuning");
test("all metrics, averages, links and individual samples",()=>{
 const html=fs.readFileSync(path.join(root,"index.html"),"utf8");
 const selector={value:"fps"},main={};
 const doc={querySelector:tag=>tag==="select"?selector:main};
 vm.runInNewContext(html.match(/<script>([\s\S]*?)<\/script>/)[1],{document:doc},{timeout:1500});
 const keys=[...html.matchAll(/<option value="(\w+)"/g)].map(m=>m[1]);
 assert.equal(keys.length,9);
 for(const metric of keys){
   selector.value=metric;
   selector.onchange();
   const bars=[...main.innerHTML.matchAll(/<a title="([\d.]+)" href="([^"]+)"/g)];
   assert.equal(bars.length,32);
   const averages=[...main.innerHTML.matchAll(/<b>([\d.]+)<\/b>/g)];
   assert.equal(averages.length,16);
   for(let i=0;i<32;i++){
     const [,number,link]=bars[i];
     assert.ok(fs.existsSync(path.join(root,link)));
     const folder=path.dirname(path.dirname(path.join(root,link)));
     const result=JSON.parse(fs.readFileSync(path.join(folder,"result.json")));
     if(metric in result) assert.equal(Number(number),result[metric]);
     if(i%2) assert.equal(averages[(i-1)/2][1],((Number(number)+Number(bars[i-1][1]))/2).toFixed(2));
   }
 }
});
