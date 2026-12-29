$ErrorActionPreference='Stop'
$root=(Get-Item -LiteralPath (Split-Path -Parent $PSScriptRoot)).FullName;$exe=Join-Path $root $(if($IsMacOS){'affinity'}else{'affinity.exe'})
$artifact=Join-Path $root '.artifacts';$runs=Join-Path $artifact 'tests'
foreach($dir in @($root,$artifact,$runs)){
 if(Test-Path -LiteralPath $dir){$i=Get-Item -LiteralPath $dir -Force;if(!$i.PSIsContainer -or ($i.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unsafe workflow test directory'}}
 else{[void][IO.Directory]::CreateDirectory($dir)}
}
$work=Join-Path $runs ('workflow-'+[Guid]::NewGuid().ToString('N'));[void][IO.Directory]::CreateDirectory($work)
$enc=[Text.UTF8Encoding]::new($false);$c=if($IsMacOS){$null}else{Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'}
if(!$IsMacOS -and !(Test-Path -LiteralPath $c)){$c=Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'}
$fixture=Join-Path $work 'workflow-fixture.exe'
$src='App.cs','SafeIO.cs','Assets.cs','Products.cs','McpOwner.cs','McpWire.cs','NativeOps.cs','WorkflowOps.cs','V2Batch.cs','CommandInfo.cs','tests\WorkflowFixture.cs'|ForEach-Object{Join-Path $root $_}
if($IsMacOS){& (Join-Path $root 'build.sh') --fixture WorkflowFixture $fixture|Out-Null}else{& $c /nologo /target:exe /main:WorkflowFixture /r:System.Core.dll /r:System.Xml.dll /r:System.Xml.Linq.dll /r:System.Web.Extensions.dll ("/out:"+$fixture) ("/resource:"+(Join-Path $root "Workflow.js")+",Affinity.Workflow.js") $src}
if($LASTEXITCODE -ne 0){throw 'Workflow fixture compilation failed'}
$doc=Join-Path $work 'synthetic source.af';[IO.File]::WriteAllText($doc,'synthetic no-native-content',$enc)
$sourceHash=(Get-FileHash -LiteralPath $doc).Hash
$decoy=$doc+"-decoy.af";[IO.File]::WriteAllText($decoy,"synthetic unrelated decoy",$enc);$decoyHash=(Get-FileHash -LiteralPath $decoy).Hash
$template=Join-Path $work 'trusted-workflow.js';$js=(& $fixture template $doc)-join ([string][char]10)
if($LASTEXITCODE -ne 0){throw 'Trusted body generation failed'};[IO.File]::WriteAllText($template,$js,$enc)
$script:passed=@()
function Check([string]$name,[bool]$ok){if(!$ok){throw ('FAILED: '+$name)};$script:passed+=@($name)}
function Call([string]$file,[string[]]$arguments,[int]$expected=0){
 $i=[Diagnostics.ProcessStartInfo]::new();$i.FileName=$file;$i.WorkingDirectory=$work
 $i.Arguments=($arguments|ForEach-Object {'"'+$_+'"'}) -join ' '
 $i.UseShellExecute=$false;$i.CreateNoWindow=$true;$i.RedirectStandardOutput=$true;$i.RedirectStandardError=$true;$i.StandardOutputEncoding=$enc;$i.StandardErrorEncoding=$enc
 $i.EnvironmentVariables.Remove('ADOBE_MAX_INTERACTION')
 $p=[Diagnostics.Process]::Start($i);$out=$p.StandardOutput.ReadToEndAsync();$err=$p.StandardError.ReadToEndAsync()
 try{if(!$p.WaitForExit(20000)){$p.Kill();throw 'Workflow fixture timeout'}
 if($p.ExitCode -ne $expected){throw "Exit $($p.ExitCode) expected $expected : $arguments - $($err.Result) $($out.Result)"}
 if($expected -eq 0){if($err.Result.Trim()){throw $err.Result};return $out.Result|ConvertFrom-Json}
 if($out.Result.Trim()){throw 'Unexpected error stdout'};return $err.Result|ConvertFrom-Json
 }finally{$p.Dispose()}
}
function BeginMock([string]$mode){
 $i=[Diagnostics.ProcessStartInfo]::new();$i.FileName=(Get-Command node -ErrorAction Stop).Source;$i.WorkingDirectory=$work
 $i.Arguments='"'+(Join-Path $PSScriptRoot 'workflow-mock.js')+'" '+$mode+' "'+$doc+'" "'+$template+'"'
 $i.UseShellExecute=$false;$i.CreateNoWindow=$true;$i.RedirectStandardOutput=$true;$i.RedirectStandardError=$true
 $p=[Diagnostics.Process]::Start($i)
 try{$ready=$p.StandardOutput.ReadLineAsync();if(!$ready.Wait(4000)){throw 'Workflow mock bind timed out'};$port=0
 if(![int]::TryParse($ready.Result,[ref]$port) -or $port -lt 1 -or $port -gt 65535){throw 'Workflow mock failed to bind'}
 return [pscustomobject]@{process=$p;endpoint=('http://127.0.0.1:'+$port+'/sse')}
 }catch{if(!$p.HasExited){$p.Kill();[void]$p.WaitForExit(3000)};$p.Dispose();throw}
}
function EndMock($mock){if(!$mock.process.HasExited){$mock.process.Kill();[void]$mock.process.WaitForExit(3000)};$mock.process.Dispose()}
function Native($mock,[string]$target,[string]$op,[string[]]$opts=@(),[int]$code=0,[string]$hash=''){
 $argsList=@($mock.endpoint,$target,$op)+$opts;if($hash){$argsList+=@('--approve',$hash)};return Call $fixture $argsList $code
}
function OutArgs([string]$name){return @('--workspace',$work,'--out',$name)}
$offline=Call $exe @('layers','inspect','--document',$doc);Check 'offline layer request preview' ($offline.preview -and !$offline.hostContacted)
$sv=Call $exe (@('doc','save-copy','--document',$doc)+(OutArgs 'preview-only/copy.af'));Check 'save-copy preview reserves nothing' ($sv.preview -and !(Test-Path -LiteralPath (Join-Path $work 'preview-only')))
Check 'new folder required' ((Call $exe (@('doc','save-copy','--document',$doc)+(OutArgs 'copy.af')) 2).code -eq 'invalid_output')
Check 'wrong export extension refused' ((Call $exe (@('doc','export-png','--document',$doc)+(OutArgs 'bad/x.jpg')) 2).code -eq 'invalid_output')
Check 'invalid node path refused' ((Call $exe @('layer','rename','--document',$doc,'--node','../0','--name','Name') 2).code -eq 'invalid_node')
Check 'invalid RGB color refused' ((Call $exe @('shape','fill','--document',$doc,'--node','0/0','--color','BAD') 2).code -eq 'invalid_argument')
Check 'V2 native workflow refused' ((Call $exe @('layers','inspect','--document',$doc,'--product','photo2') 2).code -eq 'unsupported')
Check 'workflow apply needs approved hash' ((Call $exe (@('doc','save-copy','--document',$doc,'--apply','--connect')+(OutArgs 'unapproved/copy.af')) 2).code -eq 'plan_not_approved')
Check 'headless prohibits workflow host contact' ((Call $exe @('layers','inspect','--document',$doc,'--connect','--headless') 2).code -eq 'interaction_blocked')
$m=BeginMock 'success'
try {
 $x=Call $exe @('layers','inspect','--document',$doc,'--connect','--endpoint',$m.endpoint) 2;Check 'real CLI refuses workflow mock owner' ($x.code -eq 'not_affinity_listener' -and !$x.hostContacted)
 $layers=Native $m $doc 'layers inspect';Check 'layer tree metadata synthetic' ($layers.result.snapshot.layers.Count -eq 3 -and $layers.result.snapshot.layers[1].path -eq '0/0' -and !$layers.delivered)
 $opts=@('--node','0/0','--name','Renamed shape')
 $p=Native $m $doc 'layer rename' $opts;Check 'rename preview is state-bound without mutation' ($p.result.planHash.Length -eq 64 -and !$p.delivered)
 $e=Native $m $doc 'layer rename' $opts 2 ('0'*64);Check 'rename wrong approval refused' ($e.code -eq 'plan_not_approved' -and !$e.delivered)
 $a=Native $m $doc 'layer rename' $opts 0 $p.result.planHash.Substring(0,12);Check 'rename updates mock SDK once' ($a.delivered -and $a.result.resultValue -eq 'Renamed shape' -and !$a.result.saved)
 $e=Native $m $doc 'doc save-copy' (OutArgs 'dirty-refused/copy.af') 2;Check 'dirty save requires separate explicit include-unsaved' ($e.code -eq 'native_document_dirty' -and !$e.delivered)
 $saveOpts=(OutArgs 'closed-loop-copy/copy.af')+@('--include-unsaved')
 $p=Native $m $doc 'doc save-copy' $saveOpts;Check 'save-copy plan includes unsaved edit, no folder yet' ($p.result.snapshot.dirty -and !$p.delivered -and !(Test-Path -LiteralPath (Join-Path $work 'closed-loop-copy')))
 $a=Native $m $doc 'doc save-copy' $saveOpts 0 $p.result.planHash
 $copy=$a.result.outputs[0];Check 'mock save-copy preserved original and verified new file' ($a.delivered -and (Test-Path -LiteralPath $copy) -and $a.result.originalSha256 -eq $sourceHash -and (Get-FileHash -LiteralPath $doc).Hash -eq $sourceHash)
 $exportOpts=OutArgs 'closed-loop-export/output.png'
 $p=Native $m $copy 'doc export-png' $exportOpts;Check 'newly saved mock document is current and export plan is small clean canvas' ($p.result.snapshot.canvas.width -eq 2 -and !$p.result.snapshot.dirty -and !$p.delivered)
 $a=Native $m $copy 'doc export-png' $exportOpts 0 $p.result.planHash
 Check 'mock read/edit/save/export closure with real PNG structural file verification' ($a.delivered -and $a.result.completion.stage -eq 'verified' -and $a.result.outputVerification.png.crcVerified -and $a.result.outputVerification.png.deflateVerified -and $a.result.outputVerification.png.width -eq 2 -and !$a.result.outputVerification.png.visualVerified)
}finally{EndMock $m}
foreach($case in @(
 @{op='layer visibility';opts=@('--node','0/0','--visible','false');wanted=$false},
 @{op='shape fill';opts=@('--node','0/0','--color','AA22CC');wanted=@(170,34,204,255)},
 @{op='text replace';opts=@('--node','0/1','--text','New title');wanted='New title'}
)){
 $m=BeginMock 'success'
 try{$p=Native $m $doc $case.op $case.opts;$a=Native $m $doc $case.op $case.opts 0 $p.result.planHash;Check ($case.op+' fixed SDK mutation') ($a.delivered -and (($a.result.resultValue|ConvertTo-Json -Compress) -eq ($case.wanted|ConvertTo-Json -Compress))) }finally{EndMock $m}
}
$m=BeginMock 'success'
try{$opts=@('--node','0/0','--name','Shape');$p=Native $m $doc 'layer rename' $opts;$a=Native $m $doc 'layer rename' $opts 0 $p.result.planHash;Check 'no-op layer edit sends no mutation' ($p.result.noChange -and !$a.delivered)}finally{EndMock $m}
foreach($case in @(
 @{mode='wrongTarget';op='layers inspect';opts=@();code='native_target_mismatch'},@{mode='ambiguousTarget';op='layers inspect';opts=@();code='native_ambiguous_target'},
 @{mode='locked';op='layer rename';opts=@('--node','0/0','--name','X');code='native_node_unsupported'},
 @{mode='gradient';op='shape fill';opts=@('--node','0/0','--color','112233');code='native_node_unsupported'},
 @{mode='hiddenParent';op='layer visibility';opts=@('--node','0/0','--visible','true');code='native_node_unsupported'},
 @{mode='multiCanvas';op='doc export-png';opts=(OutArgs 'multi/out.png');code='native_not_single_canvas'},
 @{mode='largeCanvas';op='doc export-png';opts=(OutArgs 'large/out.png');code='native_not_single_canvas'},
 @{mode='missingPreset';op='doc export-png';opts=(OutArgs 'preset/out.png');code='native_preset_missing'}
)){
 $m=BeginMock $case.mode;try{$e=Native $m $doc $case.op $case.opts 2;Check ($case.mode+' rejected') ($e.code -eq $case.code -and !$e.delivered)}finally{EndMock $m}
}
$m=BeginMock 'success'
try{
 $opts=OutArgs 'conflict/copy.af';$p=Native $m $doc 'doc save-copy' $opts
 $d=Join-Path $work 'conflict';[void][IO.Directory]::CreateDirectory($d);$sentinel=Join-Path $d 'copy.af';[IO.File]::WriteAllText($sentinel,'do not overwrite',$enc)
 $e=Native $m $doc 'doc save-copy' $opts 2 $p.result.planHash;Check 'existing output directory collision refuses without overwrite' ($e.code -eq 'output_exists' -and !$e.delivered -and [IO.File]::ReadAllText($sentinel) -eq 'do not overwrite')
}finally{EndMock $m}
$m=BeginMock 'staleApply'
try{$opts=@('--node','0/0','--name','Changed');$p=Native $m $doc 'layer rename' $opts;$e=Native $m $doc 'layer rename' $opts 2 $p.result.planHash;Check 'host checks bound state again immediately before edit' ($e.code -eq 'native_state_changed' -and $e.delivered)}finally{EndMock $m}
foreach($case in @(
 @{mode='badPng';code='invalid_png'},
 @{mode='badDeflate';code='invalid_png'},
 @{mode='extraFile';code='native_output_uncertain'},
 @{mode='warning';code='native_output_uncertain'},
 @{mode='permissionDenied';code='native_permission_denied'},
 @{mode='fsFailure';code='native_sdk_exception'},
 @{mode='fsUnknown';code='native_sdk_exception'}
)){
 $m=BeginMock $case.mode
 try{$opts=OutArgs ($case.mode+'/output.png');$p=Native $m $doc 'doc export-png' $opts;$e=Native $m $doc 'doc export-png' $opts 2 $p.result.planHash;Check ($case.mode+' refuses false export success, preserve output directory') ($e.code -eq $case.code -and $e.delivered -and (Test-Path -LiteralPath (Join-Path $work $case.mode)))}finally{EndMock $m}
}
$m=BeginMock 'extraFile'
try{$opts=OutArgs 'extra-save/copy.af';$p=Native $m $doc 'doc save-copy' $opts;$e=Native $m $doc 'doc save-copy' $opts 2 $p.result.planHash;Check 'unexpected file beside a saved copy is still refused' ($e.code -eq 'native_output_uncertain' -and $e.delivered)}finally{EndMock $m}
$pictures=[Environment]::GetFolderPath('MyPictures')
$v=Call $exe @('doc','render','--document',$doc,'--out','affinity-test-preview-only/image.jpg')
Check 'render defaults to the Windows Pictures folder, preview writes nothing' ($v.preview -and $v.outputs[0] -eq (Join-Path $pictures 'affinity-test-preview-only\image.jpg') -and !(Test-Path -LiteralPath (Join-Path $pictures 'affinity-test-preview-only')))
$v=Call $exe (@('doc','render','--document',$doc)+(OutArgs 'chosen/image.jpg'));Check 'explicit workspace overrides the default' ($v.outputs[0] -eq (Join-Path $work 'chosen\image.jpg'))
Check 'render refuses a non-JPEG name' ((Call $exe (@('doc','render','--document',$doc)+(OutArgs 'bad/x.png')) 2).code -eq 'invalid_output')
Check 'render refuses an invalid spread' ((Call $exe (@('doc','render','--document',$doc,'--spread','x')+(OutArgs 'bad/x.jpg')) 2).code -eq 'invalid_argument')
Check 'render apply needs approved hash' ((Call $exe (@('doc','render','--document',$doc,'--apply','--connect')+(OutArgs 'bad/x.jpg')) 2).code -eq 'plan_not_approved')
foreach($mode in 'success','dirty','renderLarge'){
 $m=BeginMock $mode
 try{$opts=OutArgs ('render-'+$mode+'/image.jpg');$dir=Join-Path $work ('render-'+$mode);$p=Native $m $doc 'doc render' $opts
 Check ($mode+' render preview reserves nothing') (!$p.delivered -and !(Test-Path -LiteralPath $dir) -and $p.result.snapshot.dirty -eq ($mode -eq 'dirty'))
 $e=Native $m $doc 'doc render' $opts 2 ('0'*64);Check ($mode+' render wrong approval refused') ($e.code -eq 'plan_not_approved' -and !(Test-Path -LiteralPath $dir))
 $a=Native $m $doc 'doc render' $opts 0 $p.result.planHash;$out=$a.result.outputs[0]
 Check ($mode+' render written by the CLI, document untouched') (!$a.delivered -and $a.result.mutationsSubmitted -eq 0 -and $a.result.outputVerification.width -eq 2 -and $a.result.outputVerification.height -eq 2 -and (Get-FileHash -LiteralPath $out).Hash -eq $a.result.outputVerification.sha256 -and @(Get-ChildItem -LiteralPath $dir -Force).Count -eq 1)
 $e=Native $m $doc 'doc render' $opts 2 $p.result.planHash;Check ($mode+' render never overwrites') ($e.code -eq 'output_exists')}finally{EndMock $m}
}
foreach($case in @(
 @{mode='renderRefused';code='render_refused'},@{mode='renderPng';code='render_reply_invalid'},@{mode='renderFakeJpeg';code='render_reply_invalid'},
 @{mode='renderTruncated';code='render_reply_invalid'},@{mode='renderTrailing';code='render_reply_invalid'},@{mode='renderBadBase64';code='render_reply_invalid'},
 @{mode='renderTwo';code='render_reply_invalid'},@{mode='renderDrift';code='native_state_changed'}
)){
 $m=BeginMock $case.mode
 try{$opts=OutArgs ($case.mode+'/image.jpg');$p=Native $m $doc 'doc render' $opts;$e=Native $m $doc 'doc render' $opts 2 $p.result.planHash;Check ($case.mode+' leaves no file or folder') ($e.code -eq $case.code -and !$e.delivered -and !(Test-Path -LiteralPath (Join-Path $work $case.mode)))}finally{EndMock $m}
}
foreach($case in @(@{mode='renderMissing';extra=@();code='native_tool_unavailable'},@{mode='renderSchema';extra=@();code='native_tool_schema_mismatch'},@{mode='success';extra=@('--spread','1');code='native_spread_missing'})){
 $m=BeginMock $case.mode;try{$e=Native $m $doc 'doc render' ((OutArgs 'no-render/image.jpg')+$case.extra) 2;Check ('render refused: '+$case.code) ($e.code -eq $case.code -and !$e.delivered)}finally{EndMock $m}
}
$m=BeginMock 'dirtyDrift'
try{$opts=(OutArgs 'dirty-drift/copy.af')+@('--include-unsaved');$p=Native $m $doc 'doc save-copy' $opts;$e=Native $m $doc 'doc save-copy' $opts 2 $p.result.planHash;Check 'unsaved shape geometry drift without history change invalidates copy plan' ($e.code -eq 'plan_not_approved' -and !$e.delivered -and !(Test-Path -LiteralPath (Join-Path $work 'dirty-drift')))}finally{EndMock $m}
foreach($mode in 'richText','linkedText','partialStory','nonCharText'){
 $m=BeginMock $mode
 try{$e=Native $m $doc 'text replace' @('--node','0/1','--text','New title') 2;Check ($mode+' refused before mutation') ($e.code -eq 'native_node_unsupported' -and !$e.delivered)}finally{EndMock $m}
}
$mixed=[string][char]0x65B0+[char]0x6807+[char]0x9898+' New'
$m=BeginMock 'scriptSplit'
try{$opts=@('--node','0/1','--text',$mixed);$p=Native $m $doc 'text replace' $opts;$a=Native $m $doc 'text replace' $opts 0 $p.result.planHash;Check 'text split by writing system with one style accepted' ($a.delivered -and $a.result.resultValue -ceq $mixed)}finally{EndMock $m}
$m=BeginMock 'splitDrift'
try{$opts=@('--node','0/1','--text',$mixed);$p=Native $m $doc 'text replace' $opts;$e=Native $m $doc 'text replace' $opts 2 $p.result.planHash;Check 'text split with a changed style refused' ($e.code -eq 'native_mutation_uncertain' -and $e.delivered)}finally{EndMock $m}
$m=BeginMock 'styleDrift'
try{$opts=@('--node','0/1','--text','New title');$p=Native $m $doc 'text replace' $opts;$e=Native $m $doc 'text replace' $opts 2 $p.result.planHash;Check 'post-edit font size drift refuses false text formatting success' ($e.code -eq 'native_mutation_uncertain' -and $e.delivered)}finally{EndMock $m}
Check 'source synthetic original unchanged' ((Get-FileHash -LiteralPath $doc).Hash -eq $sourceHash)
Check 'unrelated synthetic decoy document bytes unchanged' ((Get-FileHash -LiteralPath $decoy).Hash -eq $decoyHash)
[ordered]@{passed=$passed.Count;checks=$passed;skipped=@();realAffinityNativeVerified=$false;hostLaunched=$false;testMeaning='Production policy and actual file checks with separate synthetic SDK mock; never native Affinity rendering.'}|ConvertTo-Json -Depth 4
