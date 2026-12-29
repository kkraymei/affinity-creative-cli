$ErrorActionPreference='Stop'
$root=(Get-Item -LiteralPath (Split-Path -Parent $PSScriptRoot)).FullName
$exe=Join-Path $root $(if($IsMacOS){'affinity'}else{'affinity.exe'});$artifact=Join-Path $root '.artifacts';$runs=Join-Path $artifact 'tests'
foreach($dir in @($root,$artifact,$runs)){
 if(Test-Path -LiteralPath $dir){$i=Get-Item -LiteralPath $dir -Force;if(!$i.PSIsContainer -or ($i.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unsafe native test directory'}}
 else{[void][IO.Directory]::CreateDirectory($dir)}
}
$work=Join-Path $runs ('native-'+[Guid]::NewGuid().ToString('N'));[void][IO.Directory]::CreateDirectory($work)
$c=if($IsMacOS){$null}else{Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'}
if(!$IsMacOS -and !(Test-Path -LiteralPath $c)){$c=Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'}
$fixture=Join-Path $work 'native-fixture.exe';$enc=[Text.UTF8Encoding]::new($false)
$src='App.cs','SafeIO.cs','Assets.cs','Products.cs','McpOwner.cs','McpWire.cs','NativeOps.cs','WorkflowOps.cs','V2Batch.cs','CommandInfo.cs','tests\NativeFixture.cs'|ForEach-Object{Join-Path $root $_}
if($IsMacOS){& (Join-Path $root 'build.sh') --fixture NativeFixture $fixture|Out-Null}else{& $c /nologo /target:exe /main:NativeFixture /r:System.Core.dll /r:System.Xml.dll /r:System.Xml.Linq.dll /r:System.Web.Extensions.dll ("/out:"+$fixture) ("/resource:"+(Join-Path $root "Workflow.js")+",Affinity.Workflow.js") $src}
if($LASTEXITCODE -ne 0){throw 'Native fixture compilation failed'}
$doc=Join-Path $work 'synthetic not-native.af'
[IO.File]::WriteAllText($doc,'synthetic mock input, not a real Affinity document',$enc)
$template=Join-Path $work 'trusted-body.js'
$js=(& $fixture template $doc)-join ([string][char]10)
if($LASTEXITCODE -ne 0){throw 'Trusted SDK body generation failed'}
[IO.File]::WriteAllText($template,$js,$enc)
$script:passed=@()
function Check([string]$name,[bool]$ok){if(!$ok){throw ('FAILED: '+$name)};$script:passed+=@($name)}
function Call([string]$file,[string[]]$arguments,[int]$expected=0,[string]$limit=''){
 $i=[Diagnostics.ProcessStartInfo]::new();$i.FileName=$file;$i.WorkingDirectory=$work
 $i.Arguments=($arguments|ForEach-Object {'"'+$_+'"'}) -join ' '
 $i.UseShellExecute=$false;$i.CreateNoWindow=$true;$i.RedirectStandardOutput=$true;$i.RedirectStandardError=$true;$i.StandardOutputEncoding=$enc;$i.StandardErrorEncoding=$enc
 $i.EnvironmentVariables.Remove('ADOBE_MAX_INTERACTION');if($limit){$i.EnvironmentVariables['ADOBE_MAX_INTERACTION']=$limit}
 $p=[Diagnostics.Process]::Start($i);$out=$p.StandardOutput.ReadToEndAsync();$err=$p.StandardError.ReadToEndAsync()
 try{if(!$p.WaitForExit(17000)){$p.Kill();throw 'Native fixture timeout'}
 if($p.ExitCode -ne $expected){throw "Exit $($p.ExitCode) expected $expected : $arguments - $($err.Result) $($out.Result)"}
 if($expected -eq 0){if($err.Result.Trim()){throw $err.Result};return $out.Result|ConvertFrom-Json}
 if($out.Result.Trim()){throw 'Unexpected error stdout'};return $err.Result|ConvertFrom-Json
 }finally{$p.Dispose()}
}
function BeginMock([string]$mode){
 $i=[Diagnostics.ProcessStartInfo]::new();$i.FileName=(Get-Command node -ErrorAction Stop).Source;$i.WorkingDirectory=$work
 $i.Arguments='"'+(Join-Path $PSScriptRoot 'native-mock.js')+'" '+$mode+' "'+$doc+'" "'+$template+'"'
 $i.UseShellExecute=$false;$i.CreateNoWindow=$true;$i.RedirectStandardOutput=$true;$i.RedirectStandardError=$true
 $p=[Diagnostics.Process]::Start($i)
 try{$ready=$p.StandardOutput.ReadLineAsync();if(!$ready.Wait(4000)){throw 'Native mock bind timed out'};$port=0;
 if(![int]::TryParse($ready.Result,[ref]$port) -or $port -lt 1 -or $port -gt 65535){throw 'Native mock failed to bind'}
 return [pscustomobject]@{process=$p;endpoint=('http://127.0.0.1:'+$port+'/sse')}
 }catch{if(!$p.HasExited){$p.Kill();[void]$p.WaitForExit(3000)};$p.Dispose();throw}
}
function EndMock($mock){if(!$mock.process.HasExited){$mock.process.Kill();[void]$mock.process.WaitForExit(3000)};$mock.process.Dispose()}
function Native($mock,[string]$op,[int]$code=0,[string]$hash=''){
 $argsList=@($mock.endpoint,$doc,$op);if($hash){$argsList+=@($hash)};return Call $fixture $argsList $code
}
foreach($pair in @(@('doc','inspect'),@('selection','inspect'),@('selection','align-x'))){
 $r=Call $exe ($pair+@('--document',$doc));Check ('default preview: '+($pair -join ' ')) ($r.preview -and !$r.hostContacted -and !$r.hostConfirmed)
}
Check 'explicit saved document required' ((Call $exe @('doc','inspect') 2).code -eq 'missing_argument')
Check 'unsupported native extension refused' ((Call $exe @('doc','inspect','--document',$template) 2).code -eq 'native_target_required')
Check 'unimplemented create is gated' ((Call $exe @('doc','create') 2).code -eq 'unsupported')
Check 'V2 is gated' ((Call $exe @('doc','inspect','--document',$doc,'--product','photo2') 2).code -eq 'unsupported')
Check 'generic user JS refused' ((Call $exe @('doc','inspect','--document',$doc,'--code','1') 2).code -eq 'invalid_args')
Check 'apply without hash and connect refused' ((Call $exe @('selection','align-x','--document',$doc,'--apply') 2).code -eq 'plan_not_approved')
Check 'approve without apply refused' ((Call $exe @('selection','align-x','--document',$doc,'--approve','abcdef123456') 2).code -eq 'invalid_args')
Check 'headless prevents native host contact' ((Call $exe @('doc','inspect','--document',$doc,'--connect','--headless') 2).code -eq 'interaction_blocked')
Check 'interaction ceiling prevents native host contact' ((Call $exe @('selection','inspect','--document',$doc,'--connect') 2 'headless').code -eq 'interaction_blocked')
Check 'remote endpoint refused before connection' ((Call $exe @('doc','inspect','--document',$doc,'--endpoint','http://192.0.2.1:6767/sse') 2).code -eq 'invalid_mcp_endpoint')
$m=BeginMock 'success'
try{
 $r=Call $exe @('doc','inspect','--document',$doc,'--connect','--endpoint',$m.endpoint) 2;Check 'production native path refuses foreign loopback service' ($r.code -eq 'not_affinity_listener' -and !$r.delivered -and !$r.hostContacted)
 $d=Native $m 'doc inspect';Check 'mock native doc metadata only' ($d.verificationOrigin -eq 'synthetic_mock' -and $d.result.snapshot.dpi -eq 96 -and !$d.result.snapshot.selection -and !$d.delivered)
 $s=Native $m 'selection inspect';Check 'mock selection geometry, hierarchy and no edit' ($s.result.snapshot.selection.nodes.Count -eq 2 -and $s.result.snapshot.selection.nodes[0].x -eq 100 -and !$s.delivered)
 $p=Native $m 'selection align-x';Check 'read-only plan binds target and exact tool contract' ($p.result.planHash.Length -eq 64 -and $p.result.toolContractHash.Length -eq 64 -and $p.result.moves -eq 1 -and !$p.delivered)
 $again=Native $m 'selection align-x';Check 'same host state produces identical plan' ($again.result.planHash -eq $p.result.planHash)
 $e=Native $m 'selection align-x' 2 ('0'*64);Check 'wrong approval hash no mutation dispatch' ($e.code -eq 'plan_not_approved' -and !$e.delivered)
 $a=Native $m 'selection align-x' 0 $p.result.planHash;Check 'approved mock SDK really executes one grouped transform' ($a.delivered -and $a.result.moved -eq 1 -and !$a.result.saved -and $a.result.positions[0][0] -eq 50 -and $a.result.positions[0][1] -eq 20)
 $e=Native $m 'selection align-x' 2 $p.result.planHash;Check 'replay on now dirty document refused' ($e.code -eq 'native_document_not_clean' -and !$e.delivered)
}finally{EndMock $m}
foreach($pair in @(
 @('wrongTarget','native_target_mismatch','doc inspect'),@('ambiguousTarget','native_ambiguous_target','doc inspect'),@('noDoc','native_no_document','doc inspect'),@('dirty','native_document_not_clean','selection align-x'),
 @('readOnly','native_document_not_clean','selection align-x'),@('locked','native_selection_unsupported','selection align-x'),@('mixed','native_selection_unsupported','selection align-x'),
 @('subselection','native_selection_unsupported','selection align-x'),@('badSchema','native_tool_schema_mismatch','doc inspect'),
 @('missingTool','native_tool_unavailable','doc inspect'),@('preambleRefused','native_preamble_refused','doc inspect')
)){
 $m=BeginMock $pair[0];try{$e=Native $m $pair[2] 2;Check ($pair[0]+' fail closed') ($e.code -eq $pair[1] -and !$e.delivered)}finally{EndMock $m}
}
foreach($mode in @('selectionChanged','schemaChanged')){
 $m=BeginMock $mode;try{$p=Native $m 'selection align-x';$e=Native $m 'selection align-x' 2 $p.result.planHash;Check ($mode+' invalidates plan') ($e.code -eq 'plan_not_approved' -and !$e.delivered)}finally{EndMock $m}
}
$m=BeginMock 'success'
try{$p=Native $m 'selection align-x';[IO.File]::AppendAllText($doc,' externally changed',$enc);$e=Native $m 'selection align-x' 2 $p.result.planHash;Check 'source content change invalidates plan' ($e.code -eq 'plan_not_approved' -and !$e.delivered)}finally{EndMock $m}
$m=BeginMock 'staleDuringApply'
try{$p=Native $m 'selection align-x';$e=Native $m 'selection align-x' 2 $p.result.planHash;Check 'race between preview and mutation refused in generated JS' ($e.code -eq 'native_stale_selection' -and $e.delivered)}finally{EndMock $m}
$m=BeginMock 'uncertain'
try{$p=Native $m 'selection align-x';$e=Native $m 'selection align-x' 2 $p.result.planHash;Check 'uncertain result conservatively reports delivered' ($e.code -eq 'native_reply_invalid' -and $e.delivered)}finally{EndMock $m}
$m=BeginMock 'noop'
try{$p=Native $m 'selection align-x';$a=Native $m 'selection align-x' 0 $p.result.planHash;Check 'already aligned: no modifying script dispatched' ($p.result.moves -eq 0 -and $a.result.moves -eq 0 -and !$a.delivered)}finally{EndMock $m}
$lockInfo=[Diagnostics.ProcessStartInfo]::new();$lockInfo.FileName=$fixture;$lockInfo.Arguments='hold-lock "'+$doc+'"'
$lockInfo.UseShellExecute=$false;$lockInfo.CreateNoWindow=$true;$lockInfo.RedirectStandardOutput=$true;$lockInfo.RedirectStandardInput=$true;$lockInfo.RedirectStandardError=$true
$locker=[Diagnostics.Process]::Start($lockInfo)
try{
 $ready=$locker.StandardOutput.ReadLineAsync()
 if(!$ready.Wait(4000) -or $ready.Result -ne 'ready'){throw 'Mutex fixture failed'}
 $e=Call $exe @('selection','align-x','--document',$doc,'--connect','--apply','--approve','abcdef123456') 2
 Check 'concurrent document mutation owner blocked before host contact' ($e.code -eq 'native_document_busy' -and !$e.delivered -and !$e.hostContacted)
}finally{
 if(!$locker.HasExited){$locker.StandardInput.WriteLine('release');$locker.StandardInput.Close();if(!$locker.WaitForExit(4000)){$locker.Kill();[void]$locker.WaitForExit(3000)}}
 $locker.Dispose()
}
[ordered]@{passed=$passed.Count;checks=$passed;skipped=@();realAffinityNativeVerified=$false;hostLaunched=$false;testMeaning='Actual CLI policy plus synthetic SDK behavior and HTTP/SSE only; no real Affinity host or documents.'}|ConvertTo-Json -Depth 4
