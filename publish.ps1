param([string]$Dotnet = 'dotnet')
$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
Push-Location $PSScriptRoot
try {
    $out = Join-Path $PSScriptRoot 'dist/SNKWZ-Cleaner-V0.5.1-win-x64'
    & $Dotnet publish SNKWZ.Cleaner.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o $out --nologo
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed: $LASTEXITCODE" }
    Copy-Item -LiteralPath 'README.md','CHANGELOG.md','TEST-REPORT.md','PERFORMANCE.md','RULE-COVERAGE.md','CLEANUP-DIAGNOSTICS.md','DEVELOPMENT.md','STATUS.md','THIRD-PARTY.md','LICENSE-INFO.md','docs','rules','licenses' -Destination $out -Recurse -Force
    $dist = Split-Path $out -Parent
    $portable = Join-Path $dist 'SNKWZ-Cleaner-V0.5.1-win-x64.zip'
    $contents = Get-ChildItem -LiteralPath $out | Where-Object Name -ne 'data'
    Compress-Archive -LiteralPath $contents.FullName -DestinationPath $portable -Force
    $source = Join-Path $dist 'SNKWZ-Cleaner-V0.5.1-source.zip'
    $sources = Get-ChildItem -File | Where-Object { $_.Extension -in '.cs','.xaml','.csproj','.manifest','.ps1','.md','.ico' -or $_.Name -eq '.gitignore' }
    $sourcePaths = @($sources.FullName) + @('docs','rules','licenses')
    Compress-Archive -LiteralPath $sourcePaths -DestinationPath $source -Force
} finally {
    Pop-Location
}
