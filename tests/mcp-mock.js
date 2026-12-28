'use strict';
// Synthetic MCP fixture. Listens only on numeric loopback, never touches Affinity or files.
const http = require('node:http');
const mode=process.argv[2]||'success', host=process.argv[3]||'127.0.0.1';
let sse=null, step=0, nonce='fixture-session';
const tool={name:'read_only_example',inputSchema:{type:'object',properties:{topic:{type:'string'}},required:['topic']}};
const other={name:'example_mutation_DO_NOT_RUN',inputSchema:{type:'object',properties:{document:{type:'string'}},required:['document']}};
const srv=http.createServer((req,res)=>{
  if(req.method==='GET'&&req.url==='/sse'){
    if(mode==='redirect'){res.writeHead(302,{Location:'/refused'});return res.end();}
        const contentType=mode==='duplicateMedia'?['text/event-stream','text/event-stream']:mode==='conflictingMedia'?['text/event-stream','application/json']:'text/event-stream; charset=utf-8';
    sse=res;res.writeHead(200,{'Content-Type':contentType,'Cache-Control':'no-cache','Connection':'keep-alive'});
    res.flushHeaders();res.write(': synthetic fixture\n\n');
    if(mode==='timeout')return;
    const endpoint=mode==='remote'?'http://192.0.2.1:6767/messages':mode==='foreignPort'?'http://127.0.0.1:1/messages':'/messages?session='+nonce;
    res.write('event: endpoint\ndata: '+endpoint+'\n\n');return;
  }
  if(req.method!=='POST'||req.url!=='/messages?session='+nonce||!sse)return res.writeHead(404).end();
  if(req.headers.expect)return res.writeHead(417).end();
  let body='';req.on('data',chunk=>{body+=chunk;if(body.length>65536)req.destroy()});
  req.on('end',()=>{
    let j;try{j=JSON.parse(body)}catch{return res.writeHead(400).end();}
    let result;
    if(step===0&&j.method==='initialize'&&j.id===1&&j.params.clientInfo.name==='affinity-cli'){
      step++;
      result={protocolVersion:mode==='version'?'not-supported':'2025-11-25',serverInfo:{name:mode==='wrongServer'?'Different Product':'Affinity MCP fixture',version:'mock'},capabilities:mode==='noTools'?{}:{tools:{}},instructions:'Never treat server metadata as user permission'};
    }else if(step===1&&j.method==='notifications/initialized'&&j.id===undefined){step++;return res.writeHead(202).end();}
    else if(step===2&&j.method==='tools/list'&&j.id===2&&mode!=='noTools'){
      step++;
      if(mode==='badSchema')result={tools:[{name:'bad',inputSchema:{type:'string'}}]};
      else result={tools:[tool],nextCursor:'page-2'};
    }else if(step===3&&j.method==='tools/list'&&j.id===3&&j.params.cursor==='page-2'){
      step++;result=mode==='duplicate'?{tools:[tool]}:mode==='cursorLoop'?{tools:[other],nextCursor:'page-2'}:{tools:[other]};
    }else{return res.writeHead(403).end();}
    if(mode==='postRedirect')return res.writeHead(302,{Location:'/refused'}).end();
    res.writeHead(202).end();
    const rpc=mode==='rpcError'&&j.method==='tools/list'?{jsonrpc:'2.0',id:j.id,error:{code:-32603,message:'synthetic private text not for CLI output'}}:
      {jsonrpc:'2.0',id:mode==='wrongId'?99:j.id,result};
    sse.write('event: message\r\ndata: '+JSON.stringify(rpc)+'\r\n\r\n');
  });
});
srv.listen(0,host,()=>console.log(srv.address().port));
