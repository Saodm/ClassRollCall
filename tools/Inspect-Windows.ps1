Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public class WinScan {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  public struct RECT { public int L, T, R, B; }
}
'@
$targetPid = [int]$args[0]
$results = New-Object System.Collections.ArrayList
$callback = [WinScan+EnumProc]{
    param($h, $l)
    $pid2 = 0
    [void][WinScan]::GetWindowThreadProcessId($h, [ref]$pid2)
    if ($pid2 -eq $targetPid -and [WinScan]::IsWindowVisible($h)) {
        $sb = New-Object System.Text.StringBuilder 512
        [void][WinScan]::GetWindowText($h, $sb, 512)
        $cn = New-Object System.Text.StringBuilder 512
        [void][WinScan]::GetClassName($h, $cn, 512)
        $r = New-Object WinScan+RECT
        [void][WinScan]::GetWindowRect($h, [ref]$r)
        $ex = [WinScan]::GetWindowLongPtr($h, -20).ToInt64()
        [void]$results.Add([pscustomobject]@{
            Handle = $h
            Title = $sb.ToString()
            Class = $cn.ToString()
            Rect = "$($r.L),$($r.T) $($r.R - $r.L)x$($r.B - $r.T)"
            ExStyle = ('0x{0:X8}' -f $ex)
            ToolWindow = (($ex -band 0x80) -ne 0)
            Topmost = (($ex -band 0x8) -ne 0)
            NoActivate = (($ex -band 0x08000000) -ne 0)
        })
    }
    return $true
}
[void][WinScan]::EnumWindows($callback, [IntPtr]::Zero)
$results | Format-Table -AutoSize
