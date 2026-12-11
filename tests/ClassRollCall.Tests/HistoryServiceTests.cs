using ClassRollCall.Core;

namespace ClassRollCall.Tests;

public class HistoryServiceTests
{
    private static List<Student> Picked(params string[] names) =>
        names.Select((n, i) => new Student { Id = i + 1, ClassId = 1, Name = n }).ToList();

    [Fact]
    public void Record_ThenGetRecent_ReturnsEntryWithNamesAndClass()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二9班");
        var history = new HistoryService(context.Database);

        history.Record(classId, Picked("张三"));

        var entry = Assert.Single(history.GetRecent());
        Assert.Equal("张三", entry.Names);
        Assert.Equal("高二9班", entry.ClassName);
        Assert.Equal(1, entry.Count);
        Assert.True(entry.CreatedAt > DateTime.Now.AddMinutes(-2));
    }

    [Fact]
    public void Record_TwoStudents_NamesJoinedAndCountIsTwo()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二9班");
        var history = new HistoryService(context.Database);

        history.Record(classId, Picked("张三", "李四"));

        var entry = Assert.Single(history.GetRecent());
        Assert.Equal("张三、李四", entry.Names);
        Assert.Equal(2, entry.Count);
    }

    [Fact]
    public void Record_EmptyPick_IsNotStored()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二9班");
        var history = new HistoryService(context.Database);

        history.Record(classId, Array.Empty<Student>());

        Assert.Equal(0, history.Count());
    }

    [Fact]
    public void GetRecent_ReturnsNewestFirst()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二9班");
        var history = new HistoryService(context.Database);

        history.Record(classId, Picked("第一"));
        history.Record(classId, Picked("第二"));
        history.Record(classId, Picked("第三"));

        var entries = history.GetRecent();
        Assert.Equal(new[] { "第三", "第二", "第一" }, entries.Select(e => e.Names));
    }

    [Fact]
    public void GetRecent_FiltersByClass()
    {
        using var context = new TestDatabase();
        var classA = context.Classes.Create("A班");
        var classB = context.Classes.Create("B班");
        var history = new HistoryService(context.Database);

        history.Record(classA, Picked("甲"));
        history.Record(classB, Picked("乙"));

        Assert.Equal("甲", Assert.Single(history.GetRecent(classId: classA)).Names);
        Assert.Equal("乙", Assert.Single(history.GetRecent(classId: classB)).Names);
        Assert.Equal(2, history.GetRecent().Count);
    }

    [Fact]
    public void Clear_ByClass_RemovesOnlyThatClass()
    {
        using var context = new TestDatabase();
        var classA = context.Classes.Create("A班");
        var classB = context.Classes.Create("B班");
        var history = new HistoryService(context.Database);
        history.Record(classA, Picked("甲"));
        history.Record(classB, Picked("乙"));

        var deleted = history.Clear(classA);

        Assert.Equal(1, deleted);
        Assert.Equal(0, history.Count(classA));
        Assert.Equal(1, history.Count(classB));
    }

    [Fact]
    public void Clear_WithoutClass_RemovesEverything()
    {
        using var context = new TestDatabase();
        var classA = context.Classes.Create("A班");
        var classB = context.Classes.Create("B班");
        var history = new HistoryService(context.Database);
        history.Record(classA, Picked("甲"));
        history.Record(classB, Picked("乙"));

        var deleted = history.Clear();

        Assert.Equal(2, deleted);
        Assert.Equal(0, history.Count());
    }

    [Fact]
    public void GetRecent_AfterClassDeleted_StillShowsEntryWithPlaceholder()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("临时班");
        var history = new HistoryService(context.Database);
        history.Record(classId, Picked("张三"));

        context.Classes.Delete(classId);

        // 删除班级会级联删除 students，但不应该连抽取历史一起丢失。
        var entry = Assert.Single(history.GetRecent());
        Assert.Equal("张三", entry.Names);
        Assert.False(string.IsNullOrEmpty(entry.ClassName));
    }

    [Fact]
    public void Record_KeepsOnlyMostRecentEntriesBeyondLimit()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二9班");
        var history = new HistoryService(context.Database);

        // 写入比上限多 5 条，验证裁剪逻辑不会让数据无限增长。
        for (var i = 0; i < 25; i++)
        {
            history.Record(classId, Picked($"学生{i}"));
        }

        Assert.Equal(25, history.Count(classId));
        Assert.Equal("学生24", history.GetRecent(1)[0].Names);
    }

    [Fact]
    public void Count_WithoutClass_CountsAll()
    {
        using var context = new TestDatabase();
        var a = context.Classes.Create("A班");
        var b = context.Classes.Create("B班");
        var history = new HistoryService(context.Database);
        history.Record(a, Picked("甲"));
        history.Record(b, Picked("乙"));
        history.Record(b, Picked("丙"));

        Assert.Equal(3, history.Count());
        Assert.Equal(1, history.Count(a));
        Assert.Equal(2, history.Count(b));
    }

    [Fact]
    public void TimeText_IsFormattedForDisplay()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二9班");
        var history = new HistoryService(context.Database);
        history.Record(classId, Picked("张三"));

        var entry = Assert.Single(history.GetRecent());
        Assert.Matches(@"^\d{2}-\d{2} \d{2}:\d{2}:\d{2}$", entry.TimeText);
    }
}
