namespace ClassRollCall.Core;

public enum DuplicateMode
{
    /// <summary>与班级内已有姓名完全相同时跳过（默认）。</summary>
    SkipExactDuplicate = 0,

    /// <summary>允许同名学生一起导入（内部仍是独立 Id）。</summary>
    AllowDuplicates = 1,
}

public enum ImportMode
{
    /// <summary>追加到班级现有名单后（默认，不覆盖任何已有数据）。</summary>
    Append = 0,

    /// <summary>清空该班级后再导入（必须由用户在界面上显式确认）。</summary>
    Replace = 1,
}

public sealed class ImportOptions
{
    public long TargetClassId { get; set; }

    /// <summary>姓名所在列（0 起）。</summary>
    public int NameColumnIndex { get; set; }

    /// <summary>首行是否为表头（是则跳过）。</summary>
    public bool HasHeader { get; set; }

    /// <summary>班级列（-1 表示 Excel 中没有班级列，全部导入当前班级）。</summary>
    public int ClassColumnIndex { get; set; } = -1;

    public DuplicateMode DuplicateMode { get; set; } = DuplicateMode.SkipExactDuplicate;

    public ImportMode ImportMode { get; set; } = ImportMode.Append;

    /// <summary>Excel 有班级列时，是否自动创建不存在的班级。</summary>
    public bool CreateMissingClasses { get; set; } = true;
}

public sealed class ImportClassSummary
{
    public string ClassName { get; set; } = string.Empty;

    public long ClassId { get; set; }

    public int Imported { get; set; }

    public int SkippedDuplicate { get; set; }

    public int SkippedBlank { get; set; }

    public int SkippedInvalid { get; set; }

    public bool Created { get; set; }

    public bool Replaced { get; set; }
}

public sealed class ImportIssue
{
    public int RowNumber { get; set; }

    public string Value { get; set; } = string.Empty;

    public string Reason { get; set; } = string.Empty;

    public override string ToString() => $"第 {RowNumber} 行：{Reason}（内容：\"{Value}\"）";
}

public sealed class ImportResult
{
    public List<ImportClassSummary> Classes { get; } = new();

    public List<ImportIssue> Issues { get; } = new();

    public int TotalImported => Classes.Sum(c => c.Imported);

    public int TotalSkipped => Classes.Sum(c => c.SkippedBlank + c.SkippedInvalid + c.SkippedDuplicate);

    public string BuildSummary(int issuePreviewLimit = 6)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append($"成功导入 {TotalImported} 人，覆盖 {Classes.Count} 个班级。");
        foreach (var cls in Classes)
        {
            var parts = new List<string>();
            if (cls.Created)
            {
                parts.Add("新建班级");
            }

            if (cls.Replaced)
            {
                parts.Add("已按确认清空原名单");
            }

            parts.Add($"导入 {cls.Imported} 人");
            if (cls.SkippedDuplicate > 0)
            {
                parts.Add($"重名跳过 {cls.SkippedDuplicate} 人");
            }

            if (cls.SkippedBlank > 0)
            {
                parts.Add($"空白行跳过 {cls.SkippedBlank} 行");
            }

            if (cls.SkippedInvalid > 0)
            {
                parts.Add($"异常数据 {cls.SkippedInvalid} 条");
            }

            sb.AppendLine();
            sb.Append($"· {cls.ClassName}：{string.Join("，", parts)}");
        }

        if (Issues.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine();
            sb.Append("异常明细（最多显示 " + issuePreviewLimit + " 条）：");
            foreach (var issue in Issues.Take(issuePreviewLimit))
            {
                sb.AppendLine();
                sb.Append("· " + issue);
            }

            if (Issues.Count > issuePreviewLimit)
            {
                sb.AppendLine();
                sb.Append($"…… 其余 {Issues.Count - issuePreviewLimit} 条已写入日志。");
            }
        }

        return sb.ToString();
    }
}

/// <summary>Excel -> 班级名单 的导入编排。</summary>
public sealed class ImportService
{
    private readonly AppDatabase _database;
    private readonly ClassService _classes;
    private readonly StudentService _students;
    private readonly ExcelService _excel;

    public ImportService(AppDatabase database, ClassService classes, StudentService students, ExcelService excel)
    {
        _database = database;
        _classes = classes;
        _students = students;
        _excel = excel;
    }

