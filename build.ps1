$ErrorActionPreference='Stop'
if($IsMacOS){& (Join-Path $PSScriptRoot 'build.sh');exit $LASTEXITCODE}
$root=(Get-Item -LiteralPath $PSScriptRoot).FullName
function Require-Directory([string]$path){
    if(Test-Path -LiteralPath $path){
        $existing=Get-Item -LiteralPath $path
        if(!$existing.PSIsContainer -or ($existing.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Unsafe build directory: $path"}
    }else{[void][IO.Directory]::CreateDirectory($path)}
}
Require-Directory $root
$artifact=Join-Path $root '.artifacts'
Require-Directory $artifact
$builds=Join-Path $artifact 'build'
Require-Directory $builds
$stage=Join-Path $builds ([Guid]::NewGuid().ToString('N'))
Require-Directory $stage
$c=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $c)) {$c=Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'}
if (-not (Test-Path -LiteralPath $c)) {throw 'Windows .NET Framework compiler missing.'}
$src='App.cs','SafeIO.cs','Assets.cs','Products.cs','McpOwner.cs','McpWire.cs','NativeOps.cs','WorkflowOps.cs','V2Batch.cs','CommandInfo.cs' | ForEach-Object {Join-Path $root $_}
$built=Join-Path $stage 'affinity.exe'
& $c /nologo /optimize+ /target:exe /platform:anycpu /r:System.Core.dll /r:System.Xml.dll /r:System.Xml.Linq.dll /r:System.Web.Extensions.dll ("/out:"+$built) ("/resource:"+(Join-Path $root "Workflow.js")+",Affinity.Workflow.js") $src
if($LASTEXITCODE -ne 0){throw "Build failed ($LASTEXITCODE)"}
# Preserve the entry point; keep a backup of the previous executable instead of silently discarding it.
$entry=Join-Path $root 'affinity.exe'
$publish=Join-Path $stage 'publish.exe'
[IO.File]::Copy($built,$publish,$false)
if(Test-Path -LiteralPath $entry){
    $prior=Get-Item -LiteralPath $entry
    if($prior.PSIsContainer -or ($prior.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unsafe launcher path'}
    [IO.File]::Replace($publish,$entry,(Join-Path $stage 'previous-affinity.exe'))
}else{[IO.File]::Move($publish,$entry)}
'Built affinity.exe (local artifacts and previous executable retained in .artifacts/build/)'
