$ErrorActionPreference = 'Stop'
$exe = 'C:\Users\staro\.config\opencode\thock-win\dist\ThockWin.exe'
$out = 'C:\Users\staro\AppData\Local\Temp\opencode\cli.out'
$err = 'C:\Users\staro\AppData\Local\Temp\opencode\cli.err'
$tmp = 'C:\Users\staro\AppData\Local\Temp\opencode'
$runs = @(
  @('--list'),
  @('--set-soundpack', 'Alpaca'),
  @('--set-soundpack', 'Alpaca', '--brand', 'Durock'),
  @('--render', 'space', "$tmp\render-space.wav", '--pack', 'Alpaca'),
  @('--render', 'esc', "$tmp\render-esc.wav", '--pack', '"Black ABS"'),
  @('--render', 'q', "$tmp\render-q-up.wav", '--pack', 'Alpaca', '--up'),
  @('--render', 'q', "$tmp\render-q-pitch.wav", '--pack', 'Alpaca', '--pitch', '2'),
  @('--render', 'space', "$tmp\render-soft.wav", '--pack', '"Black ABS"', '--soft'),
  @('--render', 'space', "$tmp\render-mouse.wav", '--pack', 'Alpaca', '--volume', '0.5'),
  @('--next'), @('--prev'), @('--toggle'), @('--toggle'),
  @('--test', 'space', '--pack', 'Alpaca'),
  @('--set-soundpack', 'Orochi V2', '--mouse'),
  @('--list')
)
foreach ($a in $runs) {
  if (Test-Path $out) { Remove-Item $out -Force }
  if (Test-Path $err) { Remove-Item $err -Force }
  $p = Start-Process -FilePath $exe -ArgumentList $a -NoNewWindow -PassThru -Wait -RedirectStandardOutput $out -RedirectStandardError $err
  Write-Output ("== " + ($a -join ' ') + "  exit=" + $p.ExitCode)
  if (Test-Path $out) { Get-Content $out -Encoding UTF8 | Select-Object -First 5 | ForEach-Object { "   " + $_ } }
  if (Test-Path $err) { $e = Get-Content $err -Encoding UTF8; if ($e) { "   ERR: " + ($e | Select-Object -First 2) } }
}
