# macOS platform layer: paths, listeners, code identity, atomic publish, document lock and JSON compatibility.
$ErrorActionPreference='Stop'
if(!$IsMacOS){throw 'This suite covers the macOS platform layer only.'}
$root=(Get-Item -LiteralPath (Split-Path -Parent $PSScriptRoot)).FullName;$exe=Join-Path $root 'affinity'
$work=Join-Path $root ('.artifacts/tests/mac-'+[Guid]::NewGuid().ToString('N'));[void][IO.Directory]::CreateDirectory($work)
$fixture=Join-Path $work 'mac-fixture';& (Join-Path $root 'build.sh') --fixture MacFixture $fixture|Out-Null
if($LASTEXITCODE -ne 0){throw 'macOS fixture compilation failed'}
$enc=[Text.UTF8Encoding]::new($false);$script:passed=@();$script:skipped=@()
function Check([string]$name,[bool]$ok){if(!$ok){throw ('FAILED: '+$name)};$script:passed+=@($name)}
function Start-Tool([string]$file,[string[]]$arguments){
  $i=[Diagnostics.ProcessStartInfo]::new($file);foreach($a in $arguments){$i.ArgumentList.Add($a)}
  $i.WorkingDirectory=$work;$i.UseShellExecute=$false;$i.RedirectStandardInput=$true;$i.RedirectStandardOutput=$true;$i.RedirectStandardError=$true
  $i.StandardOutputEncoding=$enc;$i.StandardErrorEncoding=$enc;return [Diagnostics.Process]::Start($i)
}
function Call([string]$file,[string[]]$arguments,[int]$expected=0){
  $p=Start-Tool $file $arguments;$out=$p.StandardOutput.ReadToEndAsync();$err=$p.StandardError.ReadToEndAsync()
  try{
    if(!$p.WaitForExit(20000)){$p.Kill();throw 'Fixture timeout'}
    if($p.ExitCode -ne $expected){throw "Exit $($p.ExitCode) expected $expected : $arguments - $($err.Result) $($out.Result)"}
    return $(if($expected -eq 0){$out.Result}else{$err.Result})|ConvertFrom-Json
  }finally{$p.Dispose()}
}
function Stop-Tool($p){if(!$p.HasExited){$p.Kill();[void]$p.WaitForExit(3000)};$p.Dispose()}
function Listen([string]$address){
  $p=Start-Tool (Get-Command node).Source @('-e','const s=require("node:net").createServer();s.listen({port:0,host:process.argv[1]},()=>console.log(s.address().port))',$address)
  $line=$p.StandardOutput.ReadLineAsync();if(!$line.Wait(4000) -or !$line.Result){Stop-Tool $p;throw 'Listener did not start'}
  return [pscustomobject]@{process=$p;port=[int]$line.Result}
}
# Paths
Check 'doctor reports macOS' ((Call $exe @('doctor')).platform -eq 'macos')
$target=Join-Path $work 'plain 项目.svg';[IO.File]::WriteAllText($target,'<svg xmlns="http://www.w3.org/2000/svg"/>',$enc)
Check 'absolute path with space and Chinese name' ((Call $exe @('inspect','--file',$target)).file -ceq $target)
[void](New-Item -ItemType SymbolicLink -Path (Join-Path $work 'link.svg') -Target $target)
Check 'symbolic link refused' ((Call $exe @('inspect','--file','link.svg') 2).code -eq 'unsafe_path')
Check 'resource fork name refused' ((Call $exe @('inspect','--file',($target+'/..namedfork/rsrc')) 2).code -eq 'unsafe_path')
Check 'backslash refused' ((Call $exe @('palette','--colors','ff0000','--out','a\b.svg') 2).code -eq 'unsafe_path')
Check 'traversal refused' ((Call $exe @('palette','--colors','ff0000','--out','../outside.svg') 2).code -eq 'unsafe_path')
Check 'absolute output inside the workspace accepted' ((Call $exe @('palette','--colors','ff0000','--workspace',$work,'--out',(Join-Path $work 'abs.svg'))).preview)
Check 'fixed /tmp system link resolved' ((Call $fixture @('local','/tmp/example.svg')).result -ceq '/private/tmp/example.svg')
Check 'similar name is not an alias' ((Call $fixture @('local','/tmpfile.svg')).result -ceq '/tmpfile.svg')
# Host path comparison, evaluated with the real generated expression
$js=(Call $fixture @('host')).result
$probe=$js+';const ok=norm("/a/Cafe\u0301.af")===norm("/a/Caf\u00e9.af")&&norm("/private/var/x")===norm("/var/x")&&norm("/private/other")==="/private/other"&&norm("a\\b")!==norm("a/b");console.log(ok)'
Check 'host paths match across Unicode forms and /private' ((& node -e $probe) -eq 'true')
# Listeners
foreach($case in @(@{ip='127.0.0.1';url='http://127.0.0.1:{0}/sse';state='not_affinity_listener'},@{ip='::1';url='http://[::1]:{0}/sse';state='not_affinity_listener'},
  @{ip='0.0.0.0';url='http://127.0.0.1:{0}/sse';state='wildcard_listener_refused'},@{ip='::';url='http://[::1]:{0}/sse';state='wildcard_listener_refused'},
  @{ip='::';url='http://127.0.0.1:{0}/sse';state='wildcard_listener_refused'},@{ip='127.0.0.1';url='http://[::1]:{0}/sse';state='not_listening'})){
  $l=Listen $case.ip
  try{
    $url=$case.url -f $l.port;Check ("listener $($case.ip) seen from $($case.url)") ((Call $exe @('mcp-status','--endpoint',$url)).listeners[0].state -eq $case.state)
    if($case.ip -eq '127.0.0.1' -and $case.state -ne 'not_listening'){$r=@((Call $fixture @('listeners',"$($l.port)",'4')).result);Check 'listener owner PID is exact' ($r.Count -eq 1 -and $r[0].pid -eq $l.process.Id)}
  }finally{Stop-Tool $l.process}
}
# A host that stalls in the middle of a reply must not outlive the time budget
$stall='let s;const h=require("node:http").createServer((q,r)=>{if(q.method==="GET"){r.writeHead(200,{"Content-Type":"text/event-stream"});s=r;r.write("event: endpoint\ndata: /m?x=1\n\n");return}q.resume();q.on("end",()=>{r.writeHead(202).end();setTimeout(()=>s.write("data: {"),1000)})});h.listen(0,"127.0.0.1",()=>console.log(h.address().port))'
$server=Start-Tool (Get-Command node).Source @('-e',$stall)
try{
  $url='http://127.0.0.1:'+$server.StandardOutput.ReadLine()+'/sse';$watch=[Diagnostics.Stopwatch]::StartNew()
  $e=Call $fixture @('catalog',$url,'1500') 2;Check 'stalled reply ends within the time budget' ($e.code -eq 'mcp_timeout' -and $watch.ElapsedMilliseconds -lt 2300)
}finally{Stop-Tool $server}
# Code identity: positive with an Apple-signed process of this user, negative for a wrong identifier and a foreign process
$sleep=Start-Tool '/bin/sleep' @('30')
try{
  Check 'signed process accepted' ((Call $fixture @('process',"$($sleep.Id)",'anchor apple and identifier "com.apple.sleep"')).result)
  Check 'other identifier refused' (!(Call $fixture @('process',"$($sleep.Id)",'anchor apple and identifier "com.canva.affinity"')).result)
}finally{Stop-Tool $sleep}
Check 'process of another user refused' (!(Call $fixture @('process','1','anchor apple')).result)
$fake=Join-Path $work 'Affinity.app';[void][IO.Directory]::CreateDirectory((Join-Path $fake 'Contents/MacOS'))
[IO.File]::WriteAllText((Join-Path $fake 'Contents/Info.plist'),'<?xml version="1.0"?><plist version="1.0"><dict><key>CFBundleIdentifier</key><string>com.canva.affinity</string><key>CFBundleShortVersionString</key><string>9.9</string><key>CFBundleExecutable</key><string>Affinity</string></dict></plist>',$enc)
Copy-Item /usr/bin/true (Join-Path $fake 'Contents/MacOS/Affinity')
$requirement='anchor apple generic and identifier "com.canva.affinity" and certificate leaf[subject.OU] = "5HD2ARTBFS"'
Check 'imitation bundle refused' (!(Call $fixture @('bundle',$fake,$requirement)).result)
if((Call $exe @('doctor')).products[0].registered){Check 'installed Affinity signature accepted' ((Call $fixture @('bundle',(Call $exe @('doctor')).products[0].location,$requirement)).result)}else{$skipped+=@('unified Affinity not installed')}
# Launch Services dispatch, with an invisible synthetic application instead of Affinity
$app=Join-Path $work 'Synthetic Background.app';[void][IO.Directory]::CreateDirectory((Join-Path $app 'Contents/MacOS'))
[IO.File]::WriteAllText((Join-Path $app 'Contents/Info.plist'),'<?xml version="1.0"?><plist version="1.0"><dict><key>CFBundleIdentifier</key><string>example.affinity-cli.synthetic</string><key>CFBundlePackageType</key><string>APPL</string><key>CFBundleExecutable</key><string>app</string><key>LSBackgroundOnly</key><true/></dict></plist>',$enc)
Copy-Item $fixture (Join-Path $app 'Contents/MacOS/app')
$started=(Call $fixture @('open',$app)).result
Check 'Launch Services starts exactly the given bundle' ($started -gt 0 -and (Get-Process -Id $started).Path -eq (Join-Path $app 'Contents/MacOS/app'))
Stop-Process -Id $started
Check 'refused Launch Services request is an error' ((Call $fixture @('open',(Join-Path $work 'missing.app')) 2).code -eq 'io')
# Publishing never replaces a file, even when it appears after the last check
$a=Join-Path $work 'from.txt';$b=Join-Path $work 'to.txt';[IO.File]::WriteAllText($a,'new',$enc);[IO.File]::WriteAllText($b,'existing',$enc)
Check 'atomic publish refuses an existing name' ((Call $fixture @('move',$a,$b) 2).code -eq 'io' -and [IO.File]::ReadAllText($b) -eq 'existing' -and [IO.File]::Exists($a))
# Document lock: exclusive, released normally, abrupt end reported once
$doc=Join-Path $work 'locked.af';[IO.File]::WriteAllText($doc,'synthetic',$enc)
$holder=Start-Tool $fixture @('lock',$doc);if($holder.StandardOutput.ReadLine() -ne 'ready'){throw 'Lock fixture failed'}
try{Check 'second mutation refused' ((Call $fixture @('lock',$doc) 2).code -eq 'native_document_busy')}finally{$holder.Kill();$holder.WaitForExit();$holder.Dispose()}
Check 'abrupt end reported once' ((Call $fixture @('lock',$doc) 2).code -eq 'native_document_lock_abandoned')
$p=Start-Tool $fixture @('lock',$doc);$ready=$p.StandardOutput.ReadLine();$p.StandardInput.WriteLine();$p.WaitForExit();Check 'lock usable again and released' ($ready -eq 'ready' -and $p.ExitCode -eq 0);$p.Dispose()
$p=Start-Tool $fixture @('lock',$doc);$ready=$p.StandardOutput.ReadLine();$p.StandardInput.WriteLine();$p.WaitForExit();Check 'normal release leaves no abandoned mark' ($ready -eq 'ready');$p.Dispose()
# Finder metadata is not an unexpected batch result; any other hidden file still is
$png=[Convert]::FromBase64String('iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAIAAAD91JpzAAAADUlEQVR4nGP4z4AA/wEOAAH/OF9wGgAAAABJRU5ErkJggg==')
$source=Join-Path $work 'photo.png';[IO.File]::WriteAllBytes($source,$png);[IO.File]::WriteAllText((Join-Path $work 'inputs.json'),'{"inputs":["photo.png"]}',$enc)
$batch=@('v2','batch-plan','--manifest','inputs.json','--workspace',$work,'--out-dir','batch','--plan-out','plan.json')
$plan=Call $exe $batch;$plan=Call $exe ($batch+@('--apply','--approve',$plan.planHash))
[IO.File]::WriteAllBytes($plan.plan.items[0].output,$png);foreach($n in '.DS_Store','._photo.png'){[IO.File]::WriteAllText((Join-Path $work "batch/$n"),'finder',$enc)}
Check 'Finder metadata ignored in batch check' ((Call $exe @('v2','batch-check','--plan',$plan.plan.planFile)).completed)
[IO.File]::WriteAllText((Join-Path $work 'batch/.hidden'),'x',$enc)
$p=Start-Tool $exe @('v2','batch-check','--plan',$plan.plan.planFile);$out=$p.StandardOutput.ReadToEnd()|ConvertFrom-Json;$p.WaitForExit();$p.Dispose();Check 'other hidden files still reported' (!$out.completed -and $out.unexpectedEntries -eq 1)
# JSON behaves like the Windows serializer
Check 'JSON escaping and number text' ((Call $fixture @('json','{"a":"<\u0027>&\u4e2d","n":[1,-2.50,3000000000,1e3,null,true]}')).result -ceq '{"a":"\u003c\u0027\u003e\u0026中","n":[1,-2.50,3000000000,1000,null,true]}')
foreach($bad in '{"a":1','[[[[[[[[[[1]]]]]]]]]]',"{'a':1}"){Check ('JSON refused: '+$bad) ((Call $fixture @('json',$bad) 2).code -eq 'argument')}
[ordered]@{passed=$passed.Count;checks=$passed;skipped=$skipped;hostLaunched=$false;testMeaning='Real macOS interfaces with synthetic files and processes; Affinity itself is never started.'}|ConvertTo-Json -Depth 4
