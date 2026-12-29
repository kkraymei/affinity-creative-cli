'use strict';
// Test-only simulator: execute only the trusted embedded recipe generated locally.
// Prologue values are parsed/reconstructed as JSON. Writes are restricted to its own test workspace.
const http=require('node:http'),fs=require('node:fs'),path=require('node:path'),vm=require('node:vm'),crypto=require('node:crypto'),zlib=require('node:zlib');
const mode=process.argv[2],source=process.argv[3],template=fs.readFileSync(process.argv[4],'utf8'),workspace=path.dirname(source);
const trusted=template.split('\n').slice(6).join('\n').trimEnd();
if(!trusted.startsWith('// Fixed SDK recipe;'))throw Error('Invalid trusted fixture');
const sessions=new Map(),history={position:2,size:2};
let saveCount=0,savePreviews=0;
class SolidFill{constructor(rgb){this.colour={rgba8:{r:rgb[0],g:rgb[1],b:rgb[2],alpha:rgb[3]}}}}
const makeNode=(name,type,parent=null)=>{
  const n={userDescription:name,parent,isVisible:true,isEditable:true,isLocked:false,
    isShapeNode:type==='shape',isArtTextNode:type==='artText',isTextNode:type==='artText',isGroupNode:type==='group',
    x:10,y:20,getSpreadBaseBox(){return {centre:{x:this.x,y:this.y}}},isSameNode(o){return this===o},children:{toArray:()=>[]}};
  if(type==='shape')n.brushFillInterface={fillDescriptor:{fill:new SolidFill([1,2,3,255])}};
  if(type==='artText'){
    n.text='Original';let height=18;
    const glyphAtts={font:{postscriptName:'Synthetic-Regular',familyName:'Synthetic'},styleName:'',get height(){return height},characterSpacing:0,scaleX:1,scaleY:1,brushFill:{fill:new SolidFill([0,0,0,255])}};
    const paragraphAtts={styleName:'',alignXType:{value:0},leftIndent:0,rightIndent:0,spaceBefore:0,spaceAfter:0};
    n.storyInterface={isMultiFrameTextFlow:mode==='linkedText'};
    Object.defineProperty(n,'storyRange',{get:()=>({begin:mode==='partialStory'?1:0,end:n.text.length+1})});
    n.story={get length(){return n.text.length},
      getGlyph:i=>({isCharGlyph:mode!=='nonCharText'}),
      getGlyphAttRunsFrom:()=>({toArray:()=>n.split?[{begin:0,end:3,glyphAtts},{begin:3,end:n.text.length,glyphAtts:mode==='splitDrift'?{...glyphAtts,height:20}:glyphAtts}]:mode==='richText'?[{begin:0,end:1,glyphAtts},{begin:1,end:n.text.length,glyphAtts}]:[{begin:0,end:n.text.length,glyphAtts}]}),
      getParagraphAttRunsFrom:()=>({toArray:()=>[{begin:0,end:n.text.length,paragraphAtts}]})};
    n.setText=x=>{n.text=x;n.split=mode==='scriptSplit'||mode==='splitDrift';if(mode==='styleDrift')height=20;change()};
  }
  return n;
};
const root=makeNode('root','other'),layer=makeNode('Group','group',root),shape=makeNode('Shape','shape',layer),text=makeNode('Art text','artText',layer);
root.children={toArray:()=>[layer]};layer.children={toArray:()=>[shape,text]};
if(mode==='locked')shape.isLocked=true;
if(mode==='gradient')shape.brushFillInterface.fillDescriptor.fill={gradient:true};
if(mode==='hiddenParent')layer.isVisible=false;
const document={path:mode==='wrongTarget'?source+'-other.af':source,isOpen:true,isDirty:mode==='dirty'||mode==='dirtyDrift',isReadOnly:false,isEmbedded:false,
  sessionUuid:'11111111-1111-4111-8111-111111111111',persistentUuid:'22222222-2222-4222-8222-222222222222',history,dpi:96,
  widthPixels:mode==='largeCanvas'?6000:2,heightPixels:2,spreadCount:mode==='multiCanvas'?2:1,pageCount:1,hasArtboards:false,rootNode:root,
  executeCommand(cmd){
    if(!cmd||!cmd.node)throw Error('invalid command');
    if(cmd.type==='rename')cmd.node.userDescription=cmd.value;
    else if(cmd.type==='visible')cmd.node.isVisible=cmd.value;
    else if(cmd.type==='fill')cmd.node.brushFillInterface.fillDescriptor.fill=new SolidFill(cmd.value);
    else throw Error('unreviewed command');
    change();
  },
  saveAs(out){
    safeOut(out,'.af');fs.writeFileSync(out,'synthetic mock Affinity copy, not a native archive',{flag:'wx'});
    // Observed on real macOS Affinity: a lock file appears beside the document it has open.
    if(process.platform==='darwin')fs.writeFileSync(out+'~lock~','Lock fixture',{flag:'wx'});
    if(mode==='extraFile')fs.writeFileSync(path.join(path.dirname(out),'unexpected.txt'),'fixture',{flag:'wx'});
    this.path=out;this.isDirty=false;saveCount++;
  },
  export(out,opts,area,size){
    safeOut(out,'.png');
    if(opts.preset!=='PNG'||area!=='whole'||size!==null)throw Error('bad export request');
    fs.writeFileSync(out,mode==='badPng'?Buffer.from('invalid PNG'):png(),{flag:'wx'});
    if(mode==='extraFile')fs.writeFileSync(path.join(path.dirname(out),'unexpected.txt'),'fixture',{flag:'wx'});
    return {count:1,all:[{path:out,isSuccess:true,hasWarnings:mode==='warning'}]};
  }};
