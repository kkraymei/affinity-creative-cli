$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$exe=Join-Path $root $(if($IsMacOS){'affinity'}else{'affinity.exe'});$enc=[Text.UTF8Encoding]::new($false)
# Scratch runs are separate from tracked test source; no machine-specific paths.
$artifact=Join-Path $root '.artifacts'
$testRuns=Join-Path $artifact 'tests'
foreach($dir in @($root,$artifact,$testRuns)){
  if(Test-Path -LiteralPath $dir){
    $existing=Get-Item -LiteralPath $dir -Force
    if(!$existing.PSIsContainer -or ($existing.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Unsafe test directory: $dir"}
  }else{[void][IO.Directory]::CreateDirectory($dir)}
}
$work=Join-Path $testRuns ([Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work);$checks=@();$skip=@()
function Check([string]$name,[bool]$ok){if(!$ok){throw "FAILED: $name"};$script:checks+=@($name)}
function Call([string[]]$arguments,[int]$expected=0){
  $i=[Diagnostics.ProcessStartInfo]::new();$i.FileName=$exe;$i.WorkingDirectory=$work
  $i.Arguments=($arguments|ForEach-Object {'"'+$_+'"'}) -join ' '
  $i.UseShellExecute=$false;$i.CreateNoWindow=$true;$i.RedirectStandardOutput=$true;$i.RedirectStandardError=$true;$i.StandardOutputEncoding=$enc;$i.StandardErrorEncoding=$enc
  $p=[Diagnostics.Process]::Start($i);$out=$p.StandardOutput.ReadToEndAsync();$err=$p.StandardError.ReadToEndAsync();$p.WaitForExit();$n=$p.ExitCode;$p.Dispose()
  if($n -ne $expected){throw "Exit $n expected $expected; $arguments : $($err.Result) $($out.Result)"}
  if($n -eq 0){if($err.Result.Trim()){throw $err.Result};return ($out.Result|ConvertFrom-Json)}
  if($out.Result.Trim()){throw "Unexpected error stdout: $($out.Result)"};return ($err.Result|ConvertFrom-Json)
}
Check 'help lists entry points' ((Call @('help')).usage.Count -ge 6)
Check 'release version' ((Call @('help')).version -eq '1.1.0')
# Exercise the stream SHA-256 change through the actual CLI (opaque synthetic .af files only).
foreach($size in @(0,1,81919,81920,81921,163841)){
  $bytes=[byte[]]::new($size);([Random]::new(1234)).NextBytes($bytes)
  $leaf='digest-'+$size+'.af';[IO.File]::WriteAllBytes((Join-Path $work $leaf),$bytes)
  $reference=[Security.Cryptography.SHA256Managed]::new()
  try{$expected=[BitConverter]::ToString($reference.ComputeHash($bytes)).Replace('-','').ToLowerInvariant()}finally{$reference.Dispose()}
  $actual=Call @('inspect','--file',$leaf)
  Check ('CNG SHA-256 same as managed reference, bytes '+$size) ($actual.bytes -eq $size -and $actual.sha256 -ceq $expected)
}
$doc=Call @('doctor','--json');Check 'known identities, no host contact' ($doc.products.Count -eq 4 -and !$doc.hostContacted)
$cap=Call @('capabilities');Check 'unified first and SDK prep supported' ($cap.products[0].product -eq 'unified' -and $cap.products[0].sdk.prepare -and !$cap.products[0].sdk.cliExecutes)
Check 'V2 no SDK prep' (!($cap.products|Where-Object {$_.product -ne 'unified' -and $_.sdk.prepare}))
Check 'no fake native batch/export' (!($cap.products|Where-Object {$_.batch.nativeCli -or $_.export.nativeCli}))
Check 'unknown product' ((Call @('capabilities','--product','other') 2).code -eq 'unknown_product')
Check 'unknown argument' ((Call @('palette','--bogus') 2).code -eq 'invalid_args')
Check 'missing argument' ((Call @('palette','--colors','ff0000') 2).code -eq 'missing_argument')
$leaf=[string][char]0x8272+[char]0x677f+' demo.svg';$a=@('palette','--colors','006688,FFFFFF,ee7744','--out',$leaf)
$prev=Call $a;Check 'palette dry run' ($prev.preview -and !(Test-Path -LiteralPath (Join-Path $work $leaf)))
Check 'deterministic hash' ($prev.planHash -eq (Call $a).planHash)
Check 'short hash rejected' ((Call ($a+@('--apply','--approve','a')) 2).code -eq 'plan_not_approved')
Check 'apply alone rejected' ((Call ($a+@('--apply')) 2).code -eq 'plan_not_approved')
Check 'changed colors rejected' ((Call @('palette','--colors','000000','--out',$leaf,'--apply','--approve',$prev.planHash) 2).code -eq 'plan_not_approved')
Check 'changed destination rejected' ((Call @('palette','--colors','006688,FFFFFF,ee7744','--out','other.svg','--apply','--approve',$prev.planHash) 2).code -eq 'plan_not_approved')
$made=Call ($a+@('--apply','--approve',$prev.planHash.Substring(0,12),'--headless'))
Check 'real Unicode/space path and byte hash' ($made.completion.stage -eq 'verified' -and (Get-FileHash -LiteralPath $made.artifactPath).Hash -eq $prev.artifactSha256)
$read=Call @('inspect','--file',$made.artifactPath)
Check 'real SVG geometry' ($read.svg.rectangles -eq 3 -and $read.svg.labels -eq 3 -and $read.svg.viewBox -eq '0 0 384 104')
Check 'overwrite refused' ((Call ($a+@('--apply','--approve',$prev.planHash)) 2).code -eq 'output_exists')
Check 'traversal refused' ((Call @('palette','--colors','ff0000','--out','..\outside.svg') 2).code -eq 'unsafe_path')
Check 'outside workspace refused' ((Call @('palette','--colors','ff0000','--out',(Join-Path $root 'outside.svg')) 2).code -eq 'outside_workspace')
Check 'wrong extension' ((Call @('palette','--colors','ff0000','--out','bad.exe') 2).code -eq 'wrong_extension')
Check 'malformed color' ((Call @('palette','--colors','<xml>','--out','bad.svg') 2).code -eq 'invalid_colors')
Check 'unsupported input file' ((Call @('inspect','--file',$exe) 2).code -eq 'unsupported_format')
[IO.File]::WriteAllText((Join-Path $work 'dtd.svg'),'<!DOCTYPE svg [<!ENTITY inner "unsafe">]><svg xmlns="http://www.w3.org/2000/svg">&inner;</svg>',$enc)
Check 'DTD refused' ((Call @('inspect','--file','dtd.svg') 2).code -eq 'invalid_svg')
[IO.File]::WriteAllText((Join-Path $work 'opaque.af'),'synthetic, not a real Affinity document',$enc)
$opaque=Call @('inspect','--file','opaque.af');Check 'opaque not native validation' ($opaque.inspection -like 'Opaque*' -and $opaque.candidateProductsByExtension.Count -eq 1 -and $opaque.candidateProductsByExtension[0] -eq 'unified')
Check 'V2 refuses SDK' ((Call @('script','--product','photo2','--recipe','audit','--out','no.js') 2).code -eq 'unsupported')
Check 'invalid SDK recipe' ((Call @('script','--recipe','other','--out','no.js') 2).code -eq 'unknown_recipe')
foreach($recipe in @('audit','align-x')){
  $s=@('script','--recipe',$recipe,'--out',($recipe+'.js'));$plan=Call $s;$r=Call ($s+@('--apply','--approve',$plan.planHash))
  Check ($recipe+' verified, not run in host') ($r.completion.stage -eq 'verified' -and !$r.delivered -and (Get-FileHash -LiteralPath $r.artifactPath).Hash -eq $plan.artifactSha256)
}
foreach($gate in @('export','batch','run-script')){Check ('native gate: '+$gate) ((Call @($gate,'--headless') 2).code -eq 'requires_desktop')}
foreach($prod in $doc.products){
  if(!$prod.registered){$skip+=@('Not installed: '+$prod.id);continue}
  $lp=Call @('launch','--product',$prod.id);Check ('launch preview: '+$prod.id) ($lp.preview -and !$lp.delivered -and $lp.requiredInteraction -eq 'human')
  $op=Call @('open','--product',$prod.id,'--file',$made.artifactPath);Check ('open preview: '+$prod.id) ($op.preview -and !$op.delivered -and $op.sha256 -eq $prev.artifactSha256)
  $alt=Call @('open','--product',$prod.id,'--file',$made.artifactPath,'--method','file-contract')
  if($IsMacOS){
    Check ('Launch Services open is the only macOS method: '+$prod.id) ($op.activationMethod -eq 'file-contract' -and $alt.planHash -eq $op.planHash -and !$op.fileOpenedVerified)
    Check ('launch argument refused on macOS: '+$prod.id) ((Call @('open','--product',$prod.id,'--file',$made.artifactPath,'--method','launch-argument') 2).code -eq 'open_method_unsupported')
    continue
  }
  Check ('manifest-selected launch argument with explicit file-contract alternative: '+$prod.id) ($op.activationMethod -eq 'launch-argument' -and $alt.preview -and !$alt.delivered -and $alt.activationMethod -eq 'file-contract' -and !$alt.fileOpenedVerified -and $alt.planHash -ne $op.planHash)
}
Check 'unreviewed open method refused' ((Call @('open','--file',$made.artifactPath,'--method','shell') 2).code -eq 'invalid_open_method')
if($doc.products[0].registered -and !$IsMacOS){
  $normal=@('open','--file',$made.artifactPath);$normalPlan=Call ($normal+@('--method','file-contract'))
  $alternative=$normal+@('--method','launch-argument');$altPlan=Call $alternative
  Check 'activation method is bound to approval' ((Call ($alternative+@('--apply','--approve',$normalPlan.planHash,'--headless')) 2).code -eq 'plan_not_approved')
  Check 'alternate activation remains desktop-gated' ((Call ($alternative+@('--apply','--approve',$altPlan.planHash,'--headless')) 2).code -eq 'interaction_blocked')
}
if($doc.products[0].registered){
  $lp=@('launch');$h=Call $lp;Check 'headless blocks dispatch' ((Call ($lp+@('--apply','--approve',$h.planHash,'--headless')) 2).code -eq 'interaction_blocked')
  $op=@('open','--file','opaque.af');$h=Call $op;[IO.File]::AppendAllText((Join-Path $work 'opaque.af'),' changed',$enc)
  Check 'changed source invalidates approval' ((Call ($op+@('--apply','--approve',$h.planHash,'--headless')) 2).code -eq 'plan_not_approved')
}
if(($doc.products|Where-Object id -eq 'photo2').registered){Check 'V2 refuses unified extension' ((Call @('open','--product','photo2','--file','opaque.af') 2).code -eq 'unsupported_format')}
if(Get-Command node -ErrorAction SilentlyContinue){
  $v=& node (Join-Path $PSScriptRoot 'sdk-fixture.js') $work
  if($LASTEXITCODE -ne 0){throw 'SDK fixture failed'}
  Check 'six SDK mock scenarios' ($v -eq '6 SDK fixture scenarios passed')
}else{$skip+=@('Node optional SDK fixture')}
Check 'no abandoned stage files' (@(Get-ChildItem -LiteralPath $work -Force -Filter '.affinity-*.tmp').Count -eq 0)
[ordered]@{passed=$checks.Count;checks=$checks;skipped=$skip;workspace=$work;hostLaunched=$false}|ConvertTo-Json -Depth 4