    public ImportResult ImportRows(
        IReadOnlyList<IReadOnlyList<string>> rows,
        ImportOptions options,
        Action<string>? progress = null)
    {
        if (options.NameColumnIndex < 0)
        {
            throw new DomainException("请先指定姓名所在的列。");
        }

        var target = _classes.GetById(options.TargetClassId)
                     ?? throw new DomainException("当前班级不存在，请重新选择班级。");

        var result = new ImportResult();
        var summaries = new Dictionary<string, ImportClassSummary>(StringComparer.OrdinalIgnoreCase);
        var blankRows = 0;

        using var connection = _database.Open();
        using var transaction = connection.BeginTransaction();

        try
        {
            if (options.ClassColumnIndex < 0 || options.ClassColumnIndex == options.NameColumnIndex)
            {
                var summary = new ImportClassSummary
                {
                    ClassName = target.Name,
                    ClassId = target.Id,
                    Replaced = options.ImportMode == ImportMode.Replace,
                };
                summaries[target.Name] = summary;
                if (options.ImportMode == ImportMode.Replace)
                {
                    using var clear = connection.CreateCommand();
                    clear.Transaction = transaction;
                    clear.CommandText = "DELETE FROM students WHERE class_id = $id;";
                    clear.Parameters.AddWithValue("$id", target.Id);
                    clear.ExecuteNonQuery();
                }

                Ingest(connection, transaction, target.Id, summary, rows, options, result, progress);
            }
            else
            {
                var grouped = new Dictionary<string, List<(int Row, string Name)>>(StringComparer.OrdinalIgnoreCase);
                var firstRow = options.HasHeader ? 1 : 0;
                for (var r = firstRow; r < rows.Count; r++)
                {
                    var row = rows[r];
                    var rawClass = GetCell(row, options.ClassColumnIndex);
                    var name = GetCell(row, options.NameColumnIndex);
                    var normalizedClass = NameRules.Normalize(rawClass);
                    if (normalizedClass.Length == 0)
                    {
                        // 班级列为空（含只有空格的单元格）：这一行既不能归入某个班级，也不能悄悄丢弃，
                        // 计入"空白行跳过"并记录异常明细，保证统计口径与单班级导入一致。
                        var normalizedName = NameRules.Normalize(name);
                        blankRows++;
                        if (normalizedName.Length > 0)
                        {
                            result.Issues.Add(new ImportIssue
                            {
                                RowNumber = r + 1,
                                Value = normalizedName,
                                Reason = "班级列为空，无法确定要导入到哪个班级",
                            });
                        }

                        continue;
                    }

                    if (!NameRules.IsValidClassName(normalizedClass, out _))
                    {
                        result.Issues.Add(new ImportIssue
                        {
                            RowNumber = r + 1,
                            Value = rawClass,
                            Reason = "班级名称不合法",
                        });
                        continue;
                    }

                    if (!grouped.TryGetValue(normalizedClass, out var bucket))
                    {
                        bucket = new List<(int, string)>();
                        grouped[normalizedClass] = bucket;
                    }

                    bucket.Add((r, name));
                }

                if (grouped.Count == 0)
                {
                    // 表里没有可识别的班级数据（可能只有表头，或本来就全空）。
                    // 这不是错误，按"0 人导入"返回，由调用方提示用户换工作表或列。
                    transaction.Commit();
                    result.Classes.Add(new ImportClassSummary
                    {
                        ClassName = target.Name,
                        ClassId = target.Id,
                        SkippedBlank = blankRows,
                    });
                    return result;
                }

                var processed = 0;
                foreach (var pair in grouped)
                {
                    var existingId = ClassService.FindClassName(connection, transaction, pair.Key);
                    long classId;
                    var created = false;
                    if (existingId is null)
                    {
                        if (!options.CreateMissingClasses)
                        {
                            foreach (var (rowIndex, value) in pair.Value)
                            {
                                result.Issues.Add(new ImportIssue
                                {
                                    RowNumber = rowIndex + 1,
                                    Value = value,
                                    Reason = $"班级「{pair.Key}」不存在且未允许自动创建",
                                });
                            }

                            continue;
                        }

                        classId = ClassService.InsertClass(connection, transaction, pair.Key);
                        created = true;
                    }
                    else
                    {
                        classId = existingId.Value;
                    }

                    var summary = new ImportClassSummary
                    {
                        ClassName = pair.Key,
                        ClassId = classId,
                        Created = created,
                    };
                    summaries[pair.Key] = summary;

                    if (options.ImportMode == ImportMode.Replace)
                    {
                        using var clear = connection.CreateCommand();
                        clear.Transaction = transaction;
                        clear.CommandText = "DELETE FROM students WHERE class_id = $id;";
                        clear.Parameters.AddWithValue("$id", classId);
                        clear.ExecuteNonQuery();
                        summary.Replaced = true;
                    }

                    foreach (var (rowIndex, name) in pair.Value)
                    {
                        ProcessName(connection, transaction, classId, summary, rowIndex, name, options, result);
                    }

                    processed++;
                    progress?.Invoke($"已处理 {processed}/{grouped.Count} 个班级：{pair.Key}");
                }

                if (blankRows > 0)
                {
                    // 班级列为空的行单独汇总，保证"表格行数 = 导入 + 跳过"始终对得上。
                    result.Classes.Add(new ImportClassSummary
                    {
                        ClassName = "（班级列为空的行）",
                        ClassId = 0,
                        SkippedBlank = blankRows,
                    });
                }
            }

            transaction.Commit();
        }
        catch
        {
            transaction.Rollback();
            throw;
        }

        result.Classes.AddRange(summaries.Values.OrderByDescending(c => c.Imported));
        return result;
    }

