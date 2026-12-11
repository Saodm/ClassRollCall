using ClassRollCall.Core;
using Microsoft.Data.Sqlite;

namespace ClassRollCall.Tests;

/// <summary>
/// Redirects AppLog to an isolated temp file for the whole test run, so deliberately-corrupt
/// settings.json fixtures never append errors to the real user log in %LOCALAPPDATA%.
/// </summary>
internal static class TestLogIsolation
{
    private static string? _directory;

    public static void EnsureRedirected()
    {
        if (_directory is not null)
        {
            return;
        }

        _directory = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "ClassRollCall.Tests",
            "logs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        AppLog.LogFilePathOverride = System.IO.Path.Combine(_directory, "app.log");
    }
}

/// <summary>Isolated folder under the system temp directory; deleted on dispose.</summary>
internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "ClassRollCall.Tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Combine(string fileName) => System.IO.Path.Combine(Path, fileName);

    public void Dispose()
    {
        // Pooling keeps SQLite file handles alive; drop them before deleting.
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch
        {
            // Temp cleanup must never fail a test.
        }
    }
}

/// <summary>
/// Creates an isolated on-disk database for one test.
/// Never touches AppPaths, so the real user profile stays untouched.
/// </summary>
internal sealed class TestDatabase : IDisposable
{
    private readonly TempDirectory _temp = new();

    public TestDatabase()
    {
        TestLogIsolation.EnsureRedirected();
        DatabasePath = _temp.Combine("classrollcall.db");

        Database = new AppDatabase(DatabasePath);
        Database.EnsureCreated();

        Classes = new ClassService(Database);
        Students = new StudentService(Database);
        Excel = new ExcelService();
        Import = new ImportService(Database, Classes, Students, Excel);
    }

    public string DatabasePath { get; }

    public AppDatabase Database { get; }

    public ClassService Classes { get; }

    public StudentService Students { get; }

    public ExcelService Excel { get; }

    public ImportService Import { get; }

    public void Dispose() => _temp.Dispose();
}

/// <summary>Small helpers for building synthetic Excel-shaped rows.</summary>
internal static class Rows
{
    public static IReadOnlyList<IReadOnlyList<string>> Of(params string[][] rows) =>
        rows.Select(row => (IReadOnlyList<string>)row).ToList();
}

internal static class Pools
{
    /// <summary>Students with distinct names, so reference identity and name identity agree.</summary>
    public static List<Student> Of(params string[] names) =>
        names.Select((name, index) => new Student
        {
            Id = index + 1,
            ClassId = 1,
            Name = name,
            SortOrder = index + 1,
        }).ToList();
}
