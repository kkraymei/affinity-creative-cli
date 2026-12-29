$ErrorActionPreference='Stop'
$root=(Get-Item -LiteralPath (Split-Path -Parent $PSScriptRoot)).FullName;$exe=Join-Path $root $(if($IsMacOS){'affinity'}else{'affinity.exe'})
$artifact=Join-Path $root '.artifacts';$runs=Join-Path $artifact 'tests'
foreach($dir in @($root,$artifact,$runs)){
 if(Test-Path -LiteralPath $dir){$i=Get-Item -LiteralPath $dir -Force;if(!$i.PSIsContainer -or ($i.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unsafe V2 fixture directory'}}
 else{[void][IO.Directory]::CreateDirectory($dir)}
}
$work=Join-Path $runs ('v2-'+[Guid]::NewGuid().ToString('N'));[void][IO.Directory]::CreateDirectory($work)
$enc=[Text.UTF8Encoding]::new($false);$script:passed=@()
if(!$IsMacOS){Add-Type -AssemblyName System.Drawing}
function ImageFixture([string]$path,[string]$kind='png'){
 # System.Drawing is Windows-only; the same kind of 2x2 synthetic picture as fixed bytes.
 if($IsMacOS){
  $data=if($kind -eq 'jpg'){'/9j/4AAQSkZJRgABAgAAAQABAAD/2wBDAAgEBAQEBAUFBQUFBQYGBgYGBgYGBgYGBgYHBwcICAgHBwcGBgcHCAgICAkJCQgICAgJCQoKCgwMCwsODg4RERT/xABNAAEBAAAAAAAAAAAAAAAAAAAABgEBAQEAAAAAAAAAAAAAAAAAAAYHEAEAAAAAAAAAAAAAAAAAAAAAEQEAAAAAAAAAAAAAAAAAAAAA/8AAEQgAAgACAwESAAISAAMSAP/aAAwDAQACEQMRAD8AixJjfx//2Q=='}else{'iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAIAAAD91JpzAAAADUlEQVR4nGP4z4AA/wEOAAH/OF9wGgAAAABJRU5ErkJggg=='}
  [IO.File]::WriteAllBytes($path,[Convert]::FromBase64String($data));return
 }
 $b=[Drawing.Bitmap]::new(2,2)
 try{$b.SetPixel(0,0,[Drawing.Color]::Red);$b.SetPixel(1,1,[Drawing.Color]::Blue)
  if($kind -eq 'jpg'){$b.Save($path,[Drawing.Imaging.ImageFormat]::Jpeg)}
  else{$b.Save($path,[Drawing.Imaging.ImageFormat]::Png)}
 }finally{$b.Dispose()}
}
function Check([string]$name,[bool]$ok){if(!$ok){throw ('FAILED: '+$name)};$script:passed+=@($name)}
function Call([string[]]$arguments,[int]$expected=0,[bool]$resultOnError=$false){
 $i=[Diagnostics.ProcessStartInfo]::new();$i.FileName=$exe;$i.WorkingDirectory=$work
 $i.Arguments=($arguments|ForEach-Object {'"'+$_+'"'}) -join ' '
 $i.UseShellExecute=$false;$i.CreateNoWindow=$true;$i.RedirectStandardOutput=$true;$i.RedirectStandardError=$true;$i.StandardOutputEncoding=$enc;$i.StandardErrorEncoding=$enc
 $p=[Diagnostics.Process]::Start($i);$out=$p.StandardOutput.ReadToEndAsync();$err=$p.StandardError.ReadToEndAsync()
 try{if(!$p.WaitForExit(20000)){$p.Kill();throw 'V2 fixture timeout'}
 if($p.ExitCode -ne $expected){throw "Exit $($p.ExitCode) expected $expected : $arguments - $($err.Result) $($out.Result)"}
 if($expected -eq 0 -or $resultOnError){if($err.Result.Trim()){throw $err.Result};return $out.Result|ConvertFrom-Json}
 if($out.Result.Trim()){throw 'Unexpected failure stdout'};return $err.Result|ConvertFrom-Json
 }finally{$p.Dispose()}
}
$input1=Join-Path $work 'source-a.png';$input2=Join-Path $work 'source-b.jpg'
ImageFixture $input1;ImageFixture $input2 'jpg'
$hash1=(Get-FileHash -LiteralPath $input1).Hash;$hash2=(Get-FileHash -LiteralPath $input2).Hash
$manifest=Join-Path $work 'inputs.json';[IO.File]::WriteAllText($manifest,'{"inputs":["source-a.png","source-b.jpg"]}',$enc)
function PlanArgs([string]$dir,[string]$plan,[string]$m=$manifest){return @('v2','batch-plan','--product','photo2','--manifest',$m,'--workspace',$work,'--out-dir',$dir,'--plan-out',$plan)}
$a=PlanArgs 'batch-output' 'plan.json';$p=Call $a
Check 'V2 Photo manual plan includes two explicit source hashes' ($p.plan.items.Count -eq 2 -and $p.plan.items[0].sourceSha256 -eq $hash1 -and !$p.nativeExecuted)
Check 'V2 preview has no writes' ($p.preview -and !(Test-Path -LiteralPath (Join-Path $work 'batch-output')) -and !(Test-Path -LiteralPath (Join-Path $work 'plan.json')))
Check 'V2 plan hash deterministic' ($p.planHash -eq (Call $a).planHash)
Check 'V2 wrong approval rejected' ((Call ($a+@('--apply','--approve',('0'*64))) 2).code -eq 'plan_not_approved')
$r=Call ($a+@('--apply','--approve',$p.planHash.Substring(0,12)))
$plan=$r.plan.planFile;Check 'approved V2 plan file and new empty folder prepared' ($r.completion.stage -eq 'verified' -and (Test-Path -LiteralPath $plan) -and @((Get-ChildItem -LiteralPath $r.plan.outputDir -Force)).Count -eq 0 -and !$r.nativeExecuted)
Check 'prepared plan cannot be rerun over existing folder' ((Call ($a+@('--apply','--approve',$p.planHash)) 2).code -eq 'output_exists')
$check=@('v2','batch-check','--product','photo2','--plan',$plan)
$none=Call $check 1 $true;Check 'no exported files means no success' (!$none.completed -and $none.outputs.Count -eq 0 -and $none.failed.Count -eq 2)
ImageFixture $r.plan.items[0].output
$one=Call $check 3 $true;Check 'one output is partial, not complete' ($one.partial -and $one.outputs.Count -eq 1 -and $one.failed.Count -eq 1)
ImageFixture $r.plan.items[1].output
$all=Call $check;Check 'all synthetic PNG outputs verified including deflate' ($all.completed -and $all.outputs.Count -eq 2 -and $all.items[0].png.deflateVerified -and !$all.nativeExecuted)
Check 'original image bytes preserved' ((Get-FileHash -LiteralPath $input1).Hash -eq $hash1 -and (Get-FileHash -LiteralPath $input2).Hash -eq $hash2)
[IO.File]::WriteAllText((Join-Path $r.plan.outputDir 'unexpected.txt'),'fixture',$enc)
$x=Call $check 1 $true;Check 'unexpected output entry does not count as success' (!$x.completed -and $x.unexpectedEntries -eq 1)
[IO.File]::AppendAllText($input2,'synthetic modification',$enc);$changed=Call $check 3 $true;Check 'source mutation detected without reprocessing' (!$changed.completed -and $changed.items[1].code -eq 'source_changed')
$tamper=Join-Path $work 'tampered.json';$text=[IO.File]::ReadAllText($plan);[IO.File]::WriteAllText($tamper,$text,$enc)
Check 'copied plan path not treated as approved original' ((Call @('v2','batch-check','--plan',$tamper) 2).code -eq 'invalid_batch_plan')
$d1=Join-Path $work 'd1';$d2=Join-Path $work 'd2';[void][IO.Directory]::CreateDirectory($d1);[void][IO.Directory]::CreateDirectory($d2)
ImageFixture (Join-Path $d1 'same.png');ImageFixture (Join-Path $d2 'same.png')
$m2=Join-Path $work 'collision.json';[IO.File]::WriteAllText($m2,'{"inputs":["d1/same.png","d2/same.png"]}',$enc)
Check 'duplicate batch basenames rejected' ((Call (PlanArgs 'collision' 'collision-plan.json' $m2) 2).code -eq 'batch_name_collision')
$m3=Join-Path $work 'traversal.json';[IO.File]::WriteAllText($m3,'{"inputs":["../unapproved.png"]}',$enc)
Check 'manifest cannot traverse outside explicit path' ((Call (PlanArgs 'outside' 'outside-plan.json' $m3) 2).code -eq 'unsafe_path')
$svg=Join-Path $work 'simple.svg';[IO.File]::WriteAllText($svg,'<svg xmlns="http://www.w3.org/2000/svg" width="2" height="2"><rect width="2" height="2" fill="blue"/></svg>',$enc)
foreach($product in 'photo2','designer2','publisher2'){
 $q=Call @('v2','interchange-check','--product',$product,'--file',$input1);Check ($product+' PNG interchange checked') ($q.details.crcVerified -and $q.details.deflateVerified -and !$q.nativeOpened)
 $q=Call @('v2','interchange-check','--product',$product,'--file',$svg);Check ($product+' SVG interchange checked') ($q.details.rectangles -eq 1 -and !$q.nativeOpened)
}
Check 'V2 script backend still unsupported' (!(Call @('describe','doc','save-copy','--product','designer2')).available)
$description=Call @('describe','doc','save-copy');Check 'describe identifies native experimental output permission and verification boundary' ($description.available -and $description.needsFilePermission -and !$description.realHostVerified)
$description=Call @('describe','v2','batch-plan','--product','photo2');Check 'describe distinguishes manual V2 host from real native CLI' ($description.available -and $description.noAutomaticGui -and !$description.realHostVerified)
$cap=Call @('capabilities','--product','photo2');Check 'Photo 2 manual compatibility capability present' ($cap.products[0].batch.manualPlanAndCheck -and !$cap.products[0].batch.nativeCli)
$cap=Call @('capabilities','--product','publisher2');Check 'Publisher 2 interchange capability without false batch adapter' ($cap.products[0].interchange.v2LocalCheck -and !$cap.products[0].batch.manualPlanAndCheck)
[ordered]@{passed=$passed.Count;checks=$passed;skipped=@();hostLaunched=$false;realV2HostVerified=$false;testMeaning='Real local plan files and synthetic PNG output fixtures, manual Photo 2 and V2 interchange compatibility only.'}|ConvertTo-Json -Depth 4
