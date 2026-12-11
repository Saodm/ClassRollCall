# Fill the "Open file" dialog path and confirm it via UI Automation + WM_COMMAND(IDOK).
# ASCII-only on purpose: PowerShell 5.1 reads .ps1 as ANSI unless it has a BOM.
param([string]$FullPath)

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type -TypeDefinition @"
using System; using System.Text; using System.Runtime.InteropServices;
public class DlgOpen {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
  public static IntPtr Find(IntPtr any) { return IntPtr.Zero; }
}
"@

$proc = Get-Process ClassRollCall -ErrorAction SilentlyContinue | Select-Object -First 1
if ($proc -eq $null) { Write-Host 'app not running'; exit 1 }

$handles = New-Object System.Collections.ArrayList
$cb = [DlgOpen+EnumProc]{
    param($h, $l)
    $pid2 = 0
    [void][DlgOpen]::GetWindowThreadProcessId($h, [ref]$pid2)
    if ($pid2 -eq $proc.Id -and [DlgOpen]::IsWindowVisible($h)) {
        $sb = New-Object System.Text.StringBuilder 256
        [void][DlgOpen]::GetClassName($h, $sb, 256)
        if ($sb.ToString() -eq '#32770') { [void]$handles.Add($h) }
    }
    return $true
}
[void][DlgOpen]::EnumWindows($cb, [IntPtr]::Zero)

if ($handles.Count -eq 0) { Write-Host 'no dialog found'; exit 1 }

$dlgHandle = [IntPtr]$handles[0]
$dlg = [System.Windows.Automation.AutomationElement]::FromHandle($dlgHandle)
$all = $dlg.FindAll([System.Windows.Automation.TreeScope]::Descendants,
    [System.Windows.Automation.Condition]::TrueCondition)

$typed = $false
foreach ($e in $all) {
    $c = $e.Current
    if ($c.ControlType -eq [System.Windows.Automation.ControlType]::Edit -and $c.AutomationId -eq '1001') {
        $e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($FullPath)
        $typed = $true
        break
    }
}

Write-Host ("filename edit typed: " + $typed)
if (-not $typed) { exit 1 }
Start-Sleep -Milliseconds 700

# WM_COMMAND with wParam = IDOK(1) triggers the dialog's default "Open" action.
[void][DlgOpen]::PostMessage($dlgHandle, 0x0111, [IntPtr]1, [IntPtr]::Zero)
Write-Host 'posted IDOK'
