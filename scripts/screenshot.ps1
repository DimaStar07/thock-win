# Launches the GUI, waits for the window, captures a PNG of it, then closes the process.
param(
  [string]$Exe = 'C:\Users\staro\.config\opencode\thock-win\dist\ThockWin.exe',
  [string]$Out = 'C:\Users\staro\.config\opencode\thock-win\docs\screenshot-main.png',
  [int]$WaitSeconds = 5,
  [string]$Tab = ''
)
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class DpiAware {
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
  public static void Enable() { try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch {} }
}
"@
[DpiAware]::Enable()
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class WinApi {
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
  [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
  public struct POINT { public int X, Y; }
  public static void ClickWindowAt(int screenX, int screenY) {
    var pt = new POINT { X = screenX, Y = screenY };
    IntPtr child = WindowFromPoint(pt);
    // Walk up to the top-level window to make sure it belongs to the app we want
    IntPtr root = child;
    IntPtr parent;
    while ((parent = GetParent(root)) != IntPtr.Zero) root = parent;
    if (child != IntPtr.Zero) {
      IntPtr lp = new IntPtr((screenY << 16) | (screenX & 0xFFFF));
      PostMessage(child, 0x0201, new IntPtr(1), lp); // WM_LBUTTONDOWN
      System.Threading.Thread.Sleep(60);
      PostMessage(child, 0x0202, IntPtr.Zero, lp);   // WM_LBUTTONUP
    }
  }
  [DllImport("user32.dll")] public static extern IntPtr GetParent(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
  public struct RECT { public int Left, Top, Right, Bottom; }
  public static void ClickAt(int x, int y) {
    SetCursorPos(x, y);
    System.Threading.Thread.Sleep(100);
    mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
    System.Threading.Thread.Sleep(60);
    mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
  }
}
"@
Get-Process ThockWin -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 600
$p = Start-Process -FilePath $Exe -PassThru
$deadline = (Get-Date).AddSeconds(15)
$h = [IntPtr]::Zero
while ((Get-Date) -lt $deadline) {
  Start-Sleep -Milliseconds 400
  $p.Refresh()
  if ($p.HasExited) { Write-Output 'APP EXITED'; exit 1 }
  if ($p.MainWindowHandle -ne [IntPtr]::Zero) {
    $h = $p.MainWindowHandle
    $rc = New-Object WinApi+RECT
    [WinApi]::GetWindowRect($h, [ref]$rc) | Out-Null
    if (($rc.Right - $rc.Left) -ge 400) { break }
  }
}
if ($h -eq [IntPtr]::Zero) { Write-Output 'NO WINDOW'; try { $p.Kill() } catch {}; exit 1 }
[WinApi]::ShowWindow($h, 9) | Out-Null
# Bring to front (topmost, without stealing keyboard focus) so mouse clicks land on our window
[WinApi]::SetWindowPos($h, [IntPtr](-1), 0, 0, 0, 0, 0x0003) | Out-Null
[WinApi]::SetWindowPos($h, [IntPtr](-2), 0, 0, 0, 0, 0x0003) | Out-Null
Start-Sleep -Seconds $WaitSeconds
$r = New-Object WinApi+RECT
[WinApi]::GetWindowRect($h, [ref]$r) | Out-Null
$w = $r.Right - $r.Left; $hh = $r.Bottom - $r.Top
Write-Output ("window: " + $r.Left + "," + $r.Top + " " + $w + "x" + $hh + " title=" + $p.MainWindowTitle)
# Tab clicks: custom tab bar sits right below the header; coordinates scale with DPI.
if ($Tab -ne '') {
  $tabs = @{ 'keyboard' = 0; 'mouse' = 1; 'sound' = 2; 'library' = 3; 'about' = 4 }
  $idx = $tabs[$Tab.ToLower()]
  $s = $w / 980.0
  $x = [int]($r.Left + (8 + $idx * 136 + 66) * $s)
  $y = [int]($r.Top + (31 + 82 + 21) * $s)
  [WinApi]::SetCursorPos($x, $y) | Out-Null
  Start-Sleep -Milliseconds 150
  $target = [WinApi]::WindowFromPoint((New-Object WinApi+POINT -Property @{X=$x;Y=$y}))
  Write-Output ("click at " + $x + "," + $y + " target hwnd=" + $target)
  [WinApi]::ClickAt($x, $y)
  Start-Sleep -Seconds 2
}
$bmp = New-Object System.Drawing.Bitmap($w, $hh)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$hdc = $g.GetHdc()
$ok = [WinApi]::PrintWindow($h, $hdc, 2)
$g.ReleaseHdc($hdc)
if (-not $ok -or $ok -eq $false) {
  # fallback: copy from screen after forcing foreground
  [WinApi]::SetForegroundWindow($h) | Out-Null
  Start-Sleep -Milliseconds 400
  $g.CopyFromScreen($r.Left, $r.Top, 0, 0, (New-Object System.Drawing.Size($w, $hh)))
}
$dir = Split-Path -Parent $Out
if (!(Test-Path $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
$bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
Write-Output ("saved " + $Out)
try { $p.CloseMainWindow() | Out-Null } catch {}
Start-Sleep -Milliseconds 500
try { $p.Kill() } catch {}
