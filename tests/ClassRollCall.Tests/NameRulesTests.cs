using ClassRollCall.Core;

namespace ClassRollCall.Tests;

public class NameRulesTests
{
    [Theory]
    [InlineData("  张三  ", "张三")]
    [InlineData("\t李四\t", "李四")]
    [InlineData("\r\n王五\r\n", "王五")]
    [InlineData("\u3000赵六\u3000", "赵六")] // ideographic (full-width) space
    [InlineData("\u00A0钱七\u00A0", "钱七")] // no-break space
    [InlineData("   \u3000 孙八 \u3000 ", "孙八")]
    public void Normalize_TrimsAsciiAndIdeographicSpaces(string raw, string expected)
    {
        Assert.Equal(expected, NameRules.Normalize(raw));
    }

    [Theory]
    [InlineData("\"张三\"", "张三")]
    [InlineData("'李四'", "李四")]
    [InlineData("“王五”", "王五")]
    [InlineData("‘赵六’", "赵六")]
    [InlineData("\" “钱七” '", "钱七")]
    public void Normalize_StripsSurroundingQuotes(string raw, string expected)
    {
        Assert.Equal(expected, NameRules.Normalize(raw));
    }

    [Theory]
    [InlineData("\u200B张三", "张三")] // zero-width space
    [InlineData("张\u200B三", "张三")]
    [InlineData("张三\u200C", "张三")] // zero-width non-joiner
    [InlineData("张三\u200D", "张三")] // zero-width joiner
    [InlineData("\uFEFF张三", "张三")] // BOM
    [InlineData("\u200B\uFEFF\u200C\u200D", "")]
    public void Normalize_StripsZeroWidthCharacters(string raw, string expected)
    {
        Assert.Equal(expected, NameRules.Normalize(raw));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\u3000\u3000")]
    [InlineData("\t\r\n")]
    [InlineData("\"\"")]
    [InlineData("\" \"")]
    public void Normalize_BlankInput_ReturnsEmpty(string? raw)
    {
        Assert.Equal(string.Empty, NameRules.Normalize(raw));
    }

    [Fact]
    public void Normalize_KeepsInteriorCharactersOfChineseNames()
    {
        Assert.Equal("欧阳修", NameRules.Normalize(" 欧阳修 "));
        Assert.Equal("阿·不都拉", NameRules.Normalize("阿·不都拉"));
        Assert.Equal("张三丰", NameRules.Normalize("张\u200B三丰"));
        // 姓名内部字符原样保留（含连续空格、制表符），只裁剪首尾空白。
        Assert.Equal("Smith   John", NameRules.Normalize(" Smith   John "));
        Assert.Equal("张\t三", NameRules.Normalize("张\t三"));
        Assert.Equal("张\u3000三", NameRules.Normalize("\u3000张\u3000三\u3000"));
    }

    [Fact]
    public void IsValidName_RejectsEmpty()
    {
        Assert.False(NameRules.IsValidName(string.Empty, out var reason));
        Assert.False(string.IsNullOrWhiteSpace(reason));
    }

    [Fact]
    public void IsValidName_RejectsWhitespaceOnlyAfterNormalize()
    {
        var normalized = NameRules.Normalize(" \u3000\t ");

        Assert.False(NameRules.IsValidName(normalized, out var reason));
        Assert.Equal("姓名为空", reason);
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("0")]
    [InlineData("20240101")]
    [InlineData("１２３４５")] // full-width digits are also char.IsDigit
    public void IsValidName_RejectsAllDigitStrings(string normalized)
    {
        Assert.False(NameRules.IsValidName(normalized, out var reason));
        Assert.False(string.IsNullOrWhiteSpace(reason));
    }

    [Theory]
    [InlineData("张三")]
    [InlineData("欧阳修")]
    [InlineData("阿·不都拉")]
    [InlineData("李 四")]
    [InlineData("王五2")]
    [InlineData("张3")]
    [InlineData("Smith")]
    [InlineData("张三丰123")]
    public void IsValidName_AcceptsNormalNames(string normalized)
    {
        Assert.True(NameRules.IsValidName(normalized, out var reason), $"Should be valid: {normalized}");
        Assert.Null(reason);
    }

    [Fact]
    public void IsValidName_AcceptsDuplicateNames_NoDedupeLogic()
    {
        // Duplicate names are a legitimate case (same-name students in one class).
        Assert.True(NameRules.IsValidName("张三", out _));
        Assert.True(NameRules.IsValidName("张三", out _));
        Assert.True(NameRules.IsValidName(NameRules.Normalize(" 张三 "), out _));
    }

    [Fact]
    public void IsValidName_LengthBoundary()
    {
        var atLimit = new string('张', NameRules.MaxNameLength);
        var overLimit = new string('张', NameRules.MaxNameLength + 1);

        Assert.True(NameRules.IsValidName(atLimit, out _));
        Assert.False(NameRules.IsValidName(overLimit, out var reason));
        Assert.False(string.IsNullOrWhiteSpace(reason));
    }

    [Theory]
    [InlineData("!!!")]
    [InlineData("·")]
    [InlineData("...")]
    public void IsValidName_RejectsPunctuationOnly(string normalized)
    {
        Assert.False(NameRules.IsValidName(normalized, out _));
    }

    [Fact]
    public void IsValidClassName_RejectsEmptyAndTooLong()
    {
        Assert.False(NameRules.IsValidClassName(string.Empty, out var reason));
        Assert.False(string.IsNullOrWhiteSpace(reason));

        Assert.True(NameRules.IsValidClassName("高二14班", out _));

        var tooLong = new string('班', NameRules.MaxClassNameLength + 1);
        Assert.False(NameRules.IsValidClassName(tooLong, out _));
    }
}
