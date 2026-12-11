Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public class MouseInput {
  [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx, dy, mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
  [StructLayout(LayoutKind.Sequential)] public struct INPUT { public int type; public MOUSEINPUT mi; }
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern uint SendInput(uint n, INPUT[] inputs, int size);
  public static void Click(int x, int y) {
    SetCursorPos(x, y);
    System.Threading.Thread.Sleep(120);
    INPUT[] down = new INPUT[1];
    down[0].type = 0;
    down[0].mi.dwFlags = 0x0002; // LEFTDOWN
    INPUT[] up = new INPUT[1];
    up[0].type = 0;
    up[0].mi.dwFlags = 0x0004; // LEFTUP
    SendInput(1, down, Marshal.SizeOf(typeof(INPUT)));
    System.Threading.Thread.Sleep(60);
    SendInput(1, up, Marshal.SizeOf(typeof(INPUT)));
  }
  public static void RightClick(int x, int y) {
    SetCursorPos(x, y);
    System.Threading.Thread.Sleep(120);
    INPUT[] down = new INPUT[1];
    down[0].type = 0;
    down[0].mi.dwFlags = 0x0008; // RIGHTDOWN
    INPUT[] up = new INPUT[1];
    up[0].type = 0;
    up[0].mi.dwFlags = 0x0010; // RIGHTUP
    SendInput(1, down, Marshal.SizeOf(typeof(INPUT)));
    System.Threading.Thread.Sleep(60);
    SendInput(1, up, Marshal.SizeOf(typeof(INPUT)));
  }
}
'@
$mode = $args[0]
$x = [int]$args[1]
$y = [int]$args[2]
if ($mode -eq 'right') { [MouseInput]::RightClick($x, $y) } else { [MouseInput]::Click($x, $y) }
Write-Host "clicked $mode at $x,$y"
