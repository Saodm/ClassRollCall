using ClassRollCall.Core;

namespace ClassRollCall.Tests;

public class DatabaseServiceTests
{
    [Fact]
    public void EnsureCreated_IsIdempotent()
    {
        using var context = new TestDatabase();

        // Second and third calls must not throw and must not wipe existing data.
        context.Database.EnsureCreated();
        context.Database.EnsureCreated();

        var classId = context.Classes.Create("高二14班");
        context.Database.EnsureCreated();

        Assert.Equal("高二14班", context.Classes.GetById(classId)?.Name);
    }

    [Fact]
    public void EnsureCreated_CreatesFileOnDisk()
    {
        using var context = new TestDatabase();

        Assert.True(File.Exists(context.DatabasePath), "EnsureCreated should create the SQLite file.");
    }

    [Fact]
    public void ClassService_CreateReturnsIdAndIsReadable()
    {
        using var context = new TestDatabase();

        var id = context.Classes.Create("高二14班");

        Assert.True(id > 0);
        var loaded = context.Classes.GetById(id);
        Assert.NotNull(loaded);
        Assert.Equal("高二14班", loaded!.Name);
        Assert.Equal(0, loaded.StudentCount);
        Assert.Single(context.Classes.GetAll());
    }

    [Fact]
    public void ClassService_CreateTrimsName()
    {
        using var context = new TestDatabase();

        var id = context.Classes.Create("  \u3000高二14班 \u3000 ");

        Assert.Equal("高二14班", context.Classes.GetById(id)?.Name);
    }

    [Fact]
    public void ClassService_Create_DuplicateName_ThrowsDomainException()
    {
        using var context = new TestDatabase();
        context.Classes.Create("高二14班");

        var ex = Assert.Throws<DomainException>(() => context.Classes.Create("高二14班"));

        Assert.Contains("已存在", ex.Message);
        Assert.Single(context.Classes.GetAll());
    }

    [Fact]
    public void ClassService_Create_DuplicateNameIgnoringCase_ThrowsDomainException()
    {
        using var context = new TestDatabase();
        context.Classes.Create("ClassA");

        Assert.Throws<DomainException>(() => context.Classes.Create("classa"));
        Assert.Single(context.Classes.GetAll());
    }

    [Fact]
    public void ClassService_Create_EmptyName_ThrowsDomainException()
    {
        using var context = new TestDatabase();

        Assert.Throws<DomainException>(() => context.Classes.Create("   "));
        Assert.Empty(context.Classes.GetAll());
    }

    [Fact]
    public void ClassService_Rename_UpdatesName()
    {
        using var context = new TestDatabase();
        var id = context.Classes.Create("高二14班");

        context.Classes.Rename(id, " 高二15班 ");

        Assert.Equal("高二15班", context.Classes.GetById(id)?.Name);
    }

    [Fact]
    public void ClassService_Rename_ToExistingName_ThrowsDomainException()
    {
        using var context = new TestDatabase();
        var first = context.Classes.Create("高二14班");
        context.Classes.Create("高二15班");

        var ex = Assert.Throws<DomainException>(() => context.Classes.Rename(first, "高二15班"));

        Assert.Contains("已存在", ex.Message);
        Assert.Equal("高二14班", context.Classes.GetById(first)?.Name);
    }

    [Fact]
    public void ClassService_Rename_ToOwnName_IsAllowed()
    {
        using var context = new TestDatabase();
        var id = context.Classes.Create("高二14班");

        context.Classes.Rename(id, "高二14班");

        Assert.Equal("高二14班", context.Classes.GetById(id)?.Name);
    }

    [Fact]
    public void ClassService_Rename_MissingClass_ThrowsDomainException()
    {
        using var context = new TestDatabase();

        Assert.Throws<DomainException>(() => context.Classes.Rename(424242, "不存在班"));
    }

    [Fact]
    public void ClassService_Rename_EmptyName_ThrowsDomainException()
    {
        using var context = new TestDatabase();
        var id = context.Classes.Create("高二14班");

        Assert.Throws<DomainException>(() => context.Classes.Rename(id, "  "));
        Assert.Equal("高二14班", context.Classes.GetById(id)?.Name);
    }

    [Fact]
    public void ClassService_Delete_RemovesClass()
    {
        using var context = new TestDatabase();
        var id = context.Classes.Create("高二14班");

        context.Classes.Delete(id);

        Assert.Null(context.Classes.GetById(id));
        Assert.Empty(context.Classes.GetAll());
    }

    [Fact]
    public void ClassService_Delete_CascadesToStudents()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        context.Students.AddMany(classId, new[] { "张三", "李四", "王五" });
        Assert.Equal(3, context.Students.Count(classId));

        context.Classes.Delete(classId);

