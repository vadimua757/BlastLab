<#
.SYNOPSIS
  Builds every yard model twice into temporary folders and compares SHA-256 of each .fbx and .parts.json between the
  two runs and with the committed files in Assets/_BlastLab/Art/Models/Yard/Source. Exit code 0 = identical.
.PARAMETER Blender
  Passed to build_all.ps1 (default: BLASTLAB_BLENDER or the standard 5.3 install path).
.PARAMETER SkipCommitted
  Only compare the two runs (e.g. before the first commit of a new object).
#>
param(
    [string]$Blender = "",
    [switch]$SkipCommitted
)

$ErrorActionPreference = "Stop"
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$repo = Resolve-Path (Join-Path $here "..\..")
$committed = Join-Path $repo "Assets\_BlastLab\Art\Models\Yard\Source"
$root = Join-Path $here "out\determinism"
$runs = @((Join-Path $root "run1"), (Join-Path $root "run2"))

foreach ($run in $runs) {
    if (Test-Path $run) { Remove-Item -Recurse -Force $run }
    & (Join-Path $here "build_all.ps1") -Blender $Blender -Out $run
    if (-not $?) { throw "build failed for $run" }
}

$failed = $false
$files = Get-ChildItem -Path $runs[0] -File | Where-Object { $_.Name -like "*.fbx" -or $_.Name -like "*.parts.json" } | Sort-Object Name
if ($files.Count -eq 0) { throw "no outputs in $($runs[0])" }
foreach ($f in $files) {
    $h1 = (Get-FileHash -Algorithm SHA256 $f.FullName).Hash
    $second = Join-Path $runs[1] $f.Name
    $h2 = if (Test-Path $second) { (Get-FileHash -Algorithm SHA256 $second).Hash } else { "missing" }
    $status = if ($h1 -eq $h2) { "same" } else { "DIFFERENT"; $failed = $true }
    $line = "{0,-28} run1 {1}  run2 {2}  {3}" -f $f.Name, $h1.Substring(0, 16), $h2.Substring(0, [Math]::Min(16, $h2.Length)), $status
    if (-not $SkipCommitted) {
        $mine = Join-Path $committed $f.Name
        $hc = if (Test-Path $mine) { (Get-FileHash -Algorithm SHA256 $mine).Hash } else { "missing" }
        if ($hc -ne $h1) { $failed = $true; $line += "  committed DIFFERENT ($($hc.Substring(0, [Math]::Min(16, $hc.Length))))" }
        else { $line += "  committed same" }
    }
    Write-Host $line
}

if ($failed) { Write-Host "BlastLab: determinism check FAILED"; exit 1 }
Write-Host "BlastLab: determinism check passed"
exit 0
