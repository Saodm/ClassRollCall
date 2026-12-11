using NPOI.HSSF.UserModel;
using NPOI.SS.UserModel;
using NPOI.XSSF.UserModel;

namespace ClassRollCall.Core;

public sealed class SheetInfo
{
    public SheetInfo(string name, int rowCount) => (Name, RowCount) = (name, rowCount);

    public string Name { get; }

    public int RowCount { get; }

    public override string ToString() => $"{Name}（{RowCount} 行）";
}

public sealed class SheetPreview
{
    public SheetInfo Sheet { get; init; } = new("", 0);

    /// <summary>预览的前若干行数据（已去空白字符），行列下标与原始表格一致。</summary>
    public IReadOnlyList<IReadOnlyList<string>> Rows { get; init; } = Array.Empty<IReadOnlyList<string>>();

    public int HeaderRowIndex { get; init; } = -1;

    public int SuggestedNameColumn { get; init; } = 0;

    public int SuggestedClassColumn { get; init; } = -1;

    public int MaxColumnCount { get; init; }
}

/// <summary>Excel (.xlsx/.xls) 的读取与写入。基于 NPOI，完全离线。</summary>
public sealed class ExcelService
{
    private static readonly string[] HeaderKeywords = { "姓名", "名字", "学生", "学生姓名", "name", "student" };
    private static readonly string[] ClassHeaderKeywords = { "班级", "班别", "班", "class" };

    public IReadOnlyList<SheetInfo> GetSheets(string filePath)
    {
        using var stream = OpenRead(filePath);
        using var workbook = WorkbookFactory.Create(stream);
        return BuildSheetList(workbook);
    }

    public SheetPreview Preview(string filePath, string? sheetName = null, int maxRows = 24, int maxColumns = 16)
    {
        using var stream = OpenRead(filePath);
        using var workbook = WorkbookFactory.Create(stream);
        var sheet = FindSheet(workbook, sheetName) ?? workbook.GetSheetAt(0);
        if (sheet is null)
        {
            throw new DomainException("该 Excel 文件中没有任何工作表。");
        }

        var formatter = new DataFormatter();
        var rows = new List<IReadOnlyList<string>>();
        var lastRow = Math.Min(sheet.LastRowNum, maxRows - 1);
        var maxCols = 0;

        for (var r = sheet.FirstRowNum; r <= lastRow; r++)
        {
            var row = sheet.GetRow(r);
            var cells = new List<string>();
            if (row is not null)
            {
                var lastCell = Math.Min(row.LastCellNum - 1, maxColumns - 1);
                for (var c = 0; c <= lastCell; c++)
                {
                    cells.Add(CellText(row.GetCell(c), formatter));
                }
            }

            maxCols = Math.Max(maxCols, cells.Count);
            rows.Add(cells);
        }

        var (headerIndex, nameColumn, classColumn) = DetectLayout(rows);

        return new SheetPreview
        {
            Sheet = new SheetInfo(sheet.SheetName, sheet.LastRowNum + 1),
            Rows = rows,
            HeaderRowIndex = headerIndex,
            SuggestedNameColumn = nameColumn,
            SuggestedClassColumn = classColumn,
            MaxColumnCount = Math.Max(maxCols, 1),
        };
    }

    /// <summary>读取整张表的所有行（字符串化），用于真正导入。</summary>
    public IReadOnlyList<IReadOnlyList<string>> ReadAllRows(string filePath, string? sheetName)
    {
        using var stream = OpenRead(filePath);
        using var workbook = WorkbookFactory.Create(stream);
        var sheet = FindSheet(workbook, sheetName) ?? workbook.GetSheetAt(0)
                    ?? throw new DomainException("该 Excel 文件中没有任何工作表。");

        var formatter = new DataFormatter();
        var rows = new List<IReadOnlyList<string>>();
        for (var r = sheet.FirstRowNum; r <= sheet.LastRowNum; r++)
        {
            var row = sheet.GetRow(r);
            var cells = new List<string>();
            if (row is not null && row.LastCellNum > 0)
            {
                for (var c = 0; c < row.LastCellNum; c++)
                {
                    cells.Add(CellText(row.GetCell(c), formatter));
                }
            }

            rows.Add(cells);
        }

        return rows;
    }

