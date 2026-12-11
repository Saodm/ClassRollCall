using System.Windows;
using System.Windows.Input;

namespace ClassRollCall.App.Views.Dialogs;

/// <summary>通用输入对话框：单行（改名）与多行（批量添加学生）两种模式。</summary>
public partial class InputDialog : Window
{
    private InputDialog()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            var box = ValueBox.Visibility == Visibility.Visible ? ValueBox : ValueBoxMulti;
            box.Focus();
            if (box is System.Windows.Controls.TextBox tb)
            {
                tb.SelectAll();
            }
        };
    }

    public string Value { get; private set; } = string.Empty;

    /// <summary>单行输入。</summary>
    public static string? Prompt(Window? owner, string title, string prompt, string initial = "", string? hint = null,
        string okText = "确定")
    {
        var dialog = new InputDialog
        {
            Title = title,
        };
        if (owner is not null && owner.IsVisible)
        {
            dialog.Owner = owner;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        dialog.PromptText.Text = prompt;
        dialog.ValueBox.Text = initial;
        dialog.OkButton.Content = okText;
        dialog.ValueBoxMulti.Visibility = Visibility.Collapsed;
        dialog.ValueBox.Visibility = Visibility.Visible;
        if (!string.IsNullOrEmpty(hint))
        {
            dialog.HintText.Text = hint;
        }
        else
        {
            dialog.HintText.Visibility = Visibility.Collapsed;
        }

        return dialog.ShowDialog() == true ? dialog.Value : null;
    }

    /// <summary>多行输入（用于"批量添加学生"，每行一个姓名）。</summary>
    public static string? PromptMultiline(Window? owner, string title, string prompt, string? hint = null,
        string okText = "确定")
    {
        var dialog = new InputDialog();
        dialog.Title = title;
        if (owner is not null && owner.IsVisible)
        {
            dialog.Owner = owner;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        dialog.PromptText.Text = prompt;
        dialog.OkButton.Content = okText;
        dialog.ValueBox.Visibility = Visibility.Collapsed;
        dialog.ValueBoxMulti.Visibility = Visibility.Visible;
        dialog.Width = 460;
        dialog.Height = 360;
        dialog.HintText.Text = hint ?? "每行一个姓名；空行会被忽略；允许重名（内部为不同学生）。";
        dialog.Loaded += (_, _) => dialog.ValueBoxMulti.Focus();

        return dialog.ShowDialog() == true ? dialog.Value : null;
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        Value = ValueBox.Visibility == Visibility.Visible ? ValueBox.Text : ValueBoxMulti.Text;
        if (string.IsNullOrWhiteSpace(Value))
        {
            DialogResult = false;
            Close();
            return;
        }

        DialogResult = true;
        Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        DialogHelper.EnsureForeground(this);
    }
}

internal static class DialogHelper
{
    /// <summary>对话框激活并置前（避免在 PPT 全屏等场景下被遮住）。</summary>
    public static void EnsureForeground(Window window)
    {
        try
        {
            var helper = new System.Windows.Interop.WindowInteropHelper(window);
            if (helper.Handle != IntPtr.Zero)
            {
                Native.NativeMethods.SetWindowPos(helper.Handle, Native.NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
                    Native.NativeMethods.SWP_NOMOVE | Native.NativeMethods.SWP_NOSIZE);
                Native.NativeMethods.SetWindowPos(helper.Handle, Native.NativeMethods.HWND_NOTOPMOST, 0, 0, 0, 0,
                    Native.NativeMethods.SWP_NOMOVE | Native.NativeMethods.SWP_NOSIZE);
            }

            window.Activate();
            window.Focus();
        }
        catch
        {
            // 忽略激活失败。
        }
    }
}
