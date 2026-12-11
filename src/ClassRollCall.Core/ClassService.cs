using Microsoft.Data.Sqlite;

namespace ClassRollCall.Core;

/// <summary>班级的增删改查。班级之间数据完全隔离。</summary>
public sealed class ClassService
{
    private readonly AppDatabase _database;

    public ClassService(AppDatabase database) => _database = database;

    public IReadOnlyList<SchoolClass> GetAll()
    {
        using var connection = _database.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT c.id,
                   c.name,
                   c.sort_order,
                   (SELECT COUNT(1) FROM students s WHERE s.class_id = c.id) AS student_count
            FROM classes c
            ORDER BY c.sort_order, c.id;
            """;

        var list = new List<SchoolClass>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new SchoolClass
            {
                Id = reader.GetInt64(0),
                Name = reader.GetString(1),
                SortOrder = reader.GetInt32(2),
                StudentCount = reader.GetInt32(3),
            });
        }

        return list;
    }

    public SchoolClass? GetById(long id)
    {
        if (id <= 0)
        {
            return null;
        }

        using var connection = _database.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT c.id,
                   c.name,
                   c.sort_order,
                   (SELECT COUNT(1) FROM students s WHERE s.class_id = c.id) AS student_count
            FROM classes c
            WHERE c.id = $id;
            """;
        command.Parameters.AddWithValue("$id", id);

        using var reader = command.ExecuteReader();
        return reader.Read()
            ? new SchoolClass
            {
                Id = reader.GetInt64(0),
                Name = reader.GetString(1),
                SortOrder = reader.GetInt32(2),
                StudentCount = reader.GetInt32(3),
            }
            : null;
    }

    public long Create(string name)
    {
        var normalized = NameRules.Normalize(name);
        if (!NameRules.IsValidClassName(normalized, out var reason))
        {
            throw new DomainException(reason ?? "班级名称无效。");
        }

        using var connection = _database.Open();
        using (var check = connection.CreateCommand())
        {
            check.CommandText = "SELECT COUNT(1) FROM classes WHERE name = $name;";
            check.Parameters.AddWithValue("$name", normalized);
            var exists = Convert.ToInt64(check.ExecuteScalar() ?? 0L);
            if (exists > 0)
            {
                throw new DomainException($"班级「{normalized}」已存在。");
            }
        }

        using (var insert = connection.CreateCommand())
        {
            insert.CommandText =
                """
                INSERT INTO classes(name, sort_order)
                VALUES($name, (SELECT IFNULL(MAX(sort_order), 0) + 1 FROM classes));
                """;
            insert.Parameters.AddWithValue("$name", normalized);
            insert.ExecuteNonQuery();
        }

        using var lastId = connection.CreateCommand();
        lastId.CommandText = "SELECT last_insert_rowid();";
        return Convert.ToInt64(lastId.ExecuteScalar() ?? 0L);
    }

    public void Rename(long id, string newName)
    {
        var normalized = NameRules.Normalize(newName);
        if (!NameRules.IsValidClassName(normalized, out var reason))
        {
            throw new DomainException(reason ?? "班级名称无效。");
        }

        using var connection = _database.Open();
        using (var check = connection.CreateCommand())
        {
            check.CommandText = "SELECT COUNT(1) FROM classes WHERE name = $name AND id <> $id;";
            check.Parameters.AddWithValue("$name", normalized);
            check.Parameters.AddWithValue("$id", id);
            var exists = Convert.ToInt64(check.ExecuteScalar() ?? 0L);
            if (exists > 0)
            {
                throw new DomainException($"班级「{normalized}」已存在。");
            }
        }

        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE classes SET name = $name WHERE id = $id;";
        command.Parameters.AddWithValue("$name", normalized);
        command.Parameters.AddWithValue("$id", id);
        if (command.ExecuteNonQuery() == 0)
        {
            throw new DomainException("班级不存在，可能已被删除。");
        }
    }

    public void Delete(long id)
    {
        using var connection = _database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM classes WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id);
        if (command.ExecuteNonQuery() == 0)
        {
            // 与 Rename 保持一致：删除不存在的班级要给出明确反馈，而不是静默成功。
            throw new DomainException("班级不存在，可能已被删除。");
        }
    }

    /// <summary>保证至少存在一个班级；返回第一个可用班级的 Id。</summary>
    public long EnsureAtLeastOneClass(string defaultName = "默认班级")
    {
        var all = GetAll();
        if (all.Count == 0)
        {
            return Create(defaultName);
        }

        var named = all.FirstOrDefault(c => string.Equals(c.Name, defaultName, StringComparison.OrdinalIgnoreCase));
        return named?.Id ?? all[0].Id;
    }

    internal static long? FindClassName(SqliteConnection connection, SqliteTransaction? transaction, string name)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT id FROM classes WHERE name = $name LIMIT 1;";
        command.Parameters.AddWithValue("$name", name);
        var result = command.ExecuteScalar();
        return result is null or DBNull ? null : Convert.ToInt64(result);
    }

    internal static long InsertClass(SqliteConnection connection, SqliteTransaction? transaction, string name)
    {
        using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText =
                """
                INSERT INTO classes(name, sort_order)
                VALUES($name, (SELECT IFNULL(MAX(sort_order), 0) + 1 FROM classes));
                """;
            insert.Parameters.AddWithValue("$name", name);
            insert.ExecuteNonQuery();
        }

        using var lastId = connection.CreateCommand();
        lastId.Transaction = transaction;
        lastId.CommandText = "SELECT last_insert_rowid();";
        return Convert.ToInt64(lastId.ExecuteScalar() ?? 0L);
    }
}
