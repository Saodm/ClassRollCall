using ClassRollCall.Core;

namespace ClassRollCall.Tests;

public class ImportServiceTests
{
    private static ImportOptions Options(long classId, int nameColumn = 0) => new()
    {
        TargetClassId = classId,
        NameColumnIndex = nameColumn,
        HasHeader = false,
        ClassColumnIndex = -1,
        DuplicateMode = DuplicateMode.SkipExactDuplicate,
        ImportMode = ImportMode.Append,
        CreateMissingClasses = true,
    };

    /// <summary>Counts rows in students whose name is empty or whitespace-only.</summary>
    private static int CountBlankStudentRows(TestDatabase context)
    {
        using var connection = context.Database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(1) FROM students WHERE TRIM(name) = '';";
        return Convert.ToInt32(command.ExecuteScalar() ?? 0);
    }

    [Fact]
    public void ImportRows_SkipsHeaderRow()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        var rows = Rows.Of(
            new[] { "姓名" },
            new[] { "张三" },
            new[] { "李四" });

        var options = Options(classId);
        options.HasHeader = true;

        var result = context.Import.ImportRows(rows, options);

        var summary = Assert.Single(result.Classes);
        Assert.Equal(2, summary.Imported);
        Assert.Equal(0, summary.SkippedBlank);
        Assert.Equal(0, summary.SkippedInvalid);
        Assert.Equal(new[] { "张三", "李四" }, context.Students.GetByClass(classId).Select(s => s.Name));
        // "姓名" must not have been imported as a student.
        Assert.DoesNotContain(context.Students.GetByClass(classId), s => s.Name == "姓名");
    }

    [Fact]
    public void ImportRows_WithoutHeader_ImportsFirstRowToo()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        var rows = Rows.Of(new[] { "张三" }, new[] { "李四" });

        var result = context.Import.ImportRows(rows, Options(classId));

        Assert.Equal(2, Assert.Single(result.Classes).Imported);
    }

    [Fact]
    public void ImportRows_SkipsBlankRowsAndCountsThem()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        var rows = Rows.Of(
            new[] { "姓名" },
            new[] { "张三" },
            Array.Empty<string>(),
            new[] { "" },
            new[] { "   " },
            new[] { "\u3000\u3000" },
            new[] { "\u200B" },
            new[] { "李四" });

        var options = Options(classId);
        options.HasHeader = true;

        var result = context.Import.ImportRows(rows, options);

        var summary = Assert.Single(result.Classes);
        Assert.Equal(2, summary.Imported);
        Assert.Equal(5, summary.SkippedBlank);
        Assert.Equal(0, summary.SkippedInvalid);
        Assert.Empty(result.Issues);
        Assert.Equal(new[] { "张三", "李四" }, context.Students.GetByClass(classId).Select(s => s.Name));
        Assert.Equal(0, CountBlankStudentRows(context));
    }

    [Fact]
    public void ImportRows_TrimsWhitespaceAndZeroWidthCharacters()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        var rows = Rows.Of(
            new[] { "  \u3000张三 \u3000" },
            new[] { "\uFEFF李四\u200B" },
            new[] { "\"王五\"" });

        var result = context.Import.ImportRows(rows, Options(classId));

        Assert.Equal(3, Assert.Single(result.Classes).Imported);
        Assert.Equal(new[] { "张三", "李四", "王五" }, context.Students.GetByClass(classId).Select(s => s.Name));
    }

    [Fact]
    public void ImportRows_AllDigitValues_RejectedIntoIssues()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        var rows = Rows.Of(
            new[] { "姓名" },
            new[] { "张三" },
            new[] { "20240101" },
            new[] { "123456" },
            new[] { "李四" });

        var options = Options(classId);
        options.HasHeader = true;

        var result = context.Import.ImportRows(rows, options);

        var summary = Assert.Single(result.Classes);
        Assert.Equal(2, summary.Imported);
        Assert.Equal(2, summary.SkippedInvalid);
        Assert.Equal(2, result.Issues.Count);
        Assert.Contains(result.Issues, i => i.Value == "20240101");
        Assert.Contains(result.Issues, i => i.Value == "123456");
        // Row numbers are 1-based and refer to the original sheet rows.
        Assert.Contains(result.Issues, i => i.RowNumber == 3);
        Assert.Contains(result.Issues, i => i.RowNumber == 4);
        Assert.All(result.Issues, i => Assert.False(string.IsNullOrWhiteSpace(i.Reason)));
        Assert.Equal(new[] { "张三", "李四" }, context.Students.GetByClass(classId).Select(s => s.Name));
    }

    [Fact]
    public void ImportRows_DuplicateMode_SkipExactDuplicate_SkipsExistingAndInBatchRepeats()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        context.Students.Add(classId, "张三");
        var rows = Rows.Of(
            new[] { "张三" },
            new[] { " 张三 " },
            new[] { "李四" });

        var result = context.Import.ImportRows(rows, Options(classId));

        var summary = Assert.Single(result.Classes);
        Assert.Equal(1, summary.Imported);
        Assert.Equal(2, summary.SkippedDuplicate);
        Assert.Equal(new[] { "张三", "李四" }, context.Students.GetByClass(classId).Select(s => s.Name));
    }

    [Fact]
    public void ImportRows_DuplicateMode_AllowDuplicates_KeepsRepeatedNames()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        context.Students.Add(classId, "张三");
        var rows = Rows.Of(
            new[] { "张三" },
            new[] { " 张三 " },
            new[] { "李四" });

        var options = Options(classId);
        options.DuplicateMode = DuplicateMode.AllowDuplicates;

        var result = context.Import.ImportRows(rows, options);

        var summary = Assert.Single(result.Classes);
        Assert.Equal(3, summary.Imported);
        Assert.Equal(0, summary.SkippedDuplicate);
        Assert.Equal(new[] { "张三", "张三", "张三", "李四" },
            context.Students.GetByClass(classId).Select(s => s.Name));
    }

    [Fact]
    public void ImportRows_DuplicateCheck_IsCaseInsensitiveForAsciiNames()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        context.Students.Add(classId, "Amy");
        var rows = Rows.Of(new[] { "Amy" }, new[] { "amy" });

        var result = context.Import.ImportRows(rows, Options(classId));

        var summary = Assert.Single(result.Classes);
        // Duplicate detection uses COLLATE NOCASE (same as class names), so "amy" is a duplicate of "Amy".
        Assert.Equal(0, summary.Imported);
        Assert.Equal(2, summary.SkippedDuplicate);
        Assert.Equal(new[] { "Amy" }, context.Students.GetByClass(classId).Select(s => s.Name));
    }

    [Fact]
    public void ImportRows_AppendMode_KeepsExistingStudents()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        context.Students.AddMany(classId, new[] { "张三", "李四" });

        var result = context.Import.ImportRows(Rows.Of(new[] { "王五" }), Options(classId));

        Assert.Equal(1, Assert.Single(result.Classes).Imported);
        Assert.Equal(new[] { "张三", "李四", "王五" }, context.Students.GetByClass(classId).Select(s => s.Name));
    }

    [Fact]
    public void ImportRows_ReplaceMode_ClearsExistingStudentsFirst()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        context.Students.AddMany(classId, new[] { "张三", "李四" });

        var options = Options(classId);
        options.ImportMode = ImportMode.Replace;

        var result = context.Import.ImportRows(Rows.Of(new[] { "王五" }, new[] { "赵六" }), options);

        var summary = Assert.Single(result.Classes);
        Assert.True(summary.Replaced);
        Assert.Equal(2, summary.Imported);
        Assert.Equal(new[] { "王五", "赵六" }, context.Students.GetByClass(classId).Select(s => s.Name));
    }

    [Fact]
    public void ImportRows_ReplaceMode_LeavesOtherClassesAlone()
    {
        using var context = new TestDatabase();
        var first = context.Classes.Create("高二14班");
        var second = context.Classes.Create("高二15班");
        context.Students.AddMany(first, new[] { "张三" });
        context.Students.AddMany(second, new[] { "李四", "王五" });

        var options = Options(first);
        options.ImportMode = ImportMode.Replace;

        context.Import.ImportRows(Rows.Of(new[] { "赵六" }), options);

        Assert.Equal(new[] { "赵六" }, context.Students.GetByClass(first).Select(s => s.Name));
        Assert.Equal(new[] { "李四", "王五" }, context.Students.GetByClass(second).Select(s => s.Name));
    }

    [Fact]
    public void ImportRows_CountsAddUp()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        context.Students.Add(classId, "张三");

        var rows = Rows.Of(
            new[] { "姓名" },      // header, not counted
            new[] { "张三" },      // duplicate
            new[] { "李四" },      // imported
            Array.Empty<string>(), // blank
            new[] { "   " },       // blank
            new[] { "20240101" },  // invalid
            new[] { "王五" },      // imported
            new[] { "" });         // blank

        var options = Options(classId);
        options.HasHeader = true;

        var result = context.Import.ImportRows(rows, options);

        var summary = Assert.Single(result.Classes);
        const int dataRows = 7; // all rows except the header
        Assert.Equal(dataRows, summary.Imported + summary.SkippedBlank + summary.SkippedInvalid + summary.SkippedDuplicate);
        Assert.Equal(2, summary.Imported);
        Assert.Equal(1, summary.SkippedDuplicate);
        Assert.Equal(3, summary.SkippedBlank);
        Assert.Equal(1, summary.SkippedInvalid);
        Assert.Equal(result.TotalSkipped + result.TotalImported, summary.Imported + summary.SkippedBlank + summary.SkippedInvalid + summary.SkippedDuplicate);
        Assert.Equal(2, result.TotalImported);
        Assert.Equal(5, result.TotalSkipped);
    }

    [Fact]
    public void ImportRows_ShortRows_AreTreatedAsBlank()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        var rows = Rows.Of(
            new[] { "序号", "姓名" },
            new[] { "1" },
            new[] { "2", "张三" });

        var options = Options(classId, nameColumn: 1);
        options.HasHeader = true;

        var result = context.Import.ImportRows(rows, options);

        var summary = Assert.Single(result.Classes);
        Assert.Equal(1, summary.Imported);
        Assert.Equal(1, summary.SkippedBlank);
        Assert.Equal(new[] { "张三" }, context.Students.GetByClass(classId).Select(s => s.Name));
    }

    [Fact]
    public void ImportRows_NoStudentWithEmptyNameIsEverInserted()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        var rows = Rows.Of(
            new[] { "" },
            new[] { "   " },
            new[] { "\u3000" },
            new[] { "\"\"" },
            new[] { "\u200B" },
            new[] { "张三" });

        context.Import.ImportRows(rows, Options(classId));

        Assert.Equal(0, CountBlankStudentRows(context));
        Assert.All(context.Students.GetByClass(classId), s => Assert.False(string.IsNullOrWhiteSpace(s.Name)));
        Assert.Single(context.Students.GetByClass(classId));
    }

    [Fact]
    public void ImportRows_InvalidNameColumnIndex_ThrowsDomainException()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        var options = Options(classId, nameColumn: -1);

        Assert.Throws<DomainException>(() => context.Import.ImportRows(Rows.Of(new[] { "张三" }), options));
    }

    [Fact]
    public void ImportRows_MissingTargetClass_ThrowsDomainException()
    {
        using var context = new TestDatabase();
        var options = Options(987654);

        Assert.Throws<DomainException>(() => context.Import.ImportRows(Rows.Of(new[] { "张三" }), options));
    }

    [Fact]
    public void ImportRows_ReportsProgress()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        var messages = new List<string>();

        context.Import.ImportRows(Rows.Of(new[] { "张三" }), Options(classId), messages.Add);

        Assert.NotEmpty(messages);
        Assert.All(messages, m => Assert.False(string.IsNullOrWhiteSpace(m)));
    }

    [Fact]
    public void ImportRows_MultiClass_CreatesMissingClasses()
    {
        using var context = new TestDatabase();
        var target = context.Classes.Create("高二14班");
        var rows = Rows.Of(
            new[] { "班级", "姓名" },
            new[] { "高二14班", "张三" },
            new[] { "高二15班", "李四" },
            new[] { "高二15班", "王五" },
            new[] { "高二16班", "赵六" });

        var options = Options(target, nameColumn: 1);
        options.HasHeader = true;
        options.ClassColumnIndex = 0;
        options.CreateMissingClasses = true;

        var result = context.Import.ImportRows(rows, options);

        Assert.Equal(4, result.TotalImported);
        Assert.Equal(3, result.Classes.Count);

        var created = context.Classes.GetAll().ToDictionary(c => c.Name, c => c);
        Assert.Equal(3, created.Count); // the pre-existing target plus two auto-created classes
        Assert.Equal(1, created["高二14班"].StudentCount);
        Assert.Equal(2, created["高二15班"].StudentCount);
        Assert.Equal(1, created["高二16班"].StudentCount);

        var summary15 = result.Classes.Single(c => c.ClassName == "高二15班");
        Assert.True(summary15.Created);
        Assert.Equal(2, summary15.Imported);

        var summary14 = result.Classes.Single(c => c.ClassName == "高二14班");
        Assert.False(summary14.Created);

        Assert.Empty(result.Issues);
    }

    [Fact]
    public void ImportRows_MultiClass_DoesNotCreateWhenNotAllowed()
    {
        using var context = new TestDatabase();
        var target = context.Classes.Create("高二14班");
        var rows = Rows.Of(
            new[] { "班级", "姓名" },
            new[] { "高二14班", "张三" },
            new[] { "高二15班", "李四" });

        var options = Options(target, nameColumn: 1);
        options.HasHeader = true;
        options.ClassColumnIndex = 0;
        options.CreateMissingClasses = false;

        var result = context.Import.ImportRows(rows, options);

        Assert.Equal(1, result.TotalImported);
        Assert.Single(context.Classes.GetAll());
        Assert.Equal("高二14班", context.Classes.GetAll()[0].Name);
        var issue = Assert.Single(result.Issues);
        Assert.Equal("李四", issue.Value);
        Assert.Contains("不存在", issue.Reason);
    }

    [Fact]
    public void ImportRows_MultiClass_SkipsDuplicatesPerClass()
    {
        using var context = new TestDatabase();
        var target = context.Classes.Create("高二14班");
        context.Students.Add(target, "张三");
        var rows = Rows.Of(
            new[] { "班级", "姓名" },
            new[] { "高二14班", "张三" },
            new[] { "高二15班", "张三" },
            new[] { "高二14班", "李四" });

        var options = Options(target, nameColumn: 1);
        options.HasHeader = true;
        options.ClassColumnIndex = 0;

        var result = context.Import.ImportRows(rows, options);

        Assert.Equal(2, result.TotalImported);
        Assert.Equal(1, result.TotalSkipped);
        var summary14 = result.Classes.Single(c => c.ClassName == "高二14班");
        Assert.Equal(1, summary14.Imported);
        Assert.Equal(1, summary14.SkippedDuplicate);
        var summary15 = result.Classes.Single(c => c.ClassName == "高二15班");
        Assert.Equal(1, summary15.Imported);
        Assert.Equal(0, summary15.SkippedDuplicate);
    }

    [Fact]
    public void ImportRows_MultiClass_ReplaceModeClearsEachTargetClass()
    {
        using var context = new TestDatabase();
        var target = context.Classes.Create("高二14班");
        var other = context.Classes.Create("高二15班");
        context.Students.AddMany(target, new[] { "旧甲", "旧乙" });
        context.Students.AddMany(other, new[] { "旧丙" });

        var rows = Rows.Of(
            new[] { "高二14班", "张三" },
            new[] { "高二15班", "李四" });

        var options = Options(target, nameColumn: 1);
        options.ClassColumnIndex = 0;
        options.ImportMode = ImportMode.Replace;

        var result = context.Import.ImportRows(rows, options);

        Assert.Equal(2, result.TotalImported);
        Assert.All(result.Classes, c => Assert.True(c.Replaced));
        Assert.Equal(new[] { "张三" }, context.Students.GetByClass(target).Select(s => s.Name));
        Assert.Equal(new[] { "李四" }, context.Students.GetByClass(other).Select(s => s.Name));
    }

    [Fact]
    public void ImportRows_MultiClass_TrimsClassNamesAndKeepsBlankNameRowsOutOfClasses()
    {
        using var context = new TestDatabase();
        var target = context.Classes.Create("高二14班");
        var rows = Rows.Of(
            new[] { " 高二15班 ", " 张三 " },
            new[] { "\u3000高二15班\u3000", "李四" },
            new[] { "", "王五" },
            new[] { "   ", "赵六" });

        var options = Options(target, nameColumn: 1);
        options.ClassColumnIndex = 0;

        var result = context.Import.ImportRows(rows, options);

        // 两个班级分组 + 一条"班级列为空"的汇总行，保证行数统计对得上。
        var classSummary = Assert.Single(result.Classes, c => c.ClassName == "高二15班");
        Assert.Equal(2, classSummary.Imported);
        Assert.Equal(new[] { "张三", "李四" }, context.Students.GetByClass(classSummary.ClassId).Select(s => s.Name));
        Assert.Equal(0, context.Students.Count(target));

        var blankSummary = Assert.Single(result.Classes, c => c.ClassId == 0);
        Assert.Equal(2, blankSummary.SkippedBlank);
        Assert.Equal(2, result.TotalSkipped);
        // 班级列为空的每一行都要留下可核查的异常明细，不能悄悄丢数据。
        Assert.Equal(2, result.Issues.Count);
        Assert.All(result.Issues, issue => Assert.Contains("班级列为空", issue.Reason));
    }

    [Fact]
    public void ImportRows_MultiClass_NoUsableRows_ReturnsZeroSummaryInsteadOfThrowing()
    {
        using var context = new TestDatabase();
        var target = context.Classes.Create("高二14班");
        var options = Options(target, nameColumn: 1);
        options.ClassColumnIndex = 0;

        // Every row has a blank class column, so nothing can be grouped: not an error, just 0 imported.
        var result = context.Import.ImportRows(Rows.Of(new[] { "", "张三" }), options);

        Assert.Equal(0, result.TotalImported);
        Assert.Equal(1, result.TotalSkipped);
        Assert.Empty(context.Students.GetByClass(target));
    }

    [Fact]
    public void ImportRows_MultiClass_ClassColumnEqualToNameColumn_UsesSingleClassPath()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        var options = Options(classId, nameColumn: 0);
        options.ClassColumnIndex = 0;

        var result = context.Import.ImportRows(Rows.Of(new[] { "张三" }, new[] { "李四" }), options);

        var summary = Assert.Single(result.Classes);
        Assert.Equal("高二14班", summary.ClassName);
        Assert.Equal(2, summary.Imported);
        Assert.Equal(new[] { "张三", "李四" }, context.Students.GetByClass(classId).Select(s => s.Name));
    }

    [Fact]
    public void ImportRows_EmptyRows_ProducesZeroCounts()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");

        var result = context.Import.ImportRows(Array.Empty<IReadOnlyList<string>>(), Options(classId));

        var summary = Assert.Single(result.Classes);
        Assert.Equal(0, summary.Imported);
        Assert.Equal(0, summary.SkippedBlank);
        Assert.Equal(0, result.TotalImported);
        Assert.Empty(context.Students.GetByClass(classId));
    }

    [Fact]
    public void ImportResult_BuildSummary_MentionsCountsAndIssues()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        context.Students.Add(classId, "张三");
        var rows = Rows.Of(new[] { "张三" }, new[] { "李四" }, new[] { "20240101" }, new[] { "" });

        var result = context.Import.ImportRows(rows, Options(classId));
        var text = result.BuildSummary();

        Assert.Contains("成功导入 1 人", text);
        Assert.Contains("高二14班", text);
        Assert.Contains("重名跳过 1 人", text);
        Assert.Contains("空白行跳过 1 行", text);
        Assert.Contains("异常数据 1 条", text);
    }
}
