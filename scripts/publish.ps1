param(
    [string]$Configuration = "Release",
    [string[]]$Rids = @("win-x64", "osx-arm64", "linux-x64")
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
$DistRoot = Join-Path $RepoRoot "dist"

foreach ($rid in $Rids) {
    $appOut = Join-Path $DistRoot "$rid/app"
    $cliOut = Join-Path $DistRoot "$rid/cli"

    Write-Host "Publishing ParaDraft.App ($rid)..."
    dotnet publish (Join-Path $RepoRoot "src/ParaDraft.App/ParaDraft.App.csproj") `
        -c $Configuration -r $rid --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -o $appOut

    Write-Host "Publishing ParaDraft.Cli ($rid)..."
    dotnet publish (Join-Path $RepoRoot "src/ParaDraft.Cli/ParaDraft.Cli.csproj") `
        -c $Configuration -r $rid --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -o $cliOut
}

Write-Host "Done. Artifacts written to $DistRoot"
