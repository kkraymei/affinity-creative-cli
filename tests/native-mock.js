'use strict';
// Test-only loopback simulator. It executes only the locally generated trusted fixed body.
// Incoming variable declarations are parsed as data and reconstructed; arbitrary source is rejected.
const http=require('node:http'),fs=require('node:fs'),vm=require('node:vm'),crypto=require('node:crypto');
const mode=process.argv[2],path=process.argv[3],template=fs.readFileSync(process.argv[4],'utf8');
const trustedBody=template.split('\n').slice(5).join('\n');
if(!trustedBody.startsWith("const {Document} = require('/document.js');"))throw Error('Invalid trusted fixture template');
const sessions=new Map();
const makeNode=(x,y,parent=null)=>({x,y,parent,isShapeNode:!!parent,isEditable:true,isLocked:false,
  isSameNode(other){return this===other},getSpreadBaseBox(){return {centre:{x:this.x,y:this.y}}}});
const root=makeNode(0,0),layer=makeNode(0,0,root),a=makeNode(100,20,layer),b=makeNode(50,60,layer);
root.children={toArray:()=>[layer]};layer.children={toArray:()=>[a,b]};
a.children=b.children={toArray:()=>[]};
if(mode==='locked')a.isLocked=true;if(mode==='noop')a.x=b.x;if(mode==='mixed')a.isShapeNode=false;
let mutations=0,sessionCount=0,readCount=0;
const history={position:2,size:2};
const document={path:mode==='wrongTarget'?path+'-other.af':path,isOpen:true,isEmbedded:false,isReadOnly:mode==='readOnly',
  isDirty:mode==='dirty',dpi:96,sessionUuid:'11111111-1111-4111-8111-111111111111',persistentUuid:'22222222-2222-4222-8222-222222222222',history,rootNode:root,
  selection:{items:{toArray:()=>[{node:a,subSelectionCount:mode==='subselection'?1:0},{node:b,subSelectionCount:0}]},nodes:{toArray:()=>[a,b]}},
  executeCommand(batch){if(!Array.isArray(batch)||batch.length<1||batch.some(c=>!c.node||!Number.isFinite(c.dx)||c.dy!==0))throw Error('wrong command');
    for(const c of batch){c.node.x+=c.dx;c.node.y+=c.dy}this.isDirty=true;history.position++;history.size++;mutations++;
  }};
const modules={'/document.js':{Document:{get current(){return mode==='noDoc'?null:document},get all(){return [document,{path:mode==='ambiguousTarget'?document.path:path+'-decoy.af',isOpen:true,get sessionUuid(){throw Error('decoy content must not be accessed')}}]}}},
  '/commands.js':{CompoundCommandBuilder:{create(){const cmds=[];return {addCommand:c=>cmds.push(c),createCommand:()=>cmds}}},
    DocumentCommand:{createTransform:(node,xf)=>({node,dx:xf[0],dy:xf[1]})}},
  '/selections.js':{Selection:{create:(d,n)=>{if(d!==document)throw Error('target');return n}}},
  '/geometry.js':{Transform:{createTranslate:(dx,dy)=>[dx,dy]}}};