        Assert.Equal(0, context.Students.Count(classId));
        Assert.Empty(context.Students.GetByClass(classId));
    }

    [Fact]
    public void ClassService_GetById_NonPositiveId_ReturnsNull()
    {
        using var context = new TestDatabase();

        Assert.Null(context.Classes.GetById(0));
        Assert.Null(context.Classes.GetById(-5));
    }

    [Fact]
    public void ClassService_GetAll_ReportsStudentCountAndDisplayName()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        context.Students.AddMany(classId, new[] { "张三", "李四" });

        var schoolClass = context.Classes.GetAll().Single();

        Assert.Equal(2, schoolClass.StudentCount);
        Assert.Equal("高二14班 (2)", schoolClass.DisplayName);
    }

    [Fact]
    public void ClassService_EnsureAtLeastOneClass_CreatesDefaultWhenEmpty()
    {
        using var context = new TestDatabase();

        var id = context.Classes.EnsureAtLeastOneClass();

        Assert.True(id > 0);
        Assert.Equal("默认班级", context.Classes.GetById(id)?.Name);
    }

    [Fact]
    public void ClassService_EnsureAtLeastOneClass_ReusesExistingClass()
    {
        using var context = new TestDatabase();
        var first = context.Classes.Create("高二14班");

        var id = context.Classes.EnsureAtLeastOneClass();

        Assert.Equal(first, id);
        Assert.Single(context.Classes.GetAll());
    }

    [Fact]
    public void StudentService_Add_InsertsNormalizedName()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");

        var id = context.Students.Add(classId, "  \u3000张三\u200B \u3000");

        Assert.True(id > 0);
        var student = Assert.Single(context.Students.GetByClass(classId));
        Assert.Equal("张三", student.Name);
        Assert.Equal(classId, student.ClassId);
    }

    [Fact]
    public void StudentService_Add_InvalidName_ThrowsDomainException()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");

        Assert.Throws<DomainException>(() => context.Students.Add(classId, "   "));
        Assert.Throws<DomainException>(() => context.Students.Add(classId, "20240101"));
        Assert.Equal(0, context.Students.Count(classId));
    }

    [Fact]
    public void StudentService_Add_AllowsDuplicateNamesAsSeparateStudents()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");

        var first = context.Students.Add(classId, "张三");
        var second = context.Students.Add(classId, "张三");

        Assert.NotEqual(first, second);
        Assert.Equal(2, context.Students.Count(classId));
    }

    [Fact]
    public void StudentService_AddMany_SkipsBlankAndInvalidNames()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");

        var added = context.Students.AddMany(classId, new[] { "张三", "", "   ", "李四", "20240101", "王五" });

        Assert.Equal(3, added);
        Assert.Equal(new[] { "张三", "李四", "王五" }, context.Students.GetByClass(classId).Select(s => s.Name));
    }

    [Fact]
    public void StudentService_Rename_UpdatesName()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        var studentId = context.Students.Add(classId, "张三");

        context.Students.Rename(studentId, " 张三丰 ");

        Assert.Equal("张三丰", Assert.Single(context.Students.GetByClass(classId)).Name);
    }

    [Fact]
    public void StudentService_Rename_MissingStudent_ThrowsDomainException()
    {
        using var context = new TestDatabase();

        Assert.Throws<DomainException>(() => context.Students.Rename(999999, "张三"));
    }

    [Fact]
    public void StudentService_Rename_InvalidName_ThrowsDomainException()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        var studentId = context.Students.Add(classId, "张三");

        Assert.Throws<DomainException>(() => context.Students.Rename(studentId, "123456"));
        Assert.Equal("张三", Assert.Single(context.Students.GetByClass(classId)).Name);
    }

    [Fact]
    public void StudentService_Delete_RemovesOnlyRequestedStudents()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        context.Students.AddMany(classId, new[] { "张三", "李四", "王五" });
        var students = context.Students.GetByClass(classId);
        var target = students.Single(s => s.Name == "李四");

        var deleted = context.Students.Delete(new[] { target.Id, target.Id });

        Assert.Equal(1, deleted);
        Assert.Equal(new[] { "张三", "王五" }, context.Students.GetByClass(classId).Select(s => s.Name));
    }

    [Fact]
    public void StudentService_Delete_EmptyList_ReturnsZero()
    {
        using var context = new TestDatabase();

        Assert.Equal(0, context.Students.Delete(Array.Empty<long>()));
    }

    [Fact]
    public void StudentService_DeleteAll_ClearsClassOnly()
    {
        using var context = new TestDatabase();
        var first = context.Classes.Create("高二14班");
        var second = context.Classes.Create("高二15班");
        context.Students.AddMany(first, new[] { "张三", "李四" });
        context.Students.AddMany(second, new[] { "王五" });

        var deleted = context.Students.DeleteAll(first);

        Assert.Equal(2, deleted);
        Assert.Equal(0, context.Students.Count(first));
        Assert.Equal(1, context.Students.Count(second));
    }

    [Fact]
    public void StudentService_Search_FiltersByKeyword()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        context.Students.AddMany(classId, new[] { "张三", "张三丰", "李四", "王五" });

        Assert.Equal(
            new[] { "张三", "张三丰" },
            context.Students.Search(classId, "张").Select(s => s.Name));

        Assert.Equal(new[] { "张三丰" }, context.Students.Search(classId, "三丰").Select(s => s.Name));
    }

    [Fact]
    public void StudentService_Search_BlankKeyword_ReturnsAll()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        context.Students.AddMany(classId, new[] { "张三", "李四" });

        Assert.Equal(2, context.Students.Search(classId, null).Count);
        Assert.Equal(2, context.Students.Search(classId, "   ").Count);
    }

    [Fact]
    public void StudentService_Search_EscapesLikeWildcards()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        context.Students.AddMany(classId, new[] { "张三", "李四", "100%的人" });

        // A bare '%' would match everything if it were not escaped.
        Assert.Equal(new[] { "100%的人" }, context.Students.Search(classId, "%").Select(s => s.Name));
    }

    [Fact]
    public void StudentService_Search_NoMatch_ReturnsEmpty()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");
        context.Students.AddMany(classId, new[] { "张三", "李四" });

        Assert.Empty(context.Students.Search(classId, "王五"));
    }

    [Fact]
    public void StudentService_Count_IsAccurate()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");

        Assert.Equal(0, context.Students.Count(classId));

        context.Students.AddMany(classId, new[] { "张三", "李四", "王五" });
        Assert.Equal(3, context.Students.Count(classId));

        var one = context.Students.GetByClass(classId).First();
        context.Students.Delete(new[] { one.Id });
        Assert.Equal(2, context.Students.Count(classId));
    }

    [Fact]
    public void Students_OfDifferentClasses_StayIsolated()
    {
        using var context = new TestDatabase();
        var first = context.Classes.Create("高二14班");
        var second = context.Classes.Create("高二15班");

        context.Students.AddMany(first, new[] { "张三", "李四" });
        context.Students.AddMany(second, new[] { "王五", "赵六", "钱七" });

        Assert.Equal(2, context.Students.Count(first));
        Assert.Equal(3, context.Students.Count(second));
        Assert.Equal(new[] { "张三", "李四" }, context.Students.GetByClass(first).Select(s => s.Name));
        Assert.Equal(new[] { "王五", "赵六", "钱七" }, context.Students.GetByClass(second).Select(s => s.Name));

        // Deleting every student of one class must not touch the other class.
        context.Students.DeleteAll(first);
        Assert.Equal(0, context.Students.Count(first));
        Assert.Equal(3, context.Students.Count(second));

        // Search is scoped to the class as well.
        Assert.Empty(context.Students.Search(second, "张"));
        Assert.Single(context.Students.Search(second, "王"));
    }

    [Fact]
    public void Students_SameNameInDifferentClasses_AreIndependent()
    {
        using var context = new TestDatabase();
        var first = context.Classes.Create("高二14班");
        var second = context.Classes.Create("高二15班");

        var firstId = context.Students.Add(first, "张三");
        var secondId = context.Students.Add(second, "张三");

        Assert.NotEqual(firstId, secondId);
        Assert.True(context.Students.ExistsName(first, "张三"));
        Assert.True(context.Students.ExistsName(second, "张三"));

        context.Students.Rename(firstId, "张三丰");
        Assert.Equal(new[] { "张三丰" }, context.Students.GetByClass(first).Select(s => s.Name));
        Assert.Equal(new[] { "张三" }, context.Students.GetByClass(second).Select(s => s.Name));
    }

    [Fact]
    public void StudentService_ExistsName_IsClassScoped()
    {
        using var context = new TestDatabase();
        var first = context.Classes.Create("高二14班");
        var second = context.Classes.Create("高二15班");
        context.Students.Add(first, "张三");

        Assert.True(context.Students.ExistsName(first, "张三"));
        Assert.False(context.Students.ExistsName(second, "张三"));
        Assert.False(context.Students.ExistsName(first, "李四"));
    }

    [Fact]
    public void StudentService_SortOrder_FollowsInsertionOrder()
    {
        using var context = new TestDatabase();
        var classId = context.Classes.Create("高二14班");

        context.Students.AddMany(classId, new[] { "张三", "李四", "王五" });

        var students = context.Students.GetByClass(classId);
        Assert.Equal(new[] { "张三", "李四", "王五" }, students.Select(s => s.Name));
        Assert.Equal(new[] { 1, 2, 3 }, students.Select(s => s.SortOrder));
    }

    [Fact]
    public void ClassService_GetAll_OrdersBySortOrder()
    {
        using var context = new TestDatabase();

        context.Classes.Create("一班");
        context.Classes.Create("二班");
        context.Classes.Create("三班");

        Assert.Equal(new[] { "一班", "二班", "三班" }, context.Classes.GetAll().Select(c => c.Name));
    }
}
