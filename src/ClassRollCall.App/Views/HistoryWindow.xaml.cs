using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using ClassRollCall.App.Services;
using ClassRollCall.Core;

namespace ClassRollCall.App.Views;

/// <summary>
/// 抽取历史记录窗口：按班级筛选、搜索姓名、导出为 CSV、清空。
/// 数据来自 draw_history 表（每次抽取成功后自动写入）。
/// </summary>
public partial class HistoryWindow : Window
{
    private readonly AppHost _host;
    private List<DrawHistoryEntry> _all = new();
    private bool _suppressFilter;

    public HistoryWindow(AppHost host, long initialClassId)
    {
        _host = host;
        InitializeComponent();
        Loaded += (_, _) =>
        {
            var icon = AppIcon.Load();
            if (icon is not null)
            {
                Icon = icon;
            }

            LoadClassFilter(initialClassId);
            Reload();
        };
    }

    private void LoadClassFilter(long initialClassId)
    {
        _suppressFilter = true;
        try
        {
            ClassFilter.Items.Clear();
            ClassFilter.Items.Add(new ComboBoxItem { Content = "全部班级", Tag = 0L });

            foreach (var cls in _host.Classes.GetAll())
            {
                ClassFilter.Items.Add(new ComboBoxItem { Content = cls.Name, Tag = cls.Id });
            }

            ClassFilter.SelectedIndex = 0;
            for (var i = 0; i < ClassFilter.Items.Count; i++)
            {
                if (ClassFilter.Items[i] is ComboBoxItem item && item.Tag is long id && id == initialClassId)
                {
                    ClassFilter.SelectedIndex = i;
                    break;
                }
            }
        }
        finally
        {
            _suppressFilter = false;
        }
    }

    private void Reload()
    {
        var classId = ClassFilter.SelectedItem is ComboBoxItem { Tag: long id } ? id : 0L;
        _all = _host.History.GetRecent(HistoryService.MaxEntries, classId).ToList();

        var total = _host.History.Count();
        SummaryText.Text = classId == 0
            ? $"共 {total} 条"
            : $"共 {total} 条（当前筛选 {_all.Count} 条）";

        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var keyword = SearchBox.Text.Trim();
        var rows = string.IsNullOrEmpty(keyword)
            ? _all
            : _all.Where(h => h.Names.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                              h.ClassName.Contains(keyword, StringComparison.OrdinalIgnoreCase)).ToList();

        HistoryGrid.ItemsSource = rows;
    }

    private void OnFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_suppressFilter && IsLoaded)
        {
            Reload();
        }
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        if (IsLoaded)
        {
            ApplyFilter();
        }
    }

    private void OnHistoryDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (HistoryGrid.SelectedItem is not DrawHistoryEntry entry)
        {
            return;
        }

        MessageBox.Show(this, $"班级：{entry.ClassName}\n时间：{entry.CreatedAt:yyyy-MM-dd HH:mm:ss}\n抽中：{entry.Names}",
            "记录详情", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void OnExport(object sender, RoutedEventArgs e)
    {
        var rows = HistoryGrid.ItemsSource as List<DrawHistoryEntry> ?? _all;
        if (rows.Count == 0)
        {
            MessageBox.Show(this, "没有可导出的记录。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "导出抽取记录",
            Filter = "CSV 文件 (*.csv)|*.csv",
            FileName = $"抽取记录_{DateTime.Now:yyyyMMdd_HHmm}.csv",
            OverwritePrompt = true,
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("时间,班级,抽中,人数");
            foreach (var entry in rows)
            {
                sb.AppendLine(string.Join(",",
                    Csv(entry.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss")),
                    Csv(entry.ClassName),
                    Csv(entry.Names),
                    entry.Count));
            }

            // UTF-8 带 BOM，Excel 打开中文不乱码。
            File.WriteAllText(dialog.FileName, sb.ToString(), new UTF8Encoding(true));
            MessageBox.Show(this, $"已导出 {rows.Count} 条记录到：\n{dialog.FileName}", "导出成功",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            AppLog.Error("导出记录失败。", ex);
            MessageBox.Show(this, "导出失败：" + ex.Message, "导出失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static string Csv(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n'))
        {
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        return value;
    }

    private void OnClearAll(object sender, RoutedEventArgs e)
    {
        var total = _host.History.Count();
        if (total == 0)
        {
            MessageBox.Show(this, "当前没有历史记录。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var classId = ClassFilter.SelectedItem is ComboBoxItem { Tag: long id } ? id : 0L;
        var scope = classId == 0 ? "全部班级" : ((ComboBoxItem)ClassFilter.SelectedItem).Content?.ToString();

        var result = MessageBox.Show(this,
            $"确定要清空「{scope}」的抽取历史记录吗？\n此操作无法撤销（不影响班级和学生名单）。",
            "清空记录（二次确认）", MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
        if (result != MessageBoxResult.OK)
        {
            return;
        }

        var deleted = _host.History.Clear(classId);
        MessageBox.Show(this, $"已清空 {deleted} 条记录。", "完成", MessageBoxButton.OK, MessageBoxImage.Information);
        Reload();
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>记录被清空时通知人员管理窗口刷新。</summary>
    public event EventHandler? HistoryChanged;

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
