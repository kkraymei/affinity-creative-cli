$ErrorActionPreference='Stop'
$root=(Get-Item -LiteralPath $PSScriptRoot).FullName
$ignore=Join-Path $root '.gitignore'
if(!(Test-Path -LiteralPath $ignore -PathType Leaf)){throw '.gitignore missing'}
# Exact file allowlist; directory exceptions end in a slash.
$allowed=@(Get-Content -LiteralPath $ignore | Where-Object {$_ -cmatch '^!/[A-Za-z0-9_.-]+(?:/[A-Za-z0-9_.-]+)*$'} | ForEach-Object {$_.Substring(2)} | Sort-Object -Unique)
$missing=@();$unsafe=@()
foreach($f in $allowed){
    $p=Join-Path $root $(if($IsMacOS){$f}else{$f.Replace('/','\')})
    if(!(Test-Path -LiteralPath $p -PathType Leaf)){$missing+=@($f);continue}
    $here=$root
    foreach($part in $f.Split('/')){
        $here=Join-Path $here $part
        if((Get-Item -LiteralPath $here -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){$unsafe+=@($f);break}
    }
}
$hasGit=Test-Path -LiteralPath (Join-Path $root '.git')
$trackedUnexpected=$null;$ruleMismatches=$null
if($hasGit){
    if(!(Get-Command git -ErrorAction SilentlyContinue)){throw 'Git exists but executable is unavailable'}
    # Read-only; never print non-allowlisted tracked filenames.
    $tracked=@(& git -C $root -c core.quotePath=false ls-files)
    if($LASTEXITCODE -ne 0){throw 'git ls-files failed'}
    $trackedUnexpected=@($tracked|Where-Object {$_ -cnotin $allowed}).Count
    $ruleMismatches=0
    foreach($f in $allowed){
        & git -C $root check-ignore --no-index --quiet -- $f
        if($LASTEXITCODE -eq 0){$ruleMismatches++}
        elseif($LASTEXITCODE -ne 1){throw 'Git rule check failed'}
    }
    foreach($p in @('affinity.exe','affinity','HANDOFF.md','HANDOFF-HISTORY.md','.local/private.json','.artifacts/tests/example.svg','unknown-source.cs','tests/work/example.svg','.env')){
        & git -C $root check-ignore --no-index --quiet -- $p
        if($LASTEXITCODE -eq 1){$ruleMismatches++}
        elseif($LASTEXITCODE -ne 0){throw 'Git rule check failed'}
    }
}
$valid=$allowed.Count -gt 0 -and !$missing.Count -and !$unsafe.Count -and (!$hasGit -or ($trackedUnexpected -eq 0 -and $ruleMismatches -eq 0))
[ordered]@{ok=$valid;candidateFiles=$allowed;candidateCount=$allowed.Count;missingAllowedFiles=$missing;unsafeAllowedPaths=$unsafe;gitRepositoryPresent=[bool]$hasGit;unexpectedTrackedCount=$trackedUnexpected;gitRuleMismatchCount=$ruleMismatches;note='Candidates only, not a content or secret scan; update the exact allowlist when adding intended source files.'}|ConvertTo-Json -Depth 4
if(!$valid){exit 2}
