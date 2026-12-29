$ErrorActionPreference='Stop'
$root=(Get-Item -LiteralPath (Split-Path -Parent $PSScriptRoot)).FullName
$exe=Join-Path $root $(if($IsMacOS){'affinity'}else{'affinity.exe'})
$artifact=Join-Path $root '.artifacts';$runs=Join-Path $artifact 'tests'
foreach($dir in @($root,$artifact,$runs)){
  if(Test-Path -LiteralPath $dir){$i=Get-Item -LiteralPath $dir -Force;if(!$i.PSIsContainer -or ($i.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unsafe MCP fixture directory'}}
  else{[void][IO.Directory]::CreateDirectory($dir)}
}
$work=Join-Path $runs ('mcp-'+[Guid]::NewGuid().ToString('N'));[void][IO.Directory]::CreateDirectory($work)
$c=if($IsMacOS){$null}else{Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'}
if(!$IsMacOS -and !(Test-Path -LiteralPath $c)){$c=Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'}
$fixture=Join-Path $work 'mcp-fixture.exe'
$src='App.cs','SafeIO.cs','Assets.cs','Products.cs','McpOwner.cs','McpWire.cs','NativeOps.cs','WorkflowOps.cs','V2Batch.cs','CommandInfo.cs','tests\McpFixture.cs'|ForEach-Object {Join-Path $root $_}
if($IsMacOS){& (Join-Path $root 'build.sh') --fixture McpFixture $fixture|Out-Null}else{& $c /nologo /target:exe /main:McpFixture /r:System.Core.dll /r:System.Xml.dll /r:System.Xml.Linq.dll /r:System.Web.Extensions.dll ("/out:"+$fixture) ("/resource:"+(Join-Path $root "Workflow.js")+",Affinity.Workflow.js") $src}
if($LASTEXITCODE -ne 0){throw 'MCP fixture compilation failed'}
$script:passed=@();$script:skipped=@();$enc=[Text.UTF8Encoding]::new($false)
function Check([string]$name,[bool]$ok){if(!$ok){throw ('FAILED: '+$name)};$script:passed+=@($name)}
function Call([string]$file,[string[]]$argsList,[int]$expected=0,[string]$limit=''){
  $i=[Diagnostics.ProcessStartInfo]::new();$i.FileName=$file;$i.WorkingDirectory=$work
  $i.Arguments=($argsList|ForEach-Object {'"'+$_+'"'}) -join ' '
  $i.UseShellExecute=$false;$i.CreateNoWindow=$true;$i.RedirectStandardOutput=$true;$i.RedirectStandardError=$true;$i.StandardOutputEncoding=$enc;$i.StandardErrorEncoding=$enc
  $i.EnvironmentVariables.Remove('ADOBE_MAX_INTERACTION')
  if($limit){$i.EnvironmentVariables['ADOBE_MAX_INTERACTION']=$limit}
  $p=[Diagnostics.Process]::Start($i);$out=$p.StandardOutput.ReadToEndAsync();$err=$p.StandardError.ReadToEndAsync()
  try{
    if(!$p.WaitForExit(20000)){$p.Kill();throw ('Fixture timeout: '+$argsList[0])}
    if($p.ExitCode -ne $expected){throw "Exit $($p.ExitCode) expected $expected : $argsList - $($err.Result) $($out.Result)"}
    if($expected -eq 0){if($err.Result.Trim()){throw $err.Result};return $out.Result|ConvertFrom-Json}
    if($out.Result.Trim()){throw 'Unexpected stdout for a failure'};return $err.Result|ConvertFrom-Json
  }finally{$p.Dispose()}
}
function BeginMock([string]$mode,[string]$ip='127.0.0.1'){
  $i=[Diagnostics.ProcessStartInfo]::new();$i.FileName=(Get-Command node -ErrorAction Stop).Source;$i.WorkingDirectory=$work
  $i.Arguments='"'+(Join-Path $PSScriptRoot 'mcp-mock.js')+'" '+$mode+' '+$ip
  $i.UseShellExecute=$false;$i.CreateNoWindow=$true;$i.RedirectStandardOutput=$true;$i.RedirectStandardError=$true
  $p=[Diagnostics.Process]::Start($i)
  try{
    $ready=$p.StandardOutput.ReadLineAsync()
    if(!$ready.Wait(4000)){throw 'Mock bind timed out'}
    $port=0
    if(![int]::TryParse($ready.Result,[ref]$port) -or $port -lt 1 -or $port -gt 65535){throw 'Mock failed to bind'}
    $hostIp=if($ip -eq '::1'){'[::1]'}else{'127.0.0.1'}
    return [pscustomobject]@{process=$p;endpoint=('http://'+$hostIp+':'+$port+'/sse')}
  }catch{if(!$p.HasExited){$p.Kill();[void]$p.WaitForExit(3000)};$p.Dispose();throw}
}
function EndMock($mock){
  if(!$mock.process.HasExited){$mock.process.Kill();[void]$mock.process.WaitForExit(3000)}
  $mock.process.Dispose()
}
$status=Call $exe @('mcp-status');Check 'read-only status checks only two loopback endpoints' ($status.listeners.Count -eq 2 -and !$status.hostContacted)
$preview=Call $exe @('mcp-tools');Check 'default tools is offline preview' ($preview.preview -and !$preview.hostContacted -and !$preview.toolCallsAllowed)
Check 'offline SDK references' ((Call $exe @('sdk-reference')).sources.Count -ge 4)
Check 'V2 MCP refused' ((Call $exe @('mcp-tools','--product','photo2') 2).code -eq 'unsupported')
Check 'arbitrary calls refused' ((Call $exe @('mcp-call','--tool','execute_script') 2).code -eq 'unsupported')
Check 'host interaction ceiling' ((Call $exe @('mcp-tools','--connect') 2 'headless').code -eq 'interaction_blocked')
Check 'headless forbids actual connection' ((Call $exe @('mcp-tools','--headless','--connect') 2).code -eq 'interaction_blocked')
Check 'timeout range enforced' ((Call $exe @('mcp-tools','--timeout','99') 2).code -eq 'invalid_timeout')
foreach($u in @('http://localhost:6767/sse','https://127.0.0.1:6767/sse','http://192.0.2.1:6767/sse','http://user@127.0.0.1:6767/sse','http://127.0.0.1:6767/sse?x=1','http://[::ffff:127.0.0.1]:6767/sse')){
  Check ('reject endpoint '+$u) ((Call $exe @('mcp-status','--endpoint',$u) 2).code -eq 'invalid_mcp_endpoint')
}
if(!(Get-Command node -ErrorAction SilentlyContinue)){throw 'Node is required for the separate network fixture suite; core CLI has no Node dependency.'}
$m=BeginMock 'success'
try{
  $s=Call $exe @('mcp-status','--endpoint',$m.endpoint)
  Check 'foreign process correctly identified before HTTP' ($s.listeners[0].state -eq 'not_affinity_listener' -and !$s.hostContacted)
  $e=Call $exe @('mcp-tools','--endpoint',$m.endpoint,'--connect') 2
  Check 'production executable refuses loopback foreign server' ($e.code -eq 'not_affinity_listener' -and !$e.hostContacted)
  $r=Call $fixture @($m.endpoint,'6000')
  Check 'synthetic MCP handshake, pagination and catalog' ($r.toolCount -eq 2 -and $r.toolCalls -eq 0 -and $r.tools[0].required[0] -eq 'topic' -and $r.protocolVersion -eq '2025-11-25')
}finally{EndMock $m}
$m=BeginMock 'success' '::1'
try{
  $s=Call $exe @('mcp-status','--endpoint',$m.endpoint)
  Check 'IPv6 listener ownership and URL retained' ($s.listeners[0].state -eq 'not_affinity_listener' -and $s.listeners[0].endpoint -eq $m.endpoint)
  $r=Call $fixture @($m.endpoint,'6000');Check 'IPv6 synthetic MCP handshake' ($r.toolCount -eq 2)
}finally{EndMock $m}
$m=BeginMock 'duplicateMedia'
try{$r=Call $fixture @($m.endpoint,'6000');Check 'identical duplicate SSE Content-Type (real Windows transport)' ($r.toolCount -eq 2 -and $r.toolCalls -eq 0)}finally{EndMock $m}
foreach($pair in @(
  @('conflictingMedia','mcp_protocol_error'),
  @('remote','mcp_session_endpoint_refused'),@('foreignPort','mcp_session_endpoint_refused'),
  @('wrongServer','mcp_wrong_server'),@('version','mcp_version_unsupported'),
  @('wrongId','mcp_protocol_error'),@('badSchema','mcp_protocol_error'),
  @('duplicate','mcp_protocol_error'),@('cursorLoop','mcp_protocol_error'),
  @('rpcError','mcp_remote_error'),@('redirect','mcp_protocol_error'),@('postRedirect','mcp_protocol_error'),@('timeout','mcp_timeout')
)){
  $m=BeginMock $pair[0]
  try{
    $time=if($pair[0] -eq 'timeout'){'1500'}else{'6000'}
    $e=Call $fixture @($m.endpoint,$time) 2
    Check ($pair[0]+' rejected') ($e.code -eq $pair[1])
  }finally{EndMock $m}
}
$m=BeginMock 'noTools'
try{$r=Call $fixture @($m.endpoint,'6000');Check 'no advertised capability means no tools/list' (!$r.toolsDeclared -and $r.toolCount -eq 0)}finally{EndMock $m}
$schemaPreview=Call $exe @('mcp-tools','--schema','read_only_example')
Check 'schema selection preview stays offline' ($schemaPreview.preview -and $schemaPreview.requestedSchema -eq 'read_only_example' -and !$schemaPreview.hostContacted)
Check 'invalid schema selector rejected' ((Call $exe @('mcp-tools','--schema','../wrong') 2).code -eq 'invalid_tool_name')
$m=BeginMock 'success'
try{
  $r=Call $fixture @($m.endpoint,'6000','read_only_example')
  Check 'exact requested input schema returned; no tool call' ($r.selectedSchemaTool -eq 'read_only_example' -and $r.selectedInputSchema.properties.topic.type -eq 'string' -and $r.toolCalls -eq 0)
}finally{EndMock $m}
$m=BeginMock 'success'
try{
  Check 'unknown selected schema refused' ((Call $fixture @($m.endpoint,'6000','not_advertised') 2).code -eq 'mcp_tool_not_found')
}finally{EndMock $m}
[ordered]@{passed=$passed.Count;checks=$passed;skipped=$skipped;hostLaunched=$false;realAffinityMcpVerified=$false;testMeaning='Production identity/rejection checks plus separately compiled synthetic loopback transport fixture.'}|ConvertTo-Json -Depth 4