function fixedScript(code){
  const lines=code.split('\n');
  if(lines.length<6||lines[0]!=="'use strict';"||lines.slice(5).join('\n')!==trustedBody)throw Error('unrecognised fixed body');
  function value(i,name){const prefix='const '+name+'=';if(!lines[i].startsWith(prefix)||!lines[i].endsWith(';'))throw Error('invalid prologue');return JSON.parse(lines[i].slice(prefix.length,-1))}
  const target=value(1,'TARGET'),mark=value(2,'MARK'),expected=value(3,'EXPECTED'),withSelection=value(4,'WITH_SELECTION');
  if(target!==path||typeof mark!=='string'||!/^AFFINITY_CLI_[a-f0-9]{32}:$/.test(mark)||typeof withSelection!=='boolean'||
      !(expected===null||typeof expected==='string'&&expected.length<=65536))throw Error('invalid fixture target/prologue');
  if(expected!==null){JSON.parse(expected);if(mode==='staleDuringApply'){a.x+=5;history.position++;history.size++}}
  if(expected===null){readCount++;if(mode==='selectionChanged'&&readCount===2){a.x+=10;history.position++;history.size++}}
  let output=[];
  // Only this fixed locally generated body executes, with canonical JSON data declarations and stub SDK.
  const safeCode="'use strict';\nconst TARGET="+JSON.stringify(target)+";\nconst MARK="+JSON.stringify(mark)+";\nconst EXPECTED="+JSON.stringify(expected)+";\nconst WITH_SELECTION="+JSON.stringify(withSelection)+";\n"+trustedBody;
  vm.runInNewContext(safeCode,{require:k=>{if(!Object.hasOwn(modules,k))throw Error('module refused');return modules[k]},console:{log:s=>output.push(String(s))}},{timeout:1000});
  if(output.length!==1)throw Error('SDK did not emit one record');
  if(mode==='uncertain'&&expected!==null&&mutations>0)return {content:[{type:'text',text:'unconfirmed result'}],isError:false};
  return {content:[{type:'text',text:output[0]}],isError:false};
}
function schema(key){
  return {type:'object',properties:{[key]:{type:'string'}},required:[key],additionalProperties:false};
}
const server=http.createServer((req,res)=>{
  if(req.method==='GET'&&req.url==='/sse'){
    sessionCount++;
    const id=crypto.randomBytes(10).toString('hex'),s={response:res,stage:0,preamble:false};
    sessions.set(id,s);res.writeHead(200,{'Content-Type':'text/event-stream','Cache-Control':'no-cache'});res.flushHeaders();
    res.write('event: endpoint\ndata: /messages?session='+id+'\n\n');res.on('close',()=>sessions.delete(id));return;
  }
  const match=/^\/messages\?session=([a-f0-9]+)$/.exec(req.url);
  if(req.method!=='POST'||!match||!sessions.has(match[1]))return res.writeHead(404).end();
  const s=sessions.get(match[1]);let body='';req.on('data',chunk=>{body+=chunk;if(body.length>512*1024)req.destroy()});
  req.on('end',()=>{
    let j;try{j=JSON.parse(body)}catch{return res.writeHead(400).end()}
    let result;
    if(s.stage===0&&j.method==='initialize'){s.stage++;result={protocolVersion:'2025-11-25',serverInfo:{name:'Affinity synthetic fixture',version:'mock-v1'},capabilities:{tools:{}}}}
    else if(s.stage===1&&j.method==='notifications/initialized'){s.stage++;return res.writeHead(202).end()}
    else if(s.stage===2&&j.method==='tools/list'){
      s.stage++;
      const exec=schema('script');if(mode==='badSchema')exec.properties.script.type='number';
      if(mode==='schemaChanged'&&sessionCount>=2)exec.description='Changed documented schema';
      result={tools:[{name:'read_sdk_documentation_topic',inputSchema:schema('filename')},...(mode==='missingTool'?[]:[{name:'execute_script',inputSchema:exec}])]};
    }else if(s.stage===3&&j.method==='tools/call'&&j.params.name==='read_sdk_documentation_topic'&&JSON.stringify(j.params.arguments)==='{"filename":"preamble"}'){
      s.preamble=true;s.stage++;result={content:[{type:'text',text:mode==='preambleRefused'?'NOT_ALLOWED':'Synthetic SDK preamble, not actual documentation.'}],isError:mode==='preambleRefused'};
    }else if(s.stage>=4&&j.method==='tools/call'&&j.params.name==='execute_script'&&s.preamble&&Object.keys(j.params.arguments).length===1){
      s.stage++;
      try{result=fixedScript(j.params.arguments.script)}catch{result={content:[{type:'text',text:'fixture refused source'}],isError:true}};
    }else{return res.writeHead(403).end()}
    res.writeHead(202).end();s.response.write('event: message\ndata: '+JSON.stringify({jsonrpc:'2.0',id:j.id,result})+'\n\n');
  });
});
server.listen(0,'127.0.0.1',()=>console.log(server.address().port));