    public void ExportClasses(string filePath, IReadOnlyList<SchoolClass> classes,
        Func<long, IReadOnlyList<Student>> studentsOfClass)
    {
        using var workbook = new XSSFWorkbook();
        var sheet = workbook.CreateSheet("名单");
        var header = sheet.CreateRow(0);
        header.CreateCell(0).SetCellValue("班级");
        header.CreateCell(1).SetCellValue("姓名");
        header.CreateCell(2).SetCellValue("序号");

        var rowIndex = 1;
        foreach (var cls in classes)
        {
            var students = studentsOfClass(cls.Id);
            var order = 0;
            foreach (var student in students)
            {
                var row = sheet.CreateRow(rowIndex++);
                row.CreateCell(0).SetCellValue(cls.Name);
                row.CreateCell(1).SetCellValue(student.Name);
                row.CreateCell(2).SetCellValue(++order);
            }
        }

        sheet.SetColumnWidth(0, 18 * 256);
        sheet.SetColumnWidth(1, 14 * 256);
        sheet.SetColumnWidth(2, 8 * 256);
        Save(workbook, filePath);
    }

    public void ExportClass(string filePath, SchoolClass schoolClass, IReadOnlyList<Student> students)
    {
        using var workbook = new XSSFWorkbook();
        var safeName = SanitizeSheetName(schoolClass.Name);
        var sheet = workbook.CreateSheet(safeName);
        var header = sheet.CreateRow(0);
        header.CreateCell(0).SetCellValue("序号");
        header.CreateCell(1).SetCellValue("姓名");

        var rowIndex = 1;
        var order = 0;
        foreach (var student in students)
        {
            var row = sheet.CreateRow(rowIndex++);
            row.CreateCell(0).SetCellValue(++order);
            row.CreateCell(1).SetCellValue(student.Name);
        }

        sheet.SetColumnWidth(0, 8 * 256);
        sheet.SetColumnWidth(1, 14 * 256);
        Save(workbook, filePath);
    }

    public static string SanitizeSheetName(string name)
    {
        var invalid = new[] { ':', '\\', '/', '?', '*', '[', ']' };
        var cleaned = new string(name.Where(ch => !invalid.Contains(ch)).ToArray()).Trim();
        if (cleaned.Length == 0)
        {
            cleaned = "名单";
        }

        return cleaned.Length > 31 ? cleaned[..31] : cleaned;
    }

    private static FileStream OpenRead(string filePath)
    {
        if (!File.Exists(filePath))
        {
            throw new DomainException("找不到文件：" + filePath);
        }

        var extension = Path.GetExtension(filePath).ToLowerInvariant();
        if (extension is not (".xlsx" or ".xlsm" or ".xls"))
        {
            throw new DomainException("只支持 .xlsx 或 .xls 格式的 Excel 文件。");
        }

        return new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
    }

