using System.Windows;
using System.Windows.Media;

namespace ClassRollCall.App.Native;

/// <summary>
/// 低层鼠标钩子（WH_MOUSE_LL）。
///
/// 用途：点名面板要求"点击面板以外的任何地方就关闭面板"。
/// WPF 的 LostFocus / Deactivated 做不到这一点，因为面板本身可能从未获得焦点
/// （它刻意不抢 PowerPoint 的键盘焦点），此时点外面不会有任何失焦事件。
/// 因此这里用系统级低层鼠标钩子，在鼠标按下时判断坐标是否落在面板矩形内。
///
/// 钩子只做判断、不吞消息（始终返回 CallNextHookEx），不影响其它程序；
/// 回调里只投递一个 Dispatcher 通知，不做任何界面操作。
/// </summary>
internal sealed class LowLevelMouseHook : IDisposable
{
    private const int WH_MOUSE_LL = 14;
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_RBUTTONDOWN = 0x0204;
    private const int WM_MBUTTONDOWN = 0x0207;
    private const int WM_NCLBUTTONDOWN = 0x00A1;

    private readonly NativeMethods.LowLevelMouseProc _proc;
    private readonly Func<NativeMethods.POINT, bool> _shouldClose;
    private readonly Action _onClickOutside;
    private IntPtr _hookHandle = IntPtr.Zero;
    private bool _disposed;

    /// <param name="shouldClose">返回 true 表示这次点击落在"外部"，应当关闭。</param>
    /// <param name="onClickOutside">判定为外部点击后的回调（在钩子线程内触发，调用方需自行切回 UI 线程）。</param>
    public LowLevelMouseHook(Func<NativeMethods.POINT, bool> shouldClose, Action onClickOutside)
    {
        _shouldClose = shouldClose;
        _onClickOutside = onClickOutside;
        _proc = HookCallback;
        _hookHandle = NativeMethods.SetWindowsHookEx(WH_MOUSE_LL, _proc, IntPtr.Zero, 0);
    }

    public bool IsInstalled => _hookHandle != IntPtr.Zero;

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (nCode >= 0 && !_disposed)
            {
                var message = wParam.ToInt32();
                if (message is WM_LBUTTONDOWN or WM_RBUTTONDOWN or WM_MBUTTONDOWN or WM_NCLBUTTONDOWN)
                {
                    if (NativeMethods.GetCursorPos(out var point) && _shouldClose(point))
                    {
                        _onClickOutside();
                    }
                }
            }
        }
        catch
        {
            // 钩子回调里绝不能抛异常，否则会被系统摘下钩子。
        }

        return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_hookHandle != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_hookHandle);
            _hookHandle = IntPtr.Zero;
        }
    }
}
