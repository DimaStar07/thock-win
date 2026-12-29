# Verifies that --background starts invisible (no window placed on screen), the hook + pipe live,
# and a second plain launch/bring-up works. Uses Win32 window enumeration to prove visibility.
$ErrorActionPreference = 'Stop'
$exe = 'C:\Users\staro\.config\opencode\thock-win\dist\ThockWin.exe'
$tmp = 'C:\Users\staro\AppData\Local\Temp\opencode'
Add-Type @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class WinEnum {
  [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr lp);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
  delegate bool EnumProc(IntPtr h, IntPtr lp);
  public static List<string> VisibleWindows(int pid) {
    var res = new List<string>();
    EnumWindows((h, lp) => {
      uint p; GetWindowThreadProcessId(h, out p);
      if ((int)p == pid && IsWindowVisible(h)) {
        var t = new StringBuilder(256); GetWindowText(h, t, 256);
        var c = new StringBuilder(256); GetClassName(h, c, 256);
        res.Add(c + ":" + t);
      }
      return true;
    }, IntPtr.Zero);
    return res;
  }
  public static List<string> AllWindows(int pid) {
    var res = new List<string>();
    EnumWindows((h, lp) => {
      uint p; GetWindowThreadProcessId(h, out p);
      if ((int)p == pid) {
        var t = new StringBuilder(256); GetWindowText(h, t, 256);
        var c = new StringBuilder(256); GetClassName(h, c, 256);
        res.Add(c + ":" + t + ":visible=" + IsWindowVisible(h));
      }
      return true;
    }, IntPtr.Zero);
    return res;
  }
}
"@

function RunCli([string[]]$a) {
  $p = Start-Process -FilePath $exe -ArgumentList $a -NoNewWindow -PassThru -Wait -RedirectStandardOutput "$tmp\bg.out" -RedirectStandardError "$tmp\bg.err"
  return "exit=$($p.ExitCode) out=" + ((Get-Content "$tmp\bg.out" -Encoding UTF8 -ErrorAction SilentlyContinue | Select-Object -First 1)) + " err=" + ((Get-Content "$tmp\bg.err" -Encoding UTF8 -ErrorAction SilentlyContinue | Select-Object -First 1))
}

Get-Process ThockWin -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 700
RunCli @('--set-soundpack', 'Alpaca') | Out-Null
RunCli @('set-enabled', 'true') | Out-Null

# 1) Start silently in background
$gui = Start-Process -FilePath $exe -ArgumentList '--background' -PassThru
Start-Sleep -Seconds 4
$vis = [WinEnum]::VisibleWindows($gui.Id)
Write-Output ("background: visible windows = " + @($vis).Count + " [" + ($vis -join '; ') + "]")
Write-Output ("background: process alive = " + (-not $gui.HasExited) + " MainWindowHandle=" + $gui.MainWindowHandle)
$all = [WinEnum]::AllWindows($gui.Id)
Write-Output ("background: all windows = " + (($all | Where-Object { $_ -match 'Thock' }) -join '; '))

# 2) Pipe must still work while hidden
Write-Output ("pipe set-enabled false: " + (RunCli @('--pipe', 'set-enabled false')))
Start-Sleep -Milliseconds 900
$s = Get-Content "$env:APPDATA\ThockWin\settings.json" -Raw -Encoding UTF8 | ConvertFrom-Json
Write-Output ("after pipe: Enabled=" + $s.Enabled + " (expect False)")
RunCli @('--pipe', 'set-enabled true') | Out-Null
Start-Sleep -Milliseconds 700

# 3) Second plain launch should ask the hidden instance to show its window
$second = Start-Process -FilePath $exe -PassThru
$second.WaitForExit(4000) | Out-Null
Start-Sleep -Milliseconds 1200
$vis2 = [WinEnum]::VisibleWindows($gui.Id)
Write-Output ("after second launch: second exited=" + $second.HasExited + " visible windows = " + @($vis2).Count + " [" + ($vis2 -join '; ') + "]")

Get-Process ThockWin -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 300
Write-Output ("processes left: " + @(Get-Process ThockWin -ErrorAction SilentlyContinue).Count)
