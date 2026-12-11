using System.Data;
using System.Windows;
using System.Windows.Controls;
using ClassRollCall.App.Services;
using ClassRollCall.Core;

namespace ClassRollCall.App.Views.Dialogs;

/// <summary>
/// Excel 导入向导：选工作表 → 确认姓名列 / 班级列 / 表头 → 预览 → 追加或替换导入。
/// 任何情况下都不会在用户未确认时覆盖已有名单。
/// </summary>
public partial class ExcelImportWindow : Window
{
    private const int PreviewRowLimit = 40;

    private readonly AppHost _host;
    private readonly string _filePath;
    private readonly long _targetClassId;

    private IReadOnlyList<SheetInfo> _sheets = Array.Empty<SheetInfo>();
    private IReadOnlyList<IReadOnlyList<string>> _sheetRows = Array.Empty<IReadOnlyList<string>>();
    private SheetPreview? _preview;
    private bool _suppressEvents;
    private int _nameColumn = -1;
    private int _classColumn = -1;

    public ExcelImportWindow(AppHost host, string filePath, long targetClassId)
    {
        _host = host;
        _filePath = filePath;
        _targetClassId = targetClassId;
        InitializeComponent();

        FilePathText.Text = filePath;
        var cls = _host.Classes.GetById(targetClassId);
        TargetClassText.Text = cls?.Name ?? "（未选择）";

        Loaded += (_, _) =>
        {
            var icon = AppIcon.Load();
            if (icon is not null)
            {
                Icon = icon;
            }

            LoadWorkbook();
        };
    }

    private void LoadWorkbook()
    {
        try
        {
            _sheets = _host.Excel.GetSheets(_filePath);
            if (_sheets.Count == 0)
            {
                MessageBox.Show(this, "该文件中没有任何工作表。", "无法导入", MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                Close();
                return;
            }

            _suppressEvents = true;
            SheetCombo.Items.Clear();
            foreach (var sheet in _sheets)
            {
                SheetCombo.Items.Add(sheet);
            }

            SheetCombo.SelectedIndex = 0;
            _suppressEvents = false;

            LoadSheet(_sheets[0]);
        }
        catch (Exception ex)
        {
            AppLog.Error("读取 Excel 失败。", ex);
            MessageBox.Show(this, "无法读取该 Excel 文件：\n" + ex.Message, "导入失败", MessageBoxButton.OK,
                MessageBoxImage.Error);
            Close();
        }
    }

    private void OnSheetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents || SheetCombo.SelectedItem is not SheetInfo sheet)
        {
            return;
        }

