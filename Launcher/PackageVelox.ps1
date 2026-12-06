param(
    [Parameter(Mandatory = $true)][string]$SourceDir,
    [Parameter(Mandatory = $true)][string]$TargetDir,
    [Parameter(Mandatory = $true)][string]$LauncherExe,
    [switch]$MoveSource
)

$ErrorActionPreference = 'Stop'

$SourceDir = $SourceDir.TrimEnd('\', '/')
$TargetDir = $TargetDir.TrimEnd('\', '/')

if (-not (Test-Path -LiteralPath $SourceDir)) {
    throw "SourceDir does not exist: $SourceDir"
}

if (-not (Test-Path -LiteralPath $LauncherExe)) {
    throw "LauncherExe does not exist: $LauncherExe"
}

New-Item -ItemType Directory -Force -Path $TargetDir | Out-Null
$appDir = Join-Path $TargetDir 'app'

if ($MoveSource) {
    $stagingDir = Join-Path $TargetDir '_staging_app'
    if (Test-Path -LiteralPath $stagingDir) {
        Remove-Item -LiteralPath $stagingDir -Recurse -Force
    }
    if (Test-Path -LiteralPath $appDir) {
        Remove-Item -LiteralPath $appDir -Recurse -Force
    }

    New-Item -ItemType Directory -Force -Path $stagingDir | Out-Null

    Get-ChildItem -LiteralPath $SourceDir -Force | Where-Object {
        $_.Name -ne '_staging_app' -and $_.Name -ne 'app'
    } | ForEach-Object {
        Move-Item -LiteralPath $_.FullName -Destination $stagingDir -Force
    }

    Rename-Item -LiteralPath $stagingDir -NewName 'app'
}
else {
    New-Item -ItemType Directory -Force -Path $appDir | Out-Null
    & robocopy $SourceDir $appDir /MIR /NFL /NDL /NJH /NJS /NC /NS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) {
        throw "robocopy failed with exit code $LASTEXITCODE"
    }
}

Copy-Item -LiteralPath $LauncherExe -Destination (Join-Path $TargetDir 'Velox.exe') -Force
