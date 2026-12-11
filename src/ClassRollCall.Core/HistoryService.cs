using Microsoft.Data.Sqlite;

namespace ClassRollCall.Core;

/// <summary>一条抽取记录。</summary>
public sealed class DrawHistoryEntry
{
    public long Id { get; set; }

    public long ClassId { get; set; }

    /// <summary>抽取时所属班级名称（班级被删除后仍保留用于显示）。</summary>
    public string ClassName { get; set; } = string.Empty;

    public string Names { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public int Count => Names.Length == 0 ? 0 : Names.Split('、').Length;

    public string TimeText => CreatedAt.ToString("MM-dd HH:mm:ss");
}

/// <summary>抽取历史记录：写入、查询、清空。</summary>
public sealed class HistoryService
{
    /// <summary>默认只保留最近这么多条，避免数据库无限增长。</summary>
    public const int MaxEntries = 2000;

    private readonly AppDatabase _database;

    public HistoryService(AppDatabase database) => _database = database;

    public long Record(long classId, IEnumerable<Student> picked)
    {
        var students = picked.ToList();
        if (students.Count == 0)
        {
            return 0;
        }

        using var connection = _database.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO draw_history(class_id, student_ids, names)
            VALUES($classId, $ids, $names);
            """;
        command.Parameters.AddWithValue("$classId", classId);
        command.Parameters.AddWithValue("$ids", string.Join(",", students.Select(s => s.Id)));
        command.Parameters.AddWithValue("$names", string.Join("、", students.Select(s => s.Name)));
        command.ExecuteNonQuery();

        long id;
        using (var lastId = connection.CreateCommand())
        {
            lastId.CommandText = "SELECT last_insert_rowid();";
            id = Convert.ToInt64(lastId.ExecuteScalar() ?? 0L);
        }

        // 超出上限时丢弃最旧的记录。
        using (var prune = connection.CreateCommand())
        {
            prune.CommandText =
                """
                DELETE FROM draw_history
                WHERE id NOT IN (SELECT id FROM draw_history ORDER BY id DESC LIMIT $max);
                """;
            prune.Parameters.AddWithValue("$max", MaxEntries);
            prune.ExecuteNonQuery();
        }

        return id;
    }

    /// <summary>按时间倒序取记录；classId 为 0 表示所有班级。</summary>
    public IReadOnlyList<DrawHistoryEntry> GetRecent(int limit = 200, long classId = 0)
    {
        using var connection = _database.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT h.id,
                   h.class_id,
                   IFNULL(c.name, '（已删除的班级）') AS class_name,
                   h.names,
                   h.created_at
            FROM draw_history h
            LEFT JOIN classes c ON c.id = h.class_id
            WHERE ($classId = 0 OR h.class_id = $classId)
            ORDER BY h.id DESC
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$classId", classId);
        command.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, MaxEntries));

        var list = new List<DrawHistoryEntry>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new DrawHistoryEntry
            {
                Id = reader.GetInt64(0),
                ClassId = reader.GetInt64(1),
                ClassName = reader.GetString(2),
                Names = reader.GetString(3),
                CreatedAt = ParseDate(reader.GetString(4)),
            });
        }

        return list;
    }

    public int Count(long classId = 0)
    {
        using var connection = _database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(1) FROM draw_history WHERE ($classId = 0 OR class_id = $classId);";
        command.Parameters.AddWithValue("$classId", classId);
        return Convert.ToInt32(command.ExecuteScalar() ?? 0);
    }

    /// <summary>清空记录；classId 为 0 表示清空全部。</summary>
    public int Clear(long classId = 0)
    {
        using var connection = _database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM draw_history WHERE ($classId = 0 OR class_id = $classId);";
        command.Parameters.AddWithValue("$classId", classId);
        return command.ExecuteNonQuery();
    }

    private static DateTime ParseDate(string value) =>
        DateTime.TryParse(value, out var parsed) ? parsed : DateTime.MinValue;
}
