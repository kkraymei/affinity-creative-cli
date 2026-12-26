'use strict';
const fs=require('node:fs'),vm=require('node:vm'),path=require('node:path'),assert=require('node:assert/strict');
const dir=process.argv[2];
function run(recipe,points){
  const source=fs.readFileSync(path.join(dir,recipe+'.js'),'utf8');
  const alerts=[],actions=[];
  const doc=points===null?null:{selection:{nodes:{toArray:()=>points.map(([x,y])=>({getSpreadBaseBox:()=>({centre:{x,y}})}))}},executeCommand:x=>actions.push(x)};
  const mods={'/document.js':{Document:{current:doc}},'/commands.js':{DocumentCommand:{createTransform:(node,delta)=>({node,delta})},CompoundCommandBuilder:{create(){const cmds=[];return {addCommand:c=>cmds.push(c),createCommand:()=>cmds}}}},'/geometry.js':{Transform:{createTranslate:(dx,dy)=>[dx,dy]}},'/selections.js':{Selection:{create:(_,n)=>n}}};
  vm.runInNewContext(source,{alert:x=>alerts.push(x),require:k=>{assert.ok(Object.hasOwn(mods,k));return mods[k]}},{timeout:1000});
  return {alerts,actions};
}
assert.deepEqual(run('audit',null).alerts,['No active document.']);
assert.deepEqual(JSON.parse(run('audit',[[20,5],[1,8]]).alerts[0]),{selectedCount:2,spreadCenters:[[20,5],[1,8]]});
assert.equal(run('align-x',[]).actions.length,0);
assert.equal(run('align-x',[[8,1],[8,3]]).actions.length,0);
assert.equal(run('align-x',[[NaN,1],[2,1]]).actions.length,0);
const b=run('align-x',[[12,1],[2,5],[7,5]]).actions;assert.equal(b.length,1);assert.deepEqual(b[0].map(c=>c.delta),[[-10,0],[-5,0]]);
console.log('6 SDK fixture scenarios passed');