        LoadSheet(sheet);
    }

    private void LoadSheet(SheetInfo sheet)
    {
        try
        {
            var preview = _host.Excel.Preview(_filePath, sheet.Name, PreviewRowLimit, 24);
            _preview = preview;
            _sheetRows = _host.Excel.ReadAllRows(_filePath, sheet.Name);

            _suppressEvents = true;
            try
            {
                NameColumnCombo.Items.Clear();
                ClassColumnCombo.Items.Clear();
                ClassColumnCombo.Items.Add("（无班级列，全部导入当前班级）");
                ClassColumnCombo.SelectedIndex = 0;

                var maxColumns = Math.Max(1, _sheetRows.Select(r => r.Count).DefaultIfEmpty(0).Max());
                for (var c = 0; c < maxColumns; c++)
                {
                    var letter = ColumnLetter(c);
                    var sampleHeader = preview.Rows.Count > 0 && c < preview.Rows[0].Count ? preview.Rows[0][c] : string.Empty;
                    var label = string.IsNullOrWhiteSpace(sampleHeader) ? $"第 {letter} 列" : $"第 {letter} 列（{sampleHeader}）";
                    NameColumnCombo.Items.Add(label);
                    ClassColumnCombo.Items.Add(string.IsNullOrWhiteSpace(sampleHeader) ? $"第 {letter} 列" : $"第 {letter} 列（{sampleHeader}）");
                }

                _nameColumn = Math.Min(preview.SuggestedNameColumn, Math.Max(0, NameColumnCombo.Items.Count - 1));
                NameColumnCombo.SelectedIndex = _nameColumn;

                _classColumn = preview.SuggestedClassColumn;
                if (_classColumn >= 0 && _classColumn + 1 < ClassColumnCombo.Items.Count)
                {
                    ClassColumnCombo.SelectedIndex = _classColumn;
                }
                else
                {
                    _classColumn = -1;
                }

                HeaderCheck.IsChecked = preview.HeaderRowIndex >= 0 || LooksLikeHeader(preview);
            }
            finally
            {
                _suppressEvents = false;
            }

            RefreshPreviewGrid();
        }
        catch (Exception ex)
        {
            AppLog.Error("读取工作表失败。", ex);
            MessageBox.Show(this, "读取工作表失败：\n" + ex.Message, "导入失败", MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private static bool LooksLikeHeader(SheetPreview preview)
    {
        if (preview.Rows.Count == 0)
        {
            return false;
        }

        var first = preview.Rows[0];
        var headerKeywords = new[] { "姓名", "名字", "学生", "班级", "序号", "学号", "name", "class" };
        return first.Any(cell => headerKeywords.Any(k =>
            cell.Contains(k, StringComparison.OrdinalIgnoreCase)));
    }

    private void OnColumnChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents)
        {
            return;
        }

        _nameColumn = NameColumnCombo.SelectedIndex;
        _classColumn = ClassColumnCombo.SelectedIndex <= 0 ? -1 : ClassColumnCombo.SelectedIndex;
        RefreshPreviewGrid();
    }

    private void OnOptionChanged(object sender, RoutedEventArgs e)
    {
        if (_suppressEvents)
        {
            return;
        }

        RefreshPreviewGrid();
    }

    /// <summary>预览表格：显示前 N 行，并高亮标出姓名列 / 班级列。</summary>
    private void RefreshPreviewGrid()
    {
        if (_sheetRows.Count == 0)
        {
            PreviewGrid.ItemsSource = null;
            PreviewInfo.Text = "没有可预览的数据";
            return;
        }

        var hasHeader = HeaderCheck.IsChecked == true;
        var maxColumns = Math.Min(24, _sheetRows.Select(r => r.Count).DefaultIfEmpty(0).Max());
        if (maxColumns == 0)
        {
            PreviewGrid.ItemsSource = null;
            PreviewInfo.Text = "表格为空";
            return;
        }

        var table = new DataTable();
        for (var c = 0; c < maxColumns; c++)
        {
            var name = ColumnLetter(c);
            if (hasHeader && c < _sheetRows[0].Count && !string.IsNullOrWhiteSpace(_sheetRows[0][c]))
            {
                name = $"第{name}列 · {_sheetRows[0][c]}";
            }
            else
            {
                name = $"第{name}列";
            }

            if (c == _nameColumn)
            {
                name += " ★姓名";
            }

            if (c == _classColumn)
            {
                name += " ●班级";
            }

            if (!table.Columns.Contains(name))
            {
                table.Columns.Add(name);
            }
            else
            {
                table.Columns.Add(name + " ");
            }
        }

        var start = hasHeader ? 1 : 0;
        var shown = 0;
        for (var r = start; r < _sheetRows.Count && shown < PreviewRowLimit; r++)
        {
            var row = _sheetRows[r];
            var values = new object[maxColumns];
            var allBlank = true;
            for (var c = 0; c < maxColumns; c++)
            {
                var value = c < row.Count ? row[c] : string.Empty;
                values[c] = value;
                if (!string.IsNullOrWhiteSpace(value))
                {
                    allBlank = false;
                }
            }

            if (allBlank)
            {
                continue;
            }

            table.Rows.Add(values);
            shown++;
        }

        PreviewGrid.ItemsSource = table.DefaultView;

        var totalDataRows = Math.Max(0, _sheetRows.Count - start);
        PreviewInfo.Text =
            $"共 {totalDataRows} 行数据（空白行会被自动跳过），预览显示前 {shown} 行。姓名列：第 {ColumnLetter(Math.Max(0, _nameColumn))} 列。";
    }

    private void OnAppend(object sender, RoutedEventArgs e) => RunImport(ImportMode.Append, camelTargetsCurrent: false);

    private void OnReplace(object sender, RoutedEventArgs e)
    {
        var cls = _host.Classes.GetById(_targetClassId);
        var message = _classColumn >= 0
            ? $"你选择了班级列，替换操作会清空 Excel 中出现的每个班级的现有名单，然后再导入。\n\n确定继续吗？"
            : $"确定要清空「{cls?.Name}」的现有学生名单后再导入吗？\n被清空的数据无法恢复。";

        var result = MessageBox.Show(this, message, "替换名单（二次确认）",
            MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
        if (result != MessageBoxResult.OK)
        {
            return;
        }

        RunImport(ImportMode.Replace, camelTargetsCurrent: true);
    }

    private void RunImport(ImportMode mode, bool camelTargetsCurrent)
    {
        if (_nameColumn < 0)
        {
            MessageBox.Show(this, "请先指定姓名所在的列。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var options = new ImportOptions
        {
            TargetClassId = _targetClassId,
            NameColumnIndex = _nameColumn,
            ClassColumnIndex = _classColumn,
            HasHeader = HeaderCheck.IsChecked == true,
            DuplicateMode = AllowDuplicateCheck.IsChecked == true
                ? DuplicateMode.AllowDuplicates
                : DuplicateMode.SkipExactDuplicate,
            ImportMode = mode,
            CreateMissingClasses = CreateClassCheck.IsChecked != false,
        };

        try
        {
            var progress = new Progress<string>(_ => { });
            var result = _host.Importer.ImportRows(_sheetRows, options, message => AppLog.Info("[导入] " + message));

            foreach (var issue in result.Issues)
            {
                AppLog.Warn($"[导入异常] {issue}");
            }

            MessageBox.Show(this, result.BuildSummary(), "导入完成", MessageBoxButton.OK,
                MessageBoxImage.Information);

            DialogResult = true;
            Close();
        }
        catch (DomainException ex)
        {
            MessageBox.Show(this, ex.Message, "导入未执行", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            AppLog.Error("导入失败。", ex);
            MessageBox.Show(this, "导入失败：\n" + ex.Message, "导入失败", MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private static string ColumnLetter(int index)
    {
        var result = string.Empty;
        var value = index;
        do
        {
            result = (char)('A' + value % 26) + result;
            value = value / 26 - 1;
        }
        while (value >= 0);

        return result;
    }
}
