// Fixed SDK recipe; only validated JSON declarations are prepended by the CLI.
const {Document, ErrorCode, FileExportOptions, FileExportArea}=require('/document.js');
const {DocumentCommand}=require('/commands.js');
const {Selection}=require('/selections.js');
const {Colour}=require('/colours.js');
const {SolidFill}=require('/fills.js');
(function(){
  const norm=v=>typeof v==='string'?v.replace(/\\/g,'/'):'';
  const fail=code=>{throw new Error('AFFCLI:'+code)};
  const emit=v=>console.log(MARK+JSON.stringify(v));
  let attempted=false;
  // The host reports a refused file or network access as an SDK error code, either plain or wrapped in {value}.
  const plain=v=>v&&v.value!==undefined?v.value:v;
  const denied=e=>{const code=plain(e&&e.errorCode),refused=plain(ErrorCode&&ErrorCode.PERMISSION_DENIED);return code!=null&&code===refused;};
  function finite(v){return typeof v==='number'&&Number.isFinite(v);}
  function base(d){
    if(!d||!d.isOpen)fail('no_document');
    if(norm(d.path)!==norm(TARGET))fail('target_mismatch');
    // Path-only duplicate check: no other document's identity/content is queried or returned.
    const all=Document.all;
    if(!Array.isArray(all)||all.length>64||all.filter(x=>x&&x.isOpen&&norm(x.path).toLowerCase()===norm(TARGET).toLowerCase()).length!==1)fail('ambiguous_target');
    const s={sessionUuid:d.sessionUuid,persistentUuid:d.persistentUuid,historyPosition:d.history.position,historySize:d.history.size,
      dirty:d.isDirty,readOnly:d.isReadOnly,embedded:d.isEmbedded,dpi:d.dpi};
    if(typeof s.sessionUuid!=='string'||typeof s.persistentUuid!=='string'||!Number.isSafeInteger(s.historyPosition)||
       !Number.isSafeInteger(s.historySize)||typeof s.dirty!=='boolean'||typeof s.readOnly!=='boolean'||typeof s.embedded!=='boolean'||!finite(s.dpi))fail('sdk_state_invalid');
    return s;
  }
  function kind(n){return n.isShapeNode===true?'shape':n.isArtTextNode===true?'artText':n.isTextNode===true?'text':n.isGroupNode===true?'group':'other';}
  function readName(n){try{const v=n.userDescription;return typeof v==='string'&&v.length<=512?v:null}catch{return null}}
  function readVisible(n){try{return typeof n.isVisible==='boolean'?n.isVisible:null}catch{return null}}
  function children(n){const rows=n.children.toArray();if(rows.length>256)fail('tree_limit');return rows;}
  function entry(n,path){return {path:path,kind:kind(n),name:readName(n),visible:readVisible(n),editable:n.isEditable===true,locked:n.isLocked!==false,children:children(n).length};}
  function tree(d){
    const rows=[];
    function visit(parent,path,depth){
      if(depth>16)fail('tree_limit');
      children(parent).forEach((node,i)=>{
        const next=path.concat([i]);if(rows.length>=256)fail('tree_limit');rows.push(entry(node,next.join('/')));visit(node,next,depth+1);
      });
    }visit(d.rootNode,[],1);return rows;
  }
  function at(d,path){
    let n=d.rootNode;
    for(const i of path.split('/').map(Number)){const rows=children(n);if(!Number.isSafeInteger(i)||i<0||i>=rows.length)fail('node_missing');n=rows[i];}
    return n;
  }
  function editable(n){if(kind(n)==='other'||n.isEditable!==true||n.isLocked!==false)fail('node_unsupported');}
  function color(n){
    const fill=n.brushFillInterface.fillDescriptor.fill;
    if(!(fill instanceof SolidFill))fail('node_unsupported');
    const rgb=fill.colour.rgba8;
    if(!rgb||![rgb.r,rgb.g,rgb.b,rgb.alpha].every(v=>Number.isSafeInteger(v)&&v>=0&&v<=255))fail('sdk_state_invalid');
    return [rgb.r,rgb.g,rgb.b,rgb.alpha];
  }
  // Saving explicitly authorised unsaved edits binds extra observable state without claiming a pixel snapshot.
  function observe(d){
    const rows=[];
    for(const e of tree(d)){
      const n=at(d,e.path),item={path:e.path,kind:e.kind,centre:null,solidRgba:null,artText:null};
      if(e.kind==='shape'||e.kind==='artText'||e.kind==='text'){
        const c=n.getSpreadBaseBox().centre;
        if(!finite(c.x)||!finite(c.y)||Math.abs(c.x)>1e7||Math.abs(c.y)>1e7)fail('sdk_state_invalid');
        item.centre=[c.x,c.y];
      }
      if(e.kind==='shape'){try{item.solidRgba=color(n)}catch{item.solidRgba=null}}
      if(e.kind==='artText'){
        if(typeof n.text!=='string'||n.text.length>4096)fail('tree_limit');
        item.artText=n.text;
      }
      rows.push(item);
    }
    return rows;
  }  // Limit the editing contract to genuinely single-run, unlinked, ordinary-character art text.
  // The documented split-story model has shared stories and separate glyph/paragraph runs.
  // afterEdit: Affinity may split one style into adjacent runs by writing system (for example Chinese and Latin).
  function simpleText(n,afterEdit){
    if(kind(n)!=='artText'||typeof n.text!=='string'||n.text.length<1||n.text.length>4096||
       /[\u0000-\u001f\u007f\ufffc\u2028\u2029]/.test(n.text)||!n.story||!n.storyInterface||
       n.storyInterface.isMultiFrameTextFlow!==false)fail('node_unsupported');
    // Real Affinity counts the closing paragraph mark in the range but not in the story length.
    const story=n.story,range=n.storyRange;
    if(!Number.isSafeInteger(story.length)||story.length<1||story.length>4096||!range||range.begin!==0||
       range.end!==story.length&&range.end!==story.length+1)fail('node_unsupported');
    const g=story.getGlyphAttRunsFrom(0).toArray(),p=story.getParagraphAttRunsFrom(0).toArray();
    if(g.length<1||g.length>(afterEdit?512:1)||p.length!==1||p[0].begin!==0||p[0].end!==story.length||
       g.some((r,i)=>r.begin!==(i?g[i-1].end:0))||g[g.length-1].end!==story.length)fail('node_unsupported');
    for(let i=0;i<story.length;i++){const glyph=story.getGlyph(i);if(!glyph||glyph.isCharGlyph!==true)fail('node_unsupported');}
    const styles=g.map(r=>runStyle(r.glyphAtts,p[0].paragraphAtts)),first=JSON.stringify(styles[0]);
    if(styles.some(s=>JSON.stringify(s)!==first))fail('node_unsupported');
    return styles[0];
  }
  function runStyle(a,b){
    const fill=a.brushFill.fill;
    if(!(fill instanceof SolidFill))fail('node_unsupported');
    const rgb=fill.colour.rgba8;
    const style={font:a.font.postscriptName,family:a.font.familyName,glyphStyle:a.styleName,paragraphStyle:b.styleName,
      height:a.height,spacing:a.characterSpacing,scaleX:a.scaleX,scaleY:a.scaleY,align:b.alignXType.value,
      left:b.leftIndent,right:b.rightIndent,spaceBefore:b.spaceBefore,spaceAfter:b.spaceAfter,
      brush:[rgb.r,rgb.g,rgb.b,rgb.alpha]};
    if(![style.font,style.family,style.glyphStyle,style.paragraphStyle].every(v=>typeof v==='string'&&v.length<=256)||
       ![style.height,style.spacing,style.scaleX,style.scaleY,style.align,style.left,style.right,style.spaceBefore,style.spaceAfter].every(finite)||
       !style.brush.every(v=>Number.isSafeInteger(v)&&v>=0&&v<=255))fail('node_unsupported');
    return style;
  }  function metadata(d,operation){
    const s=base(d);
    if(operation==='layers inspect'||operation==='doc save-copy'||operation==='doc export-png')s.layers=tree(d);
    if(operation==='doc save-copy'&&(s.readOnly||s.embedded||s.dirty&&!PARAMS.includeUnsaved))fail('document_dirty');
    if(operation==='doc save-copy'&&s.dirty)s.observed=observe(d);
    if(operation==='doc render'){
      // Rendering changes nothing, so unsaved documents are allowed. Pixel sizes are informative and may be unavailable.
      const pixels=k=>{try{const v=d[k];return finite(v)&&v>=1&&v<=1e7?v:null}catch{return null}};
      const spreads=d.spreadCount;
      if(!Number.isSafeInteger(spreads)||spreads<1||spreads>10000)fail('sdk_state_invalid');
      if(PARAMS.spread>=spreads)fail('spread_missing');
      s.canvas={width:pixels('widthPixels'),height:pixels('heightPixels'),spreads,spread:PARAMS.spread};
    }
    if(operation==='doc export-png'){
      if(s.dirty||s.embedded)fail('document_dirty');
      const w=d.widthPixels,h=d.heightPixels,spreads=d.spreadCount,pages=d.pageCount,artboards=d.hasArtboards;
      if(!finite(w)||!finite(h)||w<1||h<1||w>4096||h>4096||spreads!==1||!Number.isSafeInteger(pages)||pages<0||pages>1||artboards!==false)fail('not_single_canvas');
      const presets=FileExportOptions.allPresetNames;
      if(!Array.isArray(presets)||!presets.includes(PARAMS.preset))fail('preset_missing');
      s.canvas={width:w,height:h,spreads,pages,artboards,preset:PARAMS.preset};
    }
    if(operation.startsWith('layer ')||operation==='shape fill'||operation==='text replace'){
      if(s.dirty||s.readOnly||s.embedded)fail('document_dirty');
      const n=at(d,PARAMS.node);editable(n);s.node=entry(n,PARAMS.node);
      if(operation==='layer rename'){
        if(s.node.name===null)fail('node_unsupported');s.value=s.node.name;
      }else if(operation==='layer visibility'){
        if(s.node.visible===null)fail('node_unsupported');
        if(PARAMS.visible===true&&n.parent&&!n.parent.isSameNode(d.rootNode)&&readVisible(n.parent)!==true)fail('node_unsupported');
        s.value=s.node.visible;
      }else if(operation==='shape fill'){
        if(kind(n)!=='shape')fail('node_unsupported');s.value=color(n);
      }else if(operation==='text replace'){
        s.textStyle=simpleText(n);s.value=n.text;
      }
    }
    return s;
  }
  try{
    const d=Document.current,snap=metadata(d,OP);
    if(EXPECTED===null){emit({ok:true,snapshotJson:JSON.stringify(snap)});return;}
    if(JSON.stringify(snap)!==EXPECTED)fail('state_changed');
    if(OP==='doc save-copy'||OP==='doc export-png'){
      const {FileSystemApi}=require('/fs.js');
      if(FileSystemApi.exists(PARAMS.output)!==false)fail('output_exists');
      if(FileSystemApi.isDirectory(PARAMS.outputDir)!==true)fail('permission_denied');
      if(JSON.stringify(metadata(Document.current,OP))!==EXPECTED)fail('state_changed');
      attempted=true;
      if(OP==='doc save-copy'){
        d.saveAs(PARAMS.output);
        const current=Document.current;
        if(!current||norm(current.path)!==norm(PARAMS.output)||current.isDirty!==false)fail('output_uncertain');
        emit({ok:true,operation:OP,output:PARAMS.output,clean:true});
      }else{
        const opts=FileExportOptions.createWithPresetName(PARAMS.preset),area=FileExportArea.createForWholeDocument();
        const records=d.export(PARAMS.output,opts,area,null);
        if(!records||records.count!==1||!Array.isArray(records.all)||records.all.length!==1)fail('output_uncertain');
        const item=records.all[0];
        if(item.isSuccess!==true||item.hasWarnings!==false||norm(item.path)!==norm(PARAMS.output))fail('output_uncertain');
        if(norm(d.path)!==norm(TARGET)||d.isDirty!==false)fail('output_uncertain');
        emit({ok:true,operation:OP,output:PARAMS.output,clean:true});
      }return;
    }
    const n=at(d,PARAMS.node);editable(n);
    const sel=Selection.create(d,n);
    let command=null;
    if(OP==='layer rename')command=DocumentCommand.createSetDescription(sel,PARAMS.name);
    else if(OP==='layer visibility')command=DocumentCommand.createSetVisibility(sel,PARAMS.visible);
    else if(OP==='shape fill'){
      const c=PARAMS.rgb;
      command=DocumentCommand.createSetBrushFill(sel,Colour.createRGBAuf({r:c[0]/255,g:c[1]/255,b:c[2]/255,alpha:1}));
    }else if(OP!=='text replace')fail('node_unsupported');
    if(JSON.stringify(metadata(Document.current,OP))!==EXPECTED)fail('state_changed');
    attempted=true;
    if(OP==='text replace')n.setText(PARAMS.text);else d.executeCommand(command);
    const current=Document.current;
    if(!current||norm(current.path)!==norm(TARGET)||current.sessionUuid!==snap.sessionUuid||current.isDirty!==true)fail('mutation_uncertain');
    const changed=at(current,PARAMS.node);
    let result;
    if(OP==='layer rename'){result=readName(changed);if(result!==PARAMS.name)fail('mutation_uncertain');}
    else if(OP==='layer visibility'){result=readVisible(changed);if(result!==PARAMS.visible)fail('mutation_uncertain');}
    else if(OP==='shape fill'){result=color(changed);if(JSON.stringify(result)!==JSON.stringify(PARAMS.rgb.concat([255])))fail('mutation_uncertain');}
    else {result=changed.text;const style=simpleText(changed,true);if(result!==PARAMS.text||JSON.stringify(style)!==JSON.stringify(snap.textStyle))fail('mutation_uncertain');emit({ok:true,operation:OP,value:result,dirty:true,textStyle:style});return;}
    emit({ok:true,operation:OP,value:result,dirty:true});
  }catch(e){
    const text=e&&typeof e.message==='string'?e.message:'';
    emit({ok:false,code:attempted?(OP.startsWith('doc ')?'output_uncertain':'mutation_uncertain'):text.startsWith('AFFCLI:')?text.slice(7):denied(e)?'permission_denied':'sdk_exception'});
  }
})();