    private static void Ingest(
        Microsoft.Data.Sqlite.SqliteConnection connection,
        Microsoft.Data.Sqlite.SqliteTransaction transaction,
        long classId,
        ImportClassSummary summary,
        IReadOnlyList<IReadOnlyList<string>> rows,
        ImportOptions options,
        ImportResult result,
        Action<string>? progress)
    {
        var firstRow = options.HasHeader ? 1 : 0;
        var total = Math.Max(1, rows.Count - firstRow);
        for (var r = firstRow; r < rows.Count; r++)
        {
            var name = GetCell(rows[r], options.NameColumnIndex);
            ProcessName(connection, transaction, classId, summary, r, name, options, result);
            if ((r - firstRow) % 200 == 0)
            {
                progress?.Invoke($"已读取 {r - firstRow}/{total} 行");
            }
        }
    }

    private static void ProcessName(
        Microsoft.Data.Sqlite.SqliteConnection connection,
        Microsoft.Data.Sqlite.SqliteTransaction transaction,
        long classId,
        ImportClassSummary summary,
        int rowIndex,
        string raw,
        ImportOptions options,
        ImportResult result)
    {
        var name = NameRules.Normalize(raw);
        if (name.Length == 0)
        {
            summary.SkippedBlank++;
            return;
        }

        if (!NameRules.IsValidName(name, out var reason))
        {
            summary.SkippedInvalid++;
            result.Issues.Add(new ImportIssue
            {
                RowNumber = rowIndex + 1,
                Value = raw,
                Reason = reason ?? "数据不合法",
            });
            return;
        }

        if (options.DuplicateMode == DuplicateMode.SkipExactDuplicate)
        {
            using var check = connection.CreateCommand();
            check.Transaction = transaction;
            // COLLATE NOCASE：与班级名一致，英文姓名大小写不同也视为同名，避免"重名跳过"漏报。
            check.CommandText =
                "SELECT COUNT(1) FROM students WHERE class_id = $classId AND name = $name COLLATE NOCASE;";
            check.Parameters.AddWithValue("$classId", classId);
            check.Parameters.AddWithValue("$name", name);
            var exists = Convert.ToInt64(check.ExecuteScalar() ?? 0L) > 0;
            if (exists)
            {
                summary.SkippedDuplicate++;
                return;
            }
        }

        StudentService.Insert(connection, transaction, classId, name);
        summary.Imported++;
    }

    private static string GetCell(IReadOnlyList<string> row, int index) =>
        index >= 0 && index < row.Count ? row[index] : string.Empty;

    public ImportResult ImportFile(string filePath, string? sheetName, ImportOptions options,
        Action<string>? progress = null)
    {
        var rows = _excel.ReadAllRows(filePath, sheetName);
        return ImportRows(rows, options, progress);
    }
}
