# Live end-to-end test: start the GUI in the background, talk to it through the named
# pipe and the CLI, confirm the settings file reflects the commands, then exit the app.
$ErrorActionPreference = 'Stop'
$exe = 'C:\Users\staro\.config\opencode\thock-win\dist\ThockWin.exe'
$cfg = Join-Path $env:APPDATA 'ThockWin\settings.json'
$tmp = 'C:\Users\staro\AppData\Local\Temp\opencode'
function RunCli([string[]]$a) {
  $p = Start-Process -FilePath $exe -ArgumentList $a -NoNewWindow -PassThru -Wait -RedirectStandardOutput "$tmp\live.out" -RedirectStandardError "$tmp\live.err"
  $o = (Get-Content "$tmp\live.out" -Encoding UTF8 -ErrorAction SilentlyContinue | Select-Object -First 2) -join ' | '
  $e = (Get-Content "$tmp\live.err" -Encoding UTF8 -ErrorAction SilentlyContinue | Select-Object -First 1)
  return "exit=$($p.ExitCode) out=$o err=$e"
}
Get-Process ThockWin -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 700

# Baseline: make sure Alpaca is selected and sound enabled
RunCli @('--set-soundpack', 'Alpaca') | Out-Null
RunCli @('set-enabled', 'true') | Out-Null

# Launch GUI hidden in tray
$gui = Start-Process -FilePath $exe -ArgumentList '--background' -PassThru
Start-Sleep -Seconds 5
$gui.Refresh()
Write-Output ("gui started pid=" + $gui.Id + " alive=" + (-not $gui.HasExited))

# 1. Single instance: launching again should exit quickly
$t0 = Get-Date
$second = Start-Process -FilePath $exe -PassThru
$second.WaitForExit(4000) | Out-Null
Write-Output ("second launch exited=" + $second.HasExited + " in " + [int]((Get-Date) - $t0).TotalMilliseconds + " ms")

# 2. Pipe: set-soundpack via raw pipe client
$uuid = 'de401889-0ccb-4522-a213-836aad88c447' # Black ABS
Write-Output ("--pipe set-soundpack: " + (RunCli @('--pipe', "set-soundpack $uuid")))
Start-Sleep -Milliseconds 1200
$s = Get-Content $cfg -Raw | ConvertFrom-Json
Write-Output ("settings after pipe set-soundpack: CurrentKeyboardId=" + $s.CurrentKeyboardId + " (expect $uuid)")

# 3. Pipe: set-enabled false
Write-Output ("--pipe set-enabled false: " + (RunCli @('--pipe', 'set-enabled false')))
Start-Sleep -Milliseconds 1200
$s = Get-Content $cfg -Raw | ConvertFrom-Json
Write-Output ("settings after pipe set-enabled false: Enabled=" + $s.Enabled + " (expect False)")

# 4. CLI set-enabled true -> goes through cmd files (no pipe needed)
Write-Output ("cli set-enabled true: " + (RunCli @('set-enabled', 'true')))
Start-Sleep -Milliseconds 1200
$s = Get-Content $cfg -Raw | ConvertFrom-Json
Write-Output ("settings after cli set-enabled true: Enabled=" + $s.Enabled + " (expect True)")

# 5. CLI --set-soundpack Alpaca while app is running -> applied via cmd file
Write-Output ("cli --set-soundpack Alpaca: " + (RunCli @('--set-soundpack', 'Alpaca')))
Start-Sleep -Milliseconds 1200
$s = Get-Content $cfg -Raw | ConvertFrom-Json
Write-Output ("settings after cli --set-soundpack Alpaca: CurrentKeyboardId=" + $s.CurrentKeyboardId + " (expect 23d8cf7b-f99b-49fc-ae84-3f99dc728ad9)")

# 6. CLI --next / --toggle
Write-Output ("cli --next: " + (RunCli @('--next')))
Start-Sleep -Milliseconds 800
$s = Get-Content $cfg -Raw | ConvertFrom-Json
Write-Output ("after --next: CurrentKeyboardId=" + $s.CurrentKeyboardId)
Write-Output ("cli --toggle: " + (RunCli @('--toggle')))
Start-Sleep -Milliseconds 800
$s = Get-Content $cfg -Raw | ConvertFrom-Json
Write-Output ("after --toggle: Enabled=" + $s.Enabled)
Write-Output ("cli --toggle: " + (RunCli @('--toggle')))
Start-Sleep -Milliseconds 800

Write-Output ("gui alive at end=" + (-not (Get-Process -Id $gui.Id -ErrorAction SilentlyContinue).HasExited))
Get-Process ThockWin -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400
$remaining = Get-Process ThockWin -ErrorAction SilentlyContinue
Write-Output ("thockwin processes remaining: " + @($remaining).Count)
