// Exercise the local, dependency-free chart without a web server.
const {test} = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const root = path.resolve(__dirname, '../../Verification/Performance');

test('all five chart metrics expose both runs and match archived results', () => {
  const html = fs.readFileSync(path.join(root,'chart.html'),'utf8');
  const select = {value:'fps'}, main = {};
  const document = {querySelector: tag => ({select, main})[tag]};
  vm.runInNewContext(html.match(/<script>([\s\S]+?)<\/script>/)[1], {document}, {timeout:1000});
  const metrics = [...html.matchAll(/<option value="(\w+)"/g)].map(m => m[1]);
  assert.deepEqual(metrics, ['fps','low1','p95','travel','load']);
  for (const k of metrics) {
    select.value = k;
    select.onchange();
    const runs = [...main.innerHTML.matchAll(/href="([^"]+)"><i title="([^"]+)"/g)];
    assert.equal(runs.length,23);
    const values = runs.map(([,link,value]) => {
      const record = JSON.parse(fs.readFileSync(path.join(root,link),'utf8'));
      assert.equal(Number(value),record[k]);
      return record[k];
    });
    const averages = [...main.innerHTML.matchAll(/<b>([\d.]+)<\/b>/g)];
    assert.equal(averages.length,12);
    assert.equal(averages.at(-1)[1],((values.at(-1)+values.at(-2))/2).toFixed(2));
  }
});
