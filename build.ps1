# builds ThockWin (self-contained single exe + NAudio dlls) into dist\
# Usage: powershell -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dotnet = 'C:\Users\staro\.config\opencode\tools\dotnet8\dotnet.exe'
if (!(Test-Path $dotnet)) { throw "dotnet 8 SDK not found at $dotnet" }
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$proj = Join-Path $root 'src\ThockWin\ThockWin.csproj'
$out = Join-Path $root 'dist'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
& $dotnet publish $proj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=none -p:DebugSymbols=false -p:EnableCompressionInSingleFile=true -o $out
if ($LASTEXITCODE -ne 0) { throw "publish failed" }
# remove files that are redundant next to the single-file exe (NAudio is still copied separately, keep it)
Remove-Item (Join-Path $out 'ThockWin.pdb') -ErrorAction SilentlyContinue
Write-Output ("dist: " + ((Get-ChildItem $out | Measure-Object Length -Sum).Sum / 1MB).ToString('0.0') + " MB, " + (Get-ChildItem $out).Count + " files")