function change(){document.isDirty=true;history.position++;history.size++}
function safeOut(out,ext){
  const relative=path.relative(workspace,out);
  if(!relative||relative.startsWith('..')||path.isAbsolute(relative)||relative.split(path.sep).length!==2||path.extname(out)!==ext||fs.existsSync(out))throw Error('unsafe fixture output');
  const parent=path.dirname(out);
  if(!fs.statSync(parent).isDirectory()||fs.lstatSync(parent).isSymbolicLink())throw Error('unsafe fixture folder');
}
function crc(data){let c=0xffffffff;for(const b of data){c^=b;for(let i=0;i<8;i++)c=(c&1)?(c>>>1)^0xedb88320:c>>>1;}return (c^0xffffffff)>>>0;}
function chunk(type,data){const t=Buffer.from(type),n=Buffer.alloc(4),check=Buffer.alloc(4);n.writeUInt32BE(data.length);check.writeUInt32BE(crc(Buffer.concat([t,data])));return Buffer.concat([n,t,data,check]);}
function png(){
  const head=Buffer.alloc(13);head.writeUInt32BE(2,0);head.writeUInt32BE(2,4);head[8]=8;head[9]=2;
  const rows=Buffer.from([0,10,20,30,40,50,60,0,70,80,90,100,110,120]);
  return Buffer.concat([Buffer.from([137,80,78,71,13,10,26,10]),chunk('IHDR',head),chunk('IDAT',mode==='badDeflate'?Buffer.from([120,156,255,255,0,0,0,0]):zlib.deflateSync(rows)),chunk('IEND',Buffer.alloc(0))]);
}
const modules={
 '/document.js':{ErrorCode:{PERMISSION_DENIED:{value:7}},Document:{get current(){return document},get all(){return [document,{path:mode==='ambiguousTarget'?document.path:source+'-decoy.af',isOpen:true,get sessionUuid(){throw Error('decoy content must not be accessed')}}]}},FileExportOptions:{get allPresetNames(){return mode==='missingPreset'?['JPEG']:['PNG']},createWithPresetName:p=>({preset:p})},FileExportArea:{createForWholeDocument:()=> 'whole'}},
 '/commands.js':{DocumentCommand:{createSetDescription:(node,value)=>({type:'rename',node,value}),createSetVisibility:(node,value)=>({type:'visible',node,value}),createSetBrushFill:(node,value)=>({type:'fill',node,value})}},
 '/selections.js':{Selection:{create:(d,n)=>{if(d!==document)throw Error('wrong target');return n}}},
 '/colours.js':{Colour:{createRGBAuf:c=>[c.r,c.g,c.b,c.alpha].map(v=>Math.round(v*255))}},
 '/fills.js':{SolidFill},
 '/fs.js':{FileSystemApi:{exists:p=>{if(mode==='permissionDenied')throw Object.assign(Error('NOT_ALLOWED'),{errorCode:{value:7}});if(mode==='fsFailure')throw Object.assign(Error('IO'),{errorCode:{value:3}});if(mode==='fsUnknown')throw Error('IO');safeOut(p,path.extname(p));return fs.existsSync(p)},isDirectory:p=>fs.existsSync(p)&&fs.statSync(p).isDirectory()}}};
