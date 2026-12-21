[CmdletBinding()]
param(
    [string]$Version = "0.1.0",
    [string]$OutputDir = "Releases",
    [string]$PublishDir = "publish\win-x64",
    [string]$DeltaFromRepoUrl = "",
    [string]$GitHubToken = "",
    [switch]$SkipTests
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path

function Resolve-RepoPath {
    param([string]$PathValue)
    if ([System.IO.Path]::IsPathRooted($PathValue)) {
        return $PathValue
    }
    return Join-Path $repoRoot $PathValue
}

function Invoke-DotNet {
    param([string[]]$Arguments)
    Write-Host ">> dotnet $($Arguments -join ' ')" -ForegroundColor Cyan
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet command failed with exit code $LASTEXITCODE."
    }
}

$cleanVersion = $Version.Trim().TrimStart('v', 'V')
if ($cleanVersion -notmatch '^\d+\.\d+\.\d+([\-+][0-9A-Za-z\.\-]+)?$') {
    throw "Invalid SemVer 2.0 version '$Version'. Expected format like '1.0.0' or '1.0.0-beta.1'."
}

$resolvedPublishDir = Resolve-RepoPath $PublishDir
$resolvedOutputDir = Resolve-RepoPath $OutputDir
$csprojPath = Join-Path $repoRoot "src\ParaDraft.App\ParaDraft.App.csproj"
$solutionPath = Join-Path $repoRoot "ParaDraft2D.sln"
$iconPath = Join-Path $repoRoot "src\ParaDraft.App\Assets\ParaDraft2D.ico"

Push-Location $repoRoot
try {
    if (-not $SkipTests) {
        Invoke-DotNet @("test", $solutionPath, "-c", "Release")
    }

    if (Test-Path $resolvedPublishDir) {
        Remove-Item -Path $resolvedPublishDir -Recurse -Force
    }
    New-Item -Path $resolvedPublishDir -ItemType Directory -Force | Out-Null
    New-Item -Path $resolvedOutputDir -ItemType Directory -Force | Out-Null

    Invoke-DotNet @(
        "publish", $csprojPath,
        "-c", "Release",
        "-r", "win-x64",
        "--self-contained", "false",
        "-p:Version=$cleanVersion",
        "-p:IncludeSourceRevisionInInformationalVersion=false",
        "-o", $resolvedPublishDir
    )

    Invoke-DotNet @("tool", "restore")

    if (-not [string]::IsNullOrWhiteSpace($DeltaFromRepoUrl)) {
        $downloadArgs = @(
            "vpk", "download", "github",
            "--repoUrl", $DeltaFromRepoUrl,
            "--outputDir", $resolvedOutputDir
        )
        if (-not [string]::IsNullOrWhiteSpace($GitHubToken)) {
            $downloadArgs += @("--token", $GitHubToken)
        }

        Write-Host ">> dotnet $($downloadArgs -join ' ')" -ForegroundColor Cyan
        & dotnet @downloadArgs
        if ($LASTEXITCODE -ne 0) {
            Write-Warning "Could not download previous release from '$DeltaFromRepoUrl' (expected on initial release). Continuing without delta baseline."
        }
    }

    Invoke-DotNet @(
        "vpk", "pack",
        "--packId", "ParaDraft2D",
        "--packTitle", "ParaDraft2D",
        "--packAuthors", "Jan Hruby",
        "--packVersion", $cleanVersion,
        "--packDir", $resolvedPublishDir,
        "--runtime", "win-x64",
        "--framework", "net10.0-x64",
        "--noPortable",
        "--mainExe", "ParaDraft.App.exe",
        "--icon", $iconPath,
        "--outputDir", $resolvedOutputDir
    )

    Write-Host "`nGenerated Velopack release artifacts in '$resolvedOutputDir':" -ForegroundColor Green
    Get-ChildItem -Path $resolvedOutputDir -File | Sort-Object Name | ForEach-Object {
        $sizeMb = [Math]::Round($_.Length / 1MB, 2)
        Write-Host ("  - {0} ({1} MB)" -f $_.Name, $sizeMb)
    }
}
finally {
    Pop-Location
}
