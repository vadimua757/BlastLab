<#
.SYNOPSIS
  Builds the BlastLab yard models (TASK 016) headlessly with Blender 5.3.1: FBX + <id>.parts.json per object.
.PARAMETER Blender
  Path to blender.exe. Default: $env:BLASTLAB_BLENDER, else C:\Program Files\Blender Foundation\Blender 5.3\blender.exe.
.PARAMETER Out
  Output folder. Default: Assets/_BlastLab/Art/Models/Yard/Source (the committed sources).
.PARAMETER Only
  Object ids to build (default: all scripts listed in $Objects).
.EXAMPLE
  pwsh Tools/Blender/build_all.ps1
  pwsh Tools/Blender/build_all.ps1 -Out Tools/Blender/out -Only prop_car_sedan
#>
param(
    [string]$Blender = "",
    [string]$Out = "",
    [string[]]$Only = @()
)

$ErrorActionPreference = "Stop"
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$repo = Resolve-Path (Join-Path $here "..\..")

# One script per object, in build order. 016a.2 adds block_shed_wood.
$Objects = @("prop_car_sedan")

if (-not $Blender) { $Blender = $env:BLASTLAB_BLENDER }
if (-not $Blender) { $Blender = "C:\Program Files\Blender Foundation\Blender 5.3\blender.exe" }
if (-not (Test-Path $Blender)) { throw "Blender not found: $Blender (use -Blender or BLASTLAB_BLENDER)" }
if (-not $Out) { $Out = Join-Path $repo "Assets\_BlastLab\Art\Models\Yard\Source" }
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$Out = (Resolve-Path $Out).Path

$versionLine = (& $Blender --version 2>$null | Select-Object -First 1)
Write-Host "BlastLab: $versionLine ($Blender)"
if ($versionLine -notmatch "^Blender 5\.3\.") { throw "Blender 5.3.x is required, found: $versionLine" }
if ($versionLine -notmatch "^Blender 5\.3\.1\b") { Write-Warning "Tested with Blender 5.3.1; run verify_determinism.ps1 and compare with the committed files." }

# Blender's embedded Python ignores PYTHONHASHSEED; the scripts patch the FBX exporter's hash instead. Set anyway.
$env:PYTHONHASHSEED = "0"

$selected = if ($Only.Count -gt 0) { $Only } else { $Objects }
foreach ($id in $selected) {
    $script = Join-Path $here "$id.py"
    if (-not (Test-Path $script)) { throw "No script for $id ($script)" }
    Write-Host "BlastLab: building $id -> $Out"
    & $Blender -b --factory-startup --python-exit-code 1 -P $script -- --out $Out
    if ($LASTEXITCODE -ne 0) { throw "Blender failed for $id (exit $LASTEXITCODE)" }
    foreach ($ext in @(".fbx", ".parts.json")) {
        $file = Join-Path $Out "$id$ext"
        if (-not (Test-Path $file)) { throw "Missing output $file" }
        $hash = (Get-FileHash -Algorithm SHA256 $file).Hash
        Write-Host ("BlastLab: {0,-28} {1}" -f "$id$ext", $hash)
    }
}
Write-Host "BlastLab: done."