function fixedScript(code){
  const lines=code.split('\n');
  if(lines[0]!=="'use strict';"||lines.slice(6).join('\n').trimEnd()!==trusted)throw Error('unexpected script');
  function val(i,n){const p='const '+n+'=';if(!lines[i].startsWith(p)||!lines[i].endsWith(';'))throw Error('prologue');return JSON.parse(lines[i].slice(p.length,-1))}
  const target=val(1,'TARGET'),mark=val(2,'MARK'),expected=val(3,'EXPECTED'),op=val(4,'OP'),params=val(5,'PARAMS');
  if(typeof target!=='string'||!target.startsWith(workspace+path.sep)||!/^AFFINITY_CLI_[a-f0-9]{32}:$/.test(mark)||
    !(expected===null||typeof expected==='string'&&expected.length<=192*1024)||!['layers inspect','doc save-copy','doc export-png','doc render','layer rename','layer visibility','shape fill','text replace'].includes(op))
    throw Error('fixture prologue refused');
  if(expected===null&&op==='doc save-copy'&&mode==='dirtyDrift'&&++savePreviews===2)shape.x+=1; if(expected!==null&&mode==='staleApply'){history.position++;history.size++}
  let output=[];
  const safe="'use strict';\nconst TARGET="+JSON.stringify(target)+";\nconst MARK="+JSON.stringify(mark)+";\nconst EXPECTED="+JSON.stringify(expected)+";\nconst OP="+JSON.stringify(op)+";\nconst PARAMS="+JSON.stringify(params)+";\n"+trusted;
  vm.runInNewContext(safe,{require:k=>{if(!Object.hasOwn(modules,k))throw Error('module refused');return modules[k]},console:{log:s=>output.push(String(s))}},{timeout:1500});
  if(output.length!==1)throw Error('missing structured record');
  return {content:[{type:'text',text:output[0]}],isError:false};
}
// A 2x2 synthetic red JPEG. 'renderLarge' pads it with comment segments beyond the normal reply limit.
const jpeg=Buffer.from('/9j/4AAQSkZJRgABAgAAAQABAAD/2wBDAAgEBAQEBAUFBQUFBQYGBgYGBgYGBgYGBgYHBwcICAgHBwcGBgcHCAgICAkJCQgICAgJCQoKCgwMCwsODg4RERT/xABNAAEBAAAAAAAAAAAAAAAAAAAABgEBAQEAAAAAAAAAAAAAAAAAAAYHEAEAAAAAAAAAAAAAAAAAAAAAEQEAAAAAAAAAAAAAAAAAAAAA/8AAEQgAAgACAwESAAISAAMSAP/aAAwDAQACEQMRAD8AixJjfx//2Q==','base64');
function rendered(args){
  if(Object.keys(args).length!==2||args.document_session_uuid!==document.sessionUuid||args.spread_index!==0)throw Error('unexpected render request');
  if(mode==='renderRefused')return {content:[{type:'text',text:'Spread index out of bounds.'}],isError:true};
  if(mode==='renderDrift'){history.position++;history.size++}
  let b=jpeg,mimeType='image/jpeg';
  if(mode==='renderPng'){b=png();mimeType='image/png'}
  if(mode==='renderFakeJpeg')b=png();
  if(mode==='renderTruncated')b=jpeg.subarray(0,jpeg.length-2);
  if(mode==='renderTrailing')b=Buffer.concat([jpeg,Buffer.from('extra')]);
  if(mode==='renderLarge'){const c=Buffer.alloc(65002,65);c[0]=255;c[1]=254;c.writeUInt16BE(65000,2);b=Buffer.concat([jpeg.subarray(0,2),...Array(20).fill(c),jpeg.subarray(2)])}
  const image={type:'image',mimeType,data:mode==='renderBadBase64'?'!!!!':b.toString('base64')};
  return {content:mode==='renderTwo'?[image,image]:[image],isError:false};
}
function renderTool(){return mode==='renderMissing'?[]:[{name:'render_spread',inputSchema:{type:'object',required:['document_session_uuid','spread_index'],
  properties:{document_session_uuid:{type:'string'},spread_index:{type:mode==='renderSchema'?'string':'number'}}}}]}
