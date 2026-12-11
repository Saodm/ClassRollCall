namespace ClassRollCall.Core;

/// <summary>学生的增删改查。每位学生拥有独立 Id，同名学生互不影响。</summary>
public sealed class StudentService
{
    private readonly AppDatabase _database;

    public StudentService(AppDatabase database) => _database = database;

    public IReadOnlyList<Student> GetByClass(long classId)
    {
        using var connection = _database.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT id, class_id, name, sort_order
            FROM students
            WHERE class_id = $classId
            ORDER BY sort_order, id;
            """;
        command.Parameters.AddWithValue("$classId", classId);
        return ReadStudents(command);
    }

    public IReadOnlyList<Student> Search(long classId, string? keyword)
    {
        var term = (keyword ?? string.Empty).Trim();
        using var connection = _database.Open();
        using var command = connection.CreateCommand();
        if (term.Length == 0)
        {
            command.CommandText =
                """
                SELECT id, class_id, name, sort_order
                FROM students
                WHERE class_id = $classId
                ORDER BY sort_order, id;
                """;
        }
        else
        {
            command.CommandText =
                """
                SELECT id, class_id, name, sort_order
                FROM students
                WHERE class_id = $classId AND name LIKE $pattern ESCAPE '\'
                ORDER BY sort_order, id;
                """;
            var escaped = term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
            command.Parameters.AddWithValue("$pattern", $"%{escaped}%");
        }

        command.Parameters.AddWithValue("$classId", classId);
        return ReadStudents(command);
    }

    public int Count(long classId)
    {
        using var connection = _database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(1) FROM students WHERE class_id = $classId;";
        command.Parameters.AddWithValue("$classId", classId);
        return Convert.ToInt32(command.ExecuteScalar() ?? 0);
    }

    public long Add(long classId, string name)
    {
        var normalized = NameRules.Normalize(name);
        if (!NameRules.IsValidName(normalized, out var reason))
        {
            throw new DomainException(reason ?? "姓名无效。");
        }

        EnsureClassExists(classId);

        using var connection = _database.Open();
        return Insert(connection, null, classId, normalized);
    }

    /// <summary>批量添加（留空自动跳过），返回真正写入的人数。</summary>
    public int AddMany(long classId, IEnumerable<string> names)
    {
        var cleaned = new List<string>();
        foreach (var name in names)
        {
            var normalized = NameRules.Normalize(name);
            if (NameRules.IsValidName(normalized, out _))
            {
                cleaned.Add(normalized);
            }
        }

        if (cleaned.Count == 0)
        {
            return 0;
        }

        using var connection = _database.Open();
        using var transaction = connection.BeginTransaction();
        foreach (var name in cleaned)
        {
            Insert(connection, transaction, classId, name);
        }

        transaction.Commit();
        return cleaned.Count;
    }

    public void Rename(long id, string newName)
    {
        var normalized = NameRules.Normalize(newName);
        if (!NameRules.IsValidName(normalized, out var reason))
        {
            throw new DomainException(reason ?? "姓名无效。");
        }

        using var connection = _database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE students SET name = $name WHERE id = $id;";
        command.Parameters.AddWithValue("$name", normalized);
        command.Parameters.AddWithValue("$id", id);
        if (command.ExecuteNonQuery() == 0)
        {
            throw new DomainException("学生不存在，可能已被删除。");
        }
    }

    public int Delete(IEnumerable<long> ids)
    {
        var idList = ids.Distinct().ToList();
        if (idList.Count == 0)
        {
            return 0;
        }

        using var connection = _database.Open();
        using var transaction = connection.BeginTransaction();
        var deleted = 0;
        foreach (var id in idList)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "DELETE FROM students WHERE id = $id;";
            command.Parameters.AddWithValue("$id", id);
            deleted += command.ExecuteNonQuery();
        }

        transaction.Commit();
        return deleted;
    }

    public int DeleteAll(long classId)
    {
        using var connection = _database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM students WHERE class_id = $classId;";
        command.Parameters.AddWithValue("$classId", classId);
        return command.ExecuteNonQuery();
    }

    public bool ExistsName(long classId, string name)
    {
        using var connection = _database.Open();
        using var command = connection.CreateCommand();
        // 与导入流程保持一致：英文姓名大小写不同也视为同名。
        command.CommandText =
            "SELECT COUNT(1) FROM students WHERE class_id = $classId AND name = $name COLLATE NOCASE;";
        command.Parameters.AddWithValue("$classId", classId);
        command.Parameters.AddWithValue("$name", name);
        return Convert.ToInt64(command.ExecuteScalar() ?? 0L) > 0;
    }

    /// <summary>班级是否存在；不存在时抛出可直接展示给用户的业务异常。</summary>
    private void EnsureClassExists(long classId)
    {
        using var connection = _database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(1) FROM classes WHERE id = $id;";
        command.Parameters.AddWithValue("$id", classId);
        if (Convert.ToInt64(command.ExecuteScalar() ?? 0L) == 0)
        {
            throw new DomainException("目标班级不存在，可能已被删除，请刷新后重试。");
        }
    }

    internal static long Insert(
        Microsoft.Data.Sqlite.SqliteConnection connection,
        Microsoft.Data.Sqlite.SqliteTransaction? transaction,
        long classId,
        string normalizedName)
    {
        using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText =
                """
                INSERT INTO students(class_id, name, sort_order)
                VALUES($classId, $name, (SELECT IFNULL(MAX(sort_order), 0) + 1 FROM students WHERE class_id = $classId));
                """;
            insert.Parameters.AddWithValue("$classId", classId);
            insert.Parameters.AddWithValue("$name", normalizedName);
            insert.ExecuteNonQuery();
        }

        using var lastId = connection.CreateCommand();
        lastId.Transaction = transaction;
        lastId.CommandText = "SELECT last_insert_rowid();";
        return Convert.ToInt64(lastId.ExecuteScalar() ?? 0L);
    }

    private static List<Student> ReadStudents(Microsoft.Data.Sqlite.SqliteCommand command)
    {
        var list = new List<Student>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new Student
            {
                Id = reader.GetInt64(0),
                ClassId = reader.GetInt64(1),
                Name = reader.GetString(2),
                SortOrder = reader.GetInt32(3),
            });
        }

        return list;
    }
}
