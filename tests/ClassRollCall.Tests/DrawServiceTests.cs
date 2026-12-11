using ClassRollCall.Core;

namespace ClassRollCall.Tests;

public class DrawServiceTests
{
    [Fact]
    public void Pick_ReturnsRequestedCount()
    {
        var pool = Pools.Of("张三", "李四", "王五", "赵六", "钱七");
        var service = new DrawService(new Random(1234));

        var picked = service.Pick(pool, 3);

        Assert.Equal(3, picked.Count);
    }

    [Fact]
    public void Pick_NeverReturnsSameStudentTwiceInOneCall()
    {
        var pool = Pools.Of("张三", "李四", "王五", "赵六", "钱七", "孙八", "周九", "吴十");
        var service = new DrawService(new Random(20240101));

        for (var round = 0; round < 200; round++)
        {
            var picked = service.Pick(pool, pool.Count);

            Assert.Equal(pool.Count, picked.Count);
            Assert.Equal(pool.Count, picked.Select(s => s.Id).Distinct().Count());
            Assert.Equal(pool.Count, picked.Select(s => s.Name).Distinct().Count());
            Assert.Equal(
                pool.Select(s => s.Name).OrderBy(n => n, StringComparer.Ordinal),
                picked.Select(s => s.Name).OrderBy(n => n, StringComparer.Ordinal));
        }
    }

    [Theory]
    [InlineData(5, 5)]
    [InlineData(9, 5)]
    [InlineData(int.MaxValue, 5)]
    public void Pick_ClampsCountToPoolSize(int requested, int expected)
    {
        var pool = Pools.Of("张三", "李四", "王五", "赵六", "钱七");
        var service = new DrawService(new Random(7));

        var picked = service.Pick(pool, requested);

        Assert.Equal(expected, picked.Count);
        Assert.Equal(pool.Count, picked.Select(s => s.Id).Distinct().Count());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void Pick_NonPositiveCount_ReturnsEmpty(int count)
    {
        var pool = Pools.Of("张三", "李四");
        var service = new DrawService(new Random(7));

        Assert.Empty(service.Pick(pool, count));
    }

    [Fact]
    public void Pick_EmptyPool_ReturnsEmpty()
    {
        var service = new DrawService(new Random(7));

        Assert.Empty(service.Pick(Array.Empty<Student>(), 3));
    }

    [Fact]
    public void Pick_NullPool_ReturnsEmpty()
    {
        var service = new DrawService(new Random(7));

        Assert.Empty(service.Pick(null!, 3));
    }

    [Fact]
    public void Pick_SingleStudentPool_AlwaysReturnsThatStudent()
    {
        var pool = Pools.Of("张三");
        var service = new DrawService(new Random(7));

        for (var i = 0; i < 50; i++)
        {
            var picked = service.Pick(pool, 1);
            Assert.Single(picked);
            Assert.Equal("张三", picked[0].Name);
        }
    }

    [Fact]
    public void Pick_IsStatisticallyFair_AcrossManySinglePersonDraws()
    {
        var pool = Pools.Of("张三", "李四", "王五", "赵六", "钱七", "孙八", "周九", "吴十", "郑一", "王二");
        var service = new DrawService(new Random(987654321));

        const int draws = 20000;
        var hits = pool.ToDictionary(s => s.Name, _ => 0, StringComparer.Ordinal);

        for (var i = 0; i < draws; i++)
        {
            var picked = service.Pick(pool, 1);
            Assert.Single(picked);
            hits[picked[0].Name]++;
        }

        foreach (var student in pool)
        {
            Assert.True(
                hits[student.Name] > 0,
                $"Student \"{student.Name}\" was never picked in {draws} draws.");
        }

        const double expected = 1.0 / 10.0;
        const double lower = 0.075;
        const double upper = 0.125;
        foreach (var (name, count) in hits)
        {
            var frequency = (double)count / draws;
            Assert.True(
                frequency is >= lower and <= upper,
                $"Student \"{name}\" was picked {count} times out of {draws} " +
                $"(frequency {frequency:F4}, expected {expected:F4} within [{lower:F3}, {upper:F3}]).");
        }

        Assert.Equal(draws, hits.Values.Sum());
    }

    [Fact]
    public void Pick_MultiPersonDraw_IsAlsoStatisticallyFair()
    {
        var pool = Pools.Of("张三", "李四", "王五", "赵六", "钱七", "孙八", "周九", "吴十");
        var service = new DrawService(new Random(13579));

        const int draws = 4000;
        var hits = pool.ToDictionary(s => s.Name, _ => 0, StringComparer.Ordinal);

        for (var i = 0; i < draws; i++)
        {
            foreach (var student in service.Pick(pool, 3))
            {
                hits[student.Name]++;
            }
        }

        // Each draw takes 3 of 8, so a given student appears in 3/8 of all draws.
        const double expected = 3.0 / 8.0;
        foreach (var (name, count) in hits)
        {
            var frequency = (double)count / draws;
            Assert.True(
                frequency is >= expected - 0.04 and <= expected + 0.04,
                $"Student \"{name}\" appeared in {count} of {draws} draws " +
                $"(frequency {frequency:F4}, expected about {expected:F4}).");
        }

        Assert.Equal(draws * 3, hits.Values.Sum());
    }

    [Fact]
    public void RandomName_ReturnsNameFromPool()
    {
        var pool = Pools.Of("张三", "李四", "王五");
        var service = new DrawService(new Random(42));
        var names = pool.Select(s => s.Name).ToHashSet(StringComparer.Ordinal);

        for (var i = 0; i < 100; i++)
        {
            Assert.Contains(service.RandomName(pool), names);
        }
    }

    [Fact]
    public void RandomName_EmptyPool_ReturnsEmptyString()
    {
        var service = new DrawService(new Random(42));

        Assert.Equal(string.Empty, service.RandomName(Array.Empty<Student>()));
    }
}