function schema(key){return {type:'object',properties:{[key]:{type:'string'}},required:[key],additionalProperties:false}}
const server=http.createServer((req,res)=>{
  if(req.method==='GET'&&req.url==='/sse'){
    const id=crypto.randomBytes(10).toString('hex');const s={response:res,stage:0};sessions.set(id,s);
    res.writeHead(200,{'Content-Type':'text/event-stream','Cache-Control':'no-cache'});res.flushHeaders();
    res.write('event: endpoint\ndata: /messages?session='+id+'\n\n');res.on('close',()=>sessions.delete(id));return;
  }
  const m=/^\/messages\?session=([a-f0-9]+)$/.exec(req.url);
  if(req.method!=='POST'||!m||!sessions.has(m[1]))return res.writeHead(404).end();
  const s=sessions.get(m[1]);let body='';req.on('data',c=>{body+=c;if(body.length>512*1024)req.destroy()});
  req.on('end',()=>{
    let j;try{j=JSON.parse(body)}catch{return res.writeHead(400).end()}
    let result;
    if(s.stage===0&&j.method==='initialize'){s.stage++;result={protocolVersion:'2025-11-25',serverInfo:{name:'Affinity workflow fixture',version:'mock'},capabilities:{tools:{}}}}
    else if(s.stage===1&&j.method==='notifications/initialized'){s.stage++;return res.writeHead(202).end()}
    else if(s.stage===2&&j.method==='tools/list'){s.stage++;result={tools:[{name:'read_sdk_documentation_topic',inputSchema:schema('filename')},{name:'execute_script',inputSchema:schema('script')},...renderTool()]}}
    else if(s.stage===3&&j.method==='tools/call'&&j.params.name==='read_sdk_documentation_topic'&&j.params.arguments.filename==='preamble'){s.stage++;result={content:[{type:'text',text:'Synthetic fixture preamble'}],isError:false}}
    else if(s.stage>=4&&j.method==='tools/call'&&j.params.name==='execute_script'&&Object.keys(j.params.arguments).length===1){
      s.stage++;try{result=fixedScript(j.params.arguments.script)}catch{result={content:[{type:'text',text:'fixture source refused'}],isError:true}};
    }else if(s.stage>=5&&j.method==='tools/call'&&j.params.name==='render_spread'){
      s.stage++;try{result=rendered(j.params.arguments)}catch{result={content:[{type:'text',text:'fixture render refused'}],isError:true}};
    }else{return res.writeHead(403).end()}
    res.writeHead(202).end();s.response.write('event: message\ndata: '+JSON.stringify({jsonrpc:'2.0',id:j.id,result})+'\n\n');
  });
});
server.listen(0,'127.0.0.1',()=>console.log(server.address().port));
