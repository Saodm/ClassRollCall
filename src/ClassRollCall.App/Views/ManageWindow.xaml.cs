using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ClassRollCall.App.Services;
using ClassRollCall.Core;

namespace ClassRollCall.App.Views;

public sealed class StudentRow
{
    public long Id { get; set; }

    public int Index { get; set; }

    public string Name { get; set; } = string.Empty;

    public Student ToStudent(long classId) => new() { Id = Id, Name = Name, ClassId = classId };
}

/// <summary>
/// 人员管理窗口：班级增删改查 + 学生增删改查 / 搜索 / 批量操作 / Excel 导入导出。
/// 界面顶部始终显示当前班级，避免误操作其他班级的数据。
/// </summary>
public partial class ManageWindow : Window
{
    private readonly AppHost _host;
    private readonly ObservableCollection<StudentRow> _rows = new();
    private bool _bindingClasses;

    public ManageWindow(AppHost host)
    {
        _host = host;
        InitializeComponent();

        StudentGrid.ItemsSource = _rows;
        ReloadClasses();

        Loaded += (_, _) =>
        {
            var icon = AppIcon.Load();
            if (icon is not null)
            {
                Icon = icon;
            }
        };
    }

    // ================= 班级 =================

    private void ReloadClasses(long? selectId = null)
    {
        _bindingClasses = true;
        try
        {
            var classes = _host.Classes.GetAll();
            ClassList.ItemsSource = classes;

            var targetId = selectId ?? _host.CurrentClassId;
            var selected = classes.FirstOrDefault(c => c.Id == targetId) ?? classes.FirstOrDefault();
            ClassList.SelectedItem = selected;
        }
        finally
        {
            _bindingClasses = false;
        }

        RefreshStudents();
        UpdateHeader();
        RefreshHistory();
    }

    private void OnClassSelected(object sender, SelectionChangedEventArgs e)
    {
        if (_bindingClasses)
        {
            return;
        }

        if (ClassList.SelectedItem is SchoolClass cls)
        {
            _host.CurrentClassId = cls.Id;
            RefreshStudents();
            UpdateHeader();
        }
    }

    private void UpdateHeader()
    {
        var cls = _host.CurrentClass;
        CurrentClassText.Text = cls is null ? "当前班级：—（请先新建班级）" : $"当前班级：{cls.Name}";
        var count = cls is null ? 0 : _host.Students.Count(cls.Id);
        CountText.Text = cls is null ? string.Empty : $"共 {count} 人";

        var has = cls is not null;
        RenameClassButton.IsEnabled = has;
        DeleteClassButton.IsEnabled = has;
        ImportButton.IsEnabled = has;
        ExportButton.IsEnabled = has;
        SearchBox.IsEnabled = has;
        NewStudentBox.IsEnabled = has;
        StudentGrid.IsEnabled = has;
        StudentHeader.Text = has ? $"{cls!.Name} 的学生" : "学生名单";
        StudentHint.Text = has ? "点行尾「编辑」可修改姓名" : "请先在左侧新建班级";
    }

