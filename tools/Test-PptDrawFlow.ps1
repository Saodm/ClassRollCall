# Open a fake PowerPoint fullscreen slideshow, click the ball while it is open, and verify the panel
# appears on top and a draw completes. ASCII-only script (PowerShell 5.1 reads .ps1 as ANSI).
# Usage: powershell -File tools\Test-PptDrawFlow.ps1 <ballX> <ballY>
param([int]$BallX, [int]$BallY)

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices;
public class PptFlow {
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
  [StructLayout(LayoutKind.Sequential)] public struct MI { public int dx,dy,mouseData,dwFlags,time; public IntPtr e; }
  [StructLayout(LayoutKind.Sequential)] public struct IN { public int type; public MI mi; }
  [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
  [DllImport("user32.dll")] public static extern uint SendInput(uint n, IN[] i, int s);
  static void Ev(int f){ IN[] a=new IN[1]; a[0].type=0; a[0].mi.dwFlags=f; SendInput(1,a,Marshal.SizeOf(typeof(IN))); }
  public static void Click(int x,int y){ SetCursorPos(x,y); System.Threading.Thread.Sleep(150); Ev(0x0002); System.Threading.Thread.Sleep(60); Ev(0x0004); }
  public static uint PidAt(int x,int y){ POINT p; p.X=x; p.Y=y; uint q=0; GetWindowThreadProcessId(WindowFromPoint(p), out q); return q; }
}
"@

$form = New-Object System.Windows.Forms.Form
$form.FormBorderStyle = 'None'
$form.StartPosition = 'Manual'
$form.Bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$form.BackColor = [System.Drawing.Color]::FromArgb(18, 18, 18)
$form.TopMost = $true
$form.ShowInTaskbar = $false
$label = New-Object System.Windows.Forms.Label
$label.Text = 'FAKE POWERPOINT SLIDESHOW'
$label.ForeColor = [System.Drawing.Color]::White
$label.Font = New-Object System.Drawing.Font('Segoe UI', 30)
$label.AutoSize = $true
$label.Location = New-Object System.Drawing.Point(70, 70)
$form.Controls.Add($label)
$form.Show()
[void][PptFlow]::SetForegroundWindow($form.Handle)
Start-Sleep -Milliseconds 500
[void][PptFlow]::SetForegroundWindow($form.Handle)
Start-Sleep -Milliseconds 1500

$beforePid = [PptFlow]::PidAt($BallX, $BallY)
Write-Host "top window pid at ball, slideshow open: $beforePid"

# Click the ball while the fake slideshow stays fullscreen.
[PptFlow]::Click($BallX, $BallY)
Start-Sleep -Milliseconds 1800

$shot = New-Object System.Drawing.Bitmap([System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Width, [System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Height)
$g = [System.Drawing.Graphics]::FromImage($shot)
$g.CopyFromScreen(0, 0, 0, 0, $shot.Size)
$g.Dispose()
$out = 'C:\Users\Administrator\Desktop\project\dmq\_spike\ppt_flow.png'
$shot.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
$shot.Dispose()
Write-Host "screenshot: $out"

Write-Host 'Click the 1-person draw button (panel is left of the ball).'
[PptFlow]::Click(($BallX - 269), ($BallY + 74))
Start-Sleep -Milliseconds 1600
$shot2 = New-Object System.Drawing.Bitmap([System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Width, [System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Height)
$g2 = [System.Drawing.Graphics]::FromImage($shot2)
$g2.CopyFromScreen(0, 0, 0, 0, $shot2.Size)
$g2.Dispose()
$out2 = 'C:\Users\Administrator\Desktop\project\dmq\_spike\ppt_flow_draw.png'
$shot2.Save($out2, [System.Drawing.Imaging.ImageFormat]::Png)
$shot2.Dispose()
Write-Host "screenshot: $out2"

Start-Sleep -Milliseconds 400
$form.Close()
$form.Dispose()
