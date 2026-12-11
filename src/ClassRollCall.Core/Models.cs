namespace ClassRollCall.Core;

public sealed class SchoolClass
{
    public long Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public int SortOrder { get; set; }

    public int StudentCount { get; set; }

    /// <summary>下拉框显示用："高二14班 (45)"。</summary>
    public string DisplayName => StudentCount > 0 ? $"{Name} ({StudentCount})" : Name;

    public override string ToString() => Name;
}

public sealed class Student
{
    public long Id { get; set; }

    public long ClassId { get; set; }

    public string Name { get; set; } = string.Empty;

    public int SortOrder { get; set; }

    public override string ToString() => Name;
}

/// <summary>可以直接展示给用户的业务错误。</summary>
public sealed class DomainException : Exception
{
    public DomainException(string message) : base(message)
    {
    }
}

/// <summary>姓名规范化与合法性判断（Excel 导入、手工录入共用）。</summary>
public static class NameRules
{
    public const int MaxNameLength = 40;

    public const int MaxClassNameLength = 40;

    /// <summary>
    /// 去掉首尾空白、全角空格、不可见字符以及包裹的引号；
    /// 姓名内部字符一律保留原样（复姓、生僻字、英文名、含空格的名字都不改写）。
    /// </summary>
    public static string Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var buffer = new char[raw.Length];
        var index = 0;
        foreach (var ch in raw)
        {
            if (ch is '\u200B' or '\u200C' or '\u200D' or '\uFEFF' or '\u0000')
            {
                continue;
            }

            buffer[index++] = ch;
        }

        var text = new string(buffer, 0, index);
        // 全角空格 / 不换行空格 / 制表符只在首尾当作空白处理，内部原样保留。
        return text.Trim(' ', '\t', '\r', '\n', '\u00A0', '\u3000', '"', '\'', '‘', '’', '“', '”');
    }

    public static bool IsValidName(string normalized, out string? reason)
    {
        reason = null;
        if (normalized.Length == 0)
        {
            reason = "姓名为空";
            return false;
        }

        if (normalized.Length > MaxNameLength)
        {
            reason = $"姓名超过 {MaxNameLength} 个字符";
            return false;
        }

        if (normalized.All(char.IsDigit))
        {
            reason = "内容全是数字，可能是学号而不是姓名";
            return false;
        }

        if (normalized.All(ch => char.IsPunctuation(ch) || char.IsSymbol(ch)))
        {
            reason = "内容全是符号";
            return false;
        }

        return true;
    }

    public static bool IsValidClassName(string normalized, out string? reason)
    {
        reason = null;
        if (normalized.Length == 0)
        {
            reason = "班级名称不能为空";
            return false;
        }

        if (normalized.Length > MaxClassNameLength)
        {
            reason = $"班级名称不能超过 {MaxClassNameLength} 个字符";
            return false;
        }

        return true;
    }
}