    private void OnNewClass(object sender, RoutedEventArgs e)
    {
        var name = Dialogs.InputDialog.Prompt(this, "新建班级", "请输入班级名称（例如：高二14班）：", string.Empty,
            "班级名称不能重复；不同班级的学生名单完全独立。");
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        try
        {
            var id = _host.Classes.Create(name);
            _host.CurrentClassId = id;
            ReloadClasses(id);
            _host.RaiseClassesChanged();
        }
        catch (DomainException ex)
        {
            MessageBox.Show(this, ex.Message, "无法新建班级", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            ShowError("新建班级失败", ex);
        }
    }

    private void OnRenameClass(object sender, RoutedEventArgs e)
    {
        if (_host.CurrentClass is not { } cls)
        {
            return;
        }

        var name = Dialogs.InputDialog.Prompt(this, "重命名班级", "请输入新的班级名称：", cls.Name,
            "改名只影响班级名称，学生名单不受影响。");
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        try
        {
            _host.Classes.Rename(cls.Id, name);
            ReloadClasses(cls.Id);
            _host.RaiseClassesChanged();
        }
        catch (DomainException ex)
        {
            MessageBox.Show(this, ex.Message, "无法重命名", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            ShowError("重命名班级失败", ex);
        }
    }

    private void OnDeleteClass(object sender, RoutedEventArgs e)
    {
        if (_host.CurrentClass is not { } cls)
        {
            return;
        }

        var count = _host.Students.Count(cls.Id);
        var message = count > 0
            ? $"确定删除班级「{cls.Name}」吗？\n该班级的 {count} 名学生将一并删除，且无法恢复。"
            : $"确定删除班级「{cls.Name}」吗？";

        var result = MessageBox.Show(this, message, "删除班级（二次确认）",
            MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
        if (result != MessageBoxResult.OK)
        {
            return;
        }

        try
        {
            _host.Classes.Delete(cls.Id);
            var remaining = _host.Classes.GetAll();
            _host.Settings.CurrentClassId = remaining.FirstOrDefault()?.Id ?? 0;
            _host.SaveSettings();
            ReloadClasses(remaining.FirstOrDefault()?.Id);
            _host.RaiseClassesChanged();
        }
        catch (Exception ex)
        {
            ShowError("删除班级失败", ex);
        }
    }

    // ================= 学生 =================

    private void RefreshStudents()
    {
        var cls = _host.CurrentClass;
        _rows.Clear();
        if (cls is null)
        {
            return;
        }

        var keyword = SearchBox.Text;
        var students = string.IsNullOrWhiteSpace(keyword)
            ? _host.Students.GetByClass(cls.Id)
            : _host.Students.Search(cls.Id, keyword);

        var index = 0;
        foreach (var student in students)
        {
            _rows.Add(new StudentRow { Id = student.Id, Index = ++index, Name = student.Name });
        }
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        if (SearchPlaceholder is not null)
        {
            SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchBox.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        if (IsLoaded)
        {
            RefreshStudents();
        }
    }

    private void OnClearSearch(object sender, RoutedEventArgs e)
    {
        SearchBox.Text = string.Empty;
        RefreshStudents();
    }

    // ================= 抽取历史记录 =================

    /// <summary>刷新左侧"最近抽取"列表（只显示当前班级的最近 30 条）。</summary>
    private void RefreshHistory()
    {
        if (HistoryList is null)
        {
            return;
        }

        var cls = _host.CurrentClass;
        if (cls is null)
        {
            HistoryList.ItemsSource = null;
            HistoryCountText.Text = string.Empty;
            return;
        }

        try
        {
            var entries = _host.History.GetRecent(30, cls.Id);
            HistoryList.ItemsSource = entries;
            var total = _host.History.Count(cls.Id);
            HistoryCountText.Text = total > entries.Count
                ? $"{entries.Count}/{total} 条"
                : $"{total} 条";
        }
        catch (Exception ex)
        {
            AppLog.Warn("读取抽取记录失败：" + ex.Message);
            HistoryList.ItemsSource = null;
            HistoryCountText.Text = string.Empty;
        }
    }

    private void OnOpenHistory(object sender, RoutedEventArgs e)
    {
        var window = new HistoryWindow(_host, _host.CurrentClassId) { Owner = this };
        window.HistoryChanged += (_, _) => RefreshHistory();
        window.ShowDialog();
        RefreshHistory();
    }

    private void OnClearHistory(object sender, RoutedEventArgs e)
    {
        var cls = _host.CurrentClass;
        if (cls is null)
        {
            return;
        }

        var count = _host.History.Count(cls.Id);
        if (count == 0)
        {
            MessageBox.Show(this, $"「{cls.Name}」还没有抽取记录。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var result = MessageBox.Show(this,
            $"确定要清空「{cls.Name}」的 {count} 条抽取记录吗？\n此操作无法撤销（不影响学生名单）。",
            "清空记录（二次确认）", MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
        if (result != MessageBoxResult.OK)
        {
            return;
        }

        _host.History.Clear(cls.Id);
        RefreshHistory();
    }

    private void OnHistoryDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (HistoryList.SelectedItem is DrawHistoryEntry entry)
        {
            MessageBox.Show(this, $"{entry.TimeText} 抽中：{entry.Names}", "记录详情",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void OnAddStudent(object sender, RoutedEventArgs e)
    {
        var cls = _host.CurrentClass;
        if (cls is null)
        {
            return;
        }

        var name = NewStudentBox.Text;
        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show(this, "请输入学生姓名。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            NewStudentBox.Focus();
            return;
        }

        try
        {
            _host.Students.Add(cls.Id, name);
            NewStudentBox.Text = string.Empty;
            RefreshStudents();
            UpdateHeader();
            _host.RaiseClassesChanged();
            NewStudentBox.Focus();
        }
        catch (DomainException ex)
        {
            MessageBox.Show(this, ex.Message, "无法添加", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            ShowError("添加学生失败", ex);
        }
    }

    private void OnNewStudentKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            OnAddStudent(sender, e);
            e.Handled = true;
        }
    }

    private void OnBatchAddStudent(object sender, RoutedEventArgs e)
    {
        var cls = _host.CurrentClass;
        if (cls is null)
        {
            return;
        }

        var text = Dialogs.InputDialog.PromptMultiline(this, "批量添加学生",
            $"将以下姓名添加到「{cls.Name}」（每行一个）：",
            "空行自动忽略；重复姓名会作为不同学生分别添加。", "添加");
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var names = text.Split(new[] { '\r', '\n', ',', '，', '、', '\t', ';', '；' },
            StringSplitOptions.RemoveEmptyEntries);
        try
        {
            var added = _host.Students.AddMany(cls.Id, names);
            RefreshStudents();
            UpdateHeader();
            _host.RaiseClassesChanged();
            MessageBox.Show(this, $"已添加 {added} 名学生。", "批量添加完成",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            ShowError("批量添加失败", ex);
        }
    }

    private void OnEditStudent(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: StudentRow row })
        {
            EditStudent(row);
        }
    }

    private void EditStudent(StudentRow row)
    {
        var name = Dialogs.InputDialog.Prompt(this, "编辑姓名", "请输入新的姓名：", row.Name);
        if (string.IsNullOrWhiteSpace(name) || name == row.Name)
        {
            return;
        }

        try
        {
            _host.Students.Rename(row.Id, name);
            RefreshStudents();
            UpdateHeader();
            _host.RaiseClassesChanged();
        }
        catch (DomainException ex)
        {
            MessageBox.Show(this, ex.Message, "无法修改", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            ShowError("修改姓名失败", ex);
        }
    }

    private void OnDeleteStudent(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: StudentRow row })
        {
            return;
        }

        var result = MessageBox.Show(this, $"确定删除学生「{row.Name}」吗？", "删除学生",
            MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
        if (result != MessageBoxResult.OK)
        {
            return;
        }

        try
        {
            _host.Students.Delete(new[] { row.Id });
            RefreshStudents();
            UpdateHeader();
            _host.RaiseClassesChanged();
        }
        catch (Exception ex)
        {
            ShowError("删除学生失败", ex);
        }
    }

    private void OnDeleteSelected(object sender, RoutedEventArgs e)
    {
        var ids = StudentGrid.SelectedItems.OfType<StudentRow>().Select(r => r.Id).ToList();
        if (ids.Count == 0)
        {
            MessageBox.Show(this, "请先在列表中选中要删除的学生（可按住 Ctrl / Shift 多选）。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var result = MessageBox.Show(this, $"确定删除选中的 {ids.Count} 名学生吗？", "批量删除",
            MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
        if (result != MessageBoxResult.OK)
        {
            return;
        }

        try
        {
            var deleted = _host.Students.Delete(ids);
            RefreshStudents();
            UpdateHeader();
            _host.RaiseClassesChanged();
            MessageBox.Show(this, $"已删除 {deleted} 名学生。", "删除完成", MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            ShowError("批量删除失败", ex);
        }
    }

    private void OnClearStudents(object sender, RoutedEventArgs e)
    {
        var cls = _host.CurrentClass;
        if (cls is null)
        {
            return;
        }

        var count = _host.Students.Count(cls.Id);
        if (count == 0)
        {
            MessageBox.Show(this, "当前班级没有学生。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var result = MessageBox.Show(this,
            $"确定清空「{cls.Name}」的全部 {count} 名学生吗？此操作无法撤销。", "清空名单（二次确认）",
            MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
        if (result != MessageBoxResult.OK)
        {
            return;
        }

        try
        {
            _host.Students.DeleteAll(cls.Id);
            RefreshStudents();
            UpdateHeader();
            _host.RaiseClassesChanged();
        }
        catch (Exception ex)
        {
            ShowError("清空名单失败", ex);
        }
    }

    // ================= Excel =================

    private void OnImportExcel(object sender, RoutedEventArgs e)
    {
        var cls = _host.CurrentClass;
        if (cls is null)
        {
            MessageBox.Show(this, "请先选择或创建一个班级，再导入名单。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择 Excel 名单文件",
            Filter = "Excel 文件 (*.xlsx;*.xls)|*.xlsx;*.xls|所有文件 (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false,
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        var importWindow = new Dialogs.ExcelImportWindow(_host, dialog.FileName, cls.Id) { Owner = this };
        importWindow.ShowDialog();

        RefreshStudents();
        UpdateHeader();
        _host.RaiseClassesChanged();
    }

    private void OnExportExcel(object sender, RoutedEventArgs e)
    {
        var cls = _host.CurrentClass;
        if (cls is null)
        {
            MessageBox.Show(this, "请先选择班级。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "导出名单",
            Filter = "Excel 文件 (*.xlsx)|*.xlsx",
            FileName = $"{cls.Name}_名单_{DateTime.Now:yyyyMMdd}.xlsx",
            OverwritePrompt = true,
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            var students = _host.Students.GetByClass(cls.Id);
            _host.Excel.ExportClass(dialog.FileName, cls, students);

            var result = MessageBox.Show(this,
                $"已导出「{cls.Name}」共 {students.Count} 人到：\n{dialog.FileName}\n\n是否打开所在文件夹？",
                "导出成功", MessageBoxButton.YesNo, MessageBoxImage.Information);
            if (result == MessageBoxResult.Yes)
            {
                OpenFolder(Path.GetDirectoryName(dialog.FileName));
            }
        }
        catch (Exception ex)
        {
            ShowError("导出失败", ex);
        }
    }

    internal static void OpenFolder(string? folder)
    {
        try
        {
            if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = folder,
                    UseShellExecute = true,
                });
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("打开文件夹失败：" + ex.Message);
        }
    }

    private void OnCloseWindow(object sender, RoutedEventArgs e) => Close();

    private void ShowError(string title, Exception ex)
    {
        AppLog.Error(title, ex);
        MessageBox.Show(this, $"{title}：{ex.Message}", title, MessageBoxButton.OK, MessageBoxImage.Error);
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _host.RaiseClassesChanged();
    }
}
