using ClassRollCall.Core;

namespace ClassRollCall.App.Services;

/// <summary>
/// 应用级单例容器：持有设置、数据库、各业务服务和窗口引用。
/// </summary>
public sealed class AppHost
{
    private AppHost()
    {
    }

    public static AppHost Current { get; private set; } = null!;

    public SettingsStore SettingsStore { get; private init; } = null!;

    public AppSettings Settings { get; private set; } = new();

    public AppDatabase Database { get; private init; } = null!;

    public ClassService Classes { get; private init; } = null!;

    public StudentService Students { get; private init; } = null!;

    public ExcelService Excel { get; private init; } = null!;

    public ImportService Importer { get; private init; } = null!;

    public DrawService Draw { get; private init; } = new();

    public HistoryService History { get; private init; } = null!;

    public AutoStartService AutoStart { get; private init; } = new();

    public event EventHandler? SettingsChanged;

    public event EventHandler? ClassesChanged;

    public static AppHost Create()
    {
        AppPaths.EnsureDirectories();

        var store = new SettingsStore();
        var settings = store.Load();
        var database = new AppDatabase();
        database.EnsureCreated();

        var classes = new ClassService(database);
        var students = new StudentService(database);
        var excel = new ExcelService();

        Current = new AppHost
        {
            SettingsStore = store,
            Settings = settings,
            Database = database,
            Classes = classes,
            Students = students,
            Excel = excel,
            Importer = new ImportService(database, classes, students, excel),
            History = new HistoryService(database),
            AutoStart = new AutoStartService(),
        };

        return Current;
    }

    public long CurrentClassId
    {
        get
        {
            var classes = Classes.GetAll();
            if (classes.Count == 0)
            {
                return 0;
            }

            var current = classes.FirstOrDefault(c => c.Id == Settings.CurrentClassId);
            if (current is not null)
            {
                return current.Id;
            }

            Settings.CurrentClassId = classes[0].Id;
            SettingsStore.Save(Settings);
            return classes[0].Id;
        }
        set
        {
            if (value == Settings.CurrentClassId)
            {
                return;
            }

            Settings.CurrentClassId = value;
            SettingsStore.Save(Settings);
            ClassesChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public SchoolClass? CurrentClass
    {
        get
        {
            var id = CurrentClassId;
            return id == 0 ? null : Classes.GetById(id);
        }
    }

    public IReadOnlyList<Student> CurrentStudents()
    {
        var id = CurrentClassId;
        return id == 0 ? Array.Empty<Student>() : Students.GetByClass(id);
    }

    public void SaveSettings()
    {
        SettingsStore.Save(Settings);
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void RaiseClassesChanged() => ClassesChanged?.Invoke(this, EventArgs.Empty);
}