    private static void Save(IWorkbook workbook, string filePath)
    {
        var directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var stream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None);
        workbook.Write(stream, leaveOpen: false);
    }

    private static List<SheetInfo> BuildSheetList(IWorkbook workbook)
    {
        var list = new List<SheetInfo>();
        for (var i = 0; i < workbook.NumberOfSheets; i++)
        {
            var sheet = workbook.GetSheetAt(i);
            list.Add(new SheetInfo(sheet.SheetName, sheet.LastRowNum + 1));
        }

        return list;
    }

    private static ISheet? FindSheet(IWorkbook workbook, string? sheetName)
    {
        if (string.IsNullOrWhiteSpace(sheetName))
        {
            return null;
        }

        for (var i = 0; i < workbook.NumberOfSheets; i++)
        {
            var sheet = workbook.GetSheetAt(i);
            if (string.Equals(sheet.SheetName, sheetName.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return sheet;
            }
        }

        return null;
    }

    private static string CellText(ICell? cell, DataFormatter formatter)
    {
        if (cell is null)
        {
            return string.Empty;
        }

        try
        {
            var raw = cell.CellType switch
            {
                CellType.String => cell.StringCellValue,
                CellType.Numeric => formatter.FormatCellValue(cell),
                CellType.Boolean => cell.BooleanCellValue ? "TRUE" : "FALSE",
                CellType.Formula => formatter.FormatCellValue(cell, cell.Sheet?.Workbook.GetCreationHelper().CreateFormulaEvaluator()),
                CellType.Blank => string.Empty,
                _ => formatter.FormatCellValue(cell),
            };

            return NameRules.Normalize(raw);
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>识别表头行、姓名列与班级列。</summary>
    public static (int HeaderRowIndex, int NameColumn, int ClassColumn) DetectLayout(
        IReadOnlyList<IReadOnlyList<string>> rows)
    {
        var headerRow = -1;
        var nameColumn = -1;
        var classColumn = -1;

        var scanRows = Math.Min(rows.Count, 8);
        for (var r = 0; r < scanRows; r++)
        {
            var row = rows[r];
            for (var c = 0; c < row.Count; c++)
            {
                var cell = row[c];
                if (cell.Length == 0)
                {
                    continue;
                }

                var lower = cell.ToLowerInvariant();
                if (nameColumn < 0 && HeaderKeywords.Any(k => lower.Contains(k)))
                {
                    nameColumn = c;
                    headerRow = r;
                }

                if (classColumn < 0 && ClassHeaderKeywords.Any(k => lower.Contains(k)))
                {
                    classColumn = c;
                    if (headerRow < 0)
                    {
                        headerRow = r;
                    }
                }
            }

            if (nameColumn >= 0)
            {
                break;
            }
        }

        if (nameColumn < 0)
        {
            // 没有表头关键字：选择"看起来最像人名"的列。
            var startRow = headerRow >= 0 ? headerRow + 1 : 0;
            var best = -1;
            var bestScore = -1;
            var probeRows = Math.Min(rows.Count, startRow + 20);
            var columns = rows.Take(probeRows).Select(r => r.Count).DefaultIfEmpty(0).Max();
            for (var c = 0; c < columns; c++)
            {
                var score = 0;
                for (var r = startRow; r < probeRows; r++)
                {
                    var row = rows[r];
                    if (c >= row.Count)
                    {
                        continue;
                    }

                    var cell = row[c];
                    if (cell.Length == 0)
                    {
                        continue;
                    }

                    if (LooksLikeName(cell))
                    {
                        score += 3;
                    }
                    else if (cell.All(char.IsDigit))
                    {
                        score -= 3;
                    }
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }

            nameColumn = Math.Max(best, 0);
        }

        if (headerRow < 0 && rows.Count > 1)
        {
            // 判断第一行能否当成表头：如果第一行首列非空且后续行数据类型不同，则视为表头。
            var first = rows[0];
            if (first.Count > 0 && first.Any(cell => HeaderKeywords.Any(k => cell.ToLowerInvariant().Contains(k))))
            {
                headerRow = 0;
            }
        }

        return (headerRow, nameColumn, classColumn);
    }

    private static bool LooksLikeName(string text)
    {
        if (text.Length is 0 or > NameRules.MaxNameLength)
        {
            return false;
        }

        if (text.All(char.IsDigit))
        {
            return false;
        }

        var letters = text.Count(ch => char.IsLetter(ch) || ch == '·' || ch == '•');
        return letters >= Math.Max(1, text.Length - 1);
    }
}
