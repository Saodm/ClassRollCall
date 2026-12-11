namespace ClassRollCall.Core;

/// <summary>
/// 随机抽取。使用部分洗牌（partial Fisher-Yates），每个人被抽中的概率均等，
/// 且一次抽取多个人时不会重复抽到同一个学生。
/// </summary>
public sealed class DrawService
{
    private readonly Random _random;

    public DrawService(Random? random = null) => _random = random ?? Random.Shared;

    /// <summary>从名单中抽取至多 <paramref name="count"/> 个互不相同的学生。</summary>
    public IReadOnlyList<Student> Pick(IReadOnlyList<Student> pool, int count)
    {
        if (pool is null || pool.Count == 0 || count <= 0)
        {
            return Array.Empty<Student>();
        }

        count = Math.Min(count, pool.Count);
        var indices = new int[pool.Count];
        for (var i = 0; i < indices.Length; i++)
        {
            indices[i] = i;
        }

        for (var i = 0; i < count; i++)
        {
            var j = _random.Next(i, indices.Length);
            (indices[i], indices[j]) = (indices[j], indices[i]);
        }

        var result = new Student[count];
        for (var i = 0; i < count; i++)
        {
            result[i] = pool[indices[i]];
        }

        return result;
    }

    /// <summary>动画用的随机姓名（允许看起来重复，仅用于滚动效果）。</summary>
    public string RandomName(IReadOnlyList<Student>? pool)
    {
        if (pool is null || pool.Count == 0)
        {
            return string.Empty;
        }

        return pool[_random.Next(pool.Count)].Name;
    }
}
