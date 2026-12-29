# Собирает установщик (Inno Setup) или portable zip для Thock for Windows.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build-installer.ps1 [-PortableOnly]
param(
  [switch]$PortableOnly
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$dist = Join-Path $root 'dist'
$exe = Join-Path $dist 'ThockWin.exe'
if (!(Test-Path $exe)) { throw "Сначала соберите приложение: build.ps1 (нет $exe)" }
$version = '1.1.0'
$setupName = "ThockWin-Setup-$version.exe"

# Inno Setup не обязателен: portable zip собирается всегда
$zip = Join-Path $dist "ThockWin-$version-portable-win-x64.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
# В portable zip: exe, README, лицензии/README реестра
$stage = Join-Path $env:TEMP ("thockwin-portable-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $stage -Force | Out-Null
Copy-Item $exe $stage
Copy-Item (Join-Path $root 'README.md') $stage -ErrorAction SilentlyContinue
Copy-Item (Join-Path $root 'CHANGELOG.md') $stage -ErrorAction SilentlyContinue
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -CompressionLevel Optimal
Remove-Item $stage -Recurse -Force
Write-Output ("portable zip: " + $zip + " (" + [math]::Round((Get-Item $zip).Length / 1MB, 1) + " MB)")

if ($PortableOnly) { exit 0 }

# Поиск ISCC: PATH, Program Files, локальная установка
$iscc = $null
foreach ($cand in @(
    (Get-Command iscc -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -ErrorAction SilentlyContinue),
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
)) {
  if ($cand -and (Test-Path $cand)) { $iscc = $cand; break }
}
if (-not $iscc) {
  Write-Output "Inno Setup 6 не найден: установщик не собран, есть portable zip (и .iss лежит в scripts\thockwin.iss)."
  exit 0
}

$iss = Join-Path $root 'scripts\thockwin.iss'
& $iscc "/DMyAppVersion=$version" "/O$dist" $iss
if ($LASTEXITCODE -ne 0) { throw "ISCC failed" }
Write-Output ("installer: " + (Join-Path $dist $setupName))
