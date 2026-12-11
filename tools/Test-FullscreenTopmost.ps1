# Simulate a PowerPoint fullscreen slideshow: create a fullscreen TOPMOST window, activate it,
# then check whether the floating ball is still the topmost window under the probe point.
# Usage: powershell -File tools\Test-FullscreenTopmost.ps1 <ballX> <ballY>
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class ZTest {
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
  [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  public static IntPtr At(int x, int y) { POINT p; p.X = x; p.Y = y; return WindowFromPoint(p); }
}
"@

$ballX = [int]$args[0]
$ballY = [int]$args[1]

# Locate the app process by its executable name (the EXE is localised: "ClassRollCall" or the Chinese name).
$appProcess = Get-Process | Where-Object {
    $_.ProcessName -eq 'ClassRollCall' -or $_.ProcessName -like '*ClassRoll*' -or $_.MainWindowTitle -match 'ClassRollCall'
} | Select-Object -First 1
if ($appProcess -eq $null) {
    $appProcess = Get-Process | Where-Object { $_.ProcessName -notin @('powershell','pwsh','conhost') -and $_.Path -like '*ClassRollCall*' } | Select-Object -First 1
}
if ($appProcess -eq $null) {
    # Fall back: the process owning the probe window before the fake slideshow appears.
    $h0 = [ZTest]::At($ballX, $ballY)
    $p0 = 0
    [void][ZTest]::GetWindowThreadProcessId($h0, [ref]$p0)
    $appProcessId = $p0
} else {
    $appProcessId = $appProcess.Id
}

$probeBefore = [ZTest]::At($ballX, $ballY)
$beforePid = 0
[void][ZTest]::GetWindowThreadProcessId($probeBefore, [ref]$beforePid)

$form = New-Object System.Windows.Forms.Form
$form.FormBorderStyle = 'None'
$form.WindowState = 'Normal'
$form.StartPosition = 'Manual'
$form.Bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$form.BackColor = [System.Drawing.Color]::FromArgb(20, 20, 20)
$form.TopMost = $true
$form.ShowInTaskbar = $false
$label = New-Object System.Windows.Forms.Label
$label.Text = 'FAKE POWERPOINT FULLSCREEN (TOPMOST)'
$label.ForeColor = [System.Drawing.Color]::White
$label.Font = New-Object System.Drawing.Font('Segoe UI', 28)
$label.AutoSize = $true
$label.Location = New-Object System.Drawing.Point(60, 60)
$form.Controls.Add($label)
$form.Show()

[void][ZTest]::SetForegroundWindow($form.Handle)
[System.Windows.Forms.Application]::DoEvents()
Start-Sleep -Milliseconds 400
[void][ZTest]::SetForegroundWindow($form.Handle)
Start-Sleep -Milliseconds 2000

$probeAfter = [ZTest]::At($ballX, $ballY)
$afterPid = 0
[void][ZTest]::GetWindowThreadProcessId($probeAfter, [ref]$afterPid)
$fgPid = 0
[void][ZTest]::GetWindowThreadProcessId([ZTest]::GetForegroundWindow(), [ref]$fgPid)

Write-Host "probe point            : $ballX,$ballY"
Write-Host "app pid                : $appProcessId"
Write-Host "top window pid BEFORE  : $beforePid"
Write-Host "top window pid AFTER   : $afterPid"
Write-Host "foreground pid (fake)  : $fgPid"
if ($afterPid -eq $appProcessId) {
    Write-Host "RESULT: PASS - the floating ball is still above the topmost fullscreen window" -ForegroundColor Green
} else {
    Write-Host "RESULT: FAIL - the fullscreen window covered the floating ball" -ForegroundColor Red
}

Start-Sleep -Seconds 1
$form.Close()
$form.Dispose()