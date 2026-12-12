using System.Collections.Generic;
using System.IO;
using System.Text;
using ClassRollCall.Core;

namespace ClassRollCall.App.Services;

/// <summary>
/// 启动时的数据准备。
///
/// 三种数据来源，按优先级：
/// 1. 内嵌默认名单（assets\SeedRoster.txt，打包时替换文件即可）：首次运行直接建立班级并导入名单；
/// 2. 内置的 48 人示例名单（没有任何内嵌名单文件时）；
/// 3. 用户已有数据：一律不覆盖。
///
/// SeedRoster.txt 格式（UTF-8，纯文本，每行一条）：
///   @class 班级名      —— 开始一个班级
///   姓名               —— 加入当前班级（允许重名，内部各自独立 ID）
///   # 注释             —— 以 # 开头的行被忽略
/// 若文件中没有 @class 行，则全部姓名归入"示例班级"。
/// </summary>
internal static class SeedData
{
    private const string RosterResourceName = "ClassRollCall.App.assets.SeedRoster.txt";

    /// <summary>兜底：资源名取不到时按后缀查找，避免因重命名/移动文件导致读不到名单。</summary>
    private static Stream? OpenRosterStream()
    {
        var assembly = typeof(SeedData).Assembly;
        var stream = assembly.GetManifestResourceStream(RosterResourceName);
        if (stream is not null)
        {
            return stream;
        }

        foreach (var name in assembly.GetManifestResourceNames())
        {
            if (name.EndsWith("SeedRoster.txt", StringComparison.OrdinalIgnoreCase))
            {
                return assembly.GetManifestResourceStream(name);
            }
        }

        return null;
    }

    private static readonly string[] DemoNames =
    {
        "王思远", "李佳怡", "张浩然", "刘雨桐", "陈子涵", "杨嘉懿",
        "黄泽宇", "赵若曦", "周立诚", "吴欣怡", "徐皓轩", "孙婉清",
        "马天佑", "朱依诺", "胡明哲", "郭亦菲", "何嘉树", "林梓萱",
        "罗俊豪", "高梦瑶", "郑博文", "梁书瑶", "宋宇航", "唐语彤",
        "许晨阳", "冯雨萱", "邓子墨", "曾令仪", "彭思齐", "苏念安",
        "蒋文昊", "蔡雨欣", "贾博岩", "丁佩瑶", "魏子安", "薛佳琪",
        "叶承泽", "范书宁", "余明远", "卢星辰", "钟景行", "汪语嫣",
        "田睿泽", "任静好", "石一鸣", "秦子梵", "孟令辉", "段清越",
    };

    public static void EnsureDemoData(AppHost host)
    {
        // 关键设计：用"名单指纹"判断，而不是一个全局的 DemoDataSeeded 开关。
        //
        // 背景（曾经的真 bug）：同一台电脑上先跑过 9 班专用包、再跑 11 班专用包时，
        // 全局开关已经置位，导致 11 班的包根本不导入自己的名单，用户点开看到的还是 9 班。
        // 现在改为记住"已经导入过哪一份名单"（按内容算指纹），
        // 换一个 EXE（不同名单）就会正常导入它自己的那一份，而同一份名单永不重复导入。
        var roster = TryReadEmbeddedRoster();
        var fingerprint = roster is null ? "(无内嵌名单)" : ComputeFingerprint(roster);

        var alreadyImported = host.Settings.ImportedRosterFingerprints.Contains(fingerprint);

        if (roster is null)
        {
            // 没有内嵌名单的通用构建：维持原行为，仅首次运行补一个示例班级。
            if (host.Settings.DemoDataSeeded)
            {
                return;
            }

            var classId = host.Classes.EnsureAtLeastOneClass("示例班级");
            if (host.Classes.GetAll().Count == 1 && host.Students.Count(classId) == 0)
            {
                host.Students.AddMany(classId, DemoNames);
                AppLog.Info($"已写入示例名单 {DemoNames.Length} 人（班级：示例班级）。");
            }

            host.Settings.DemoDataSeeded = true;
            host.SaveSettings();
            return;
        }

        if (roster.Classes.Count == 0)
        {
            return;
        }

        // 保证包内声明的班级一定存在；若本机还没有该班级，就把它设为当前班级，
        // 这样用户双击专用包后打开面板看到的一定是这个包对应的班。
        var declaredClass = roster.Classes[0].ClassName;
        var existing = host.Classes.GetAll()
            .FirstOrDefault(c => string.Equals(c.Name, declaredClass, StringComparison.OrdinalIgnoreCase));

        if (alreadyImported && existing is not null)
        {
            // 这份名单以前导入过：不重复导入，但如果当前班级不是它，就切过去。
            if (host.Settings.CurrentClassId != existing.Id)
            {
                host.Settings.CurrentClassId = existing.Id;
                host.SaveSettings();
                AppLog.Info($"内嵌名单「{declaredClass}」已存在，已切换为当前班级。");
            }

            return;
        }

        ImportRoster(host, roster);

        host.Settings.ImportedRosterFingerprints.Add(fingerprint);
        host.Settings.DemoDataSeeded = true;

        // 把刚导入的班级设为当前班级（专用包的核心体验：打开就是自己班的名单）。
        var imported = host.Classes.GetAll()
            .FirstOrDefault(c => string.Equals(c.Name, declaredClass, StringComparison.OrdinalIgnoreCase));
        if (imported is not null)
        {
            host.Settings.CurrentClassId = imported.Id;
        }

        host.SaveSettings();
    }

    /// <summary>按班级名 + 全部姓名顺序算一个稳定指纹，用于识别"这是哪一份名单"。</summary>
    private static string ComputeFingerprint(RosterFile roster)
    {
        var builder = new StringBuilder();
        foreach (var (className, names) in roster.Classes)
        {
            builder.Append(className).Append(':').Append(string.Join("|", names)).Append(';');
        }

        using var sha = System.Security.Cryptography.SHA256.Create();
        var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(builder.ToString()));
        return Convert.ToHexString(hash).Substring(0, 16);
    }

    private sealed class RosterFile
    {
        public List<(string ClassName, List<string> Names)> Classes { get; } = new();
    }

    /// <summary>读取编译进 EXE 的内嵌名单；没有该资源时返回 null。</summary>
    private static RosterFile? TryReadEmbeddedRoster()
    {
        try
        {
            using var stream = OpenRosterStream();
            if (stream is null)
            {
                return null;
            }

            using var reader = new StreamReader(stream, Encoding.UTF8);
            return ParseRoster(reader.ReadToEnd());
        }
        catch (Exception ex)
        {
            AppLog.Warn("读取内嵌名单失败，改用内置示例名单：" + ex.Message);
            return null;
        }
    }

    private static RosterFile ParseRoster(string text)
    {
        var result = new RosterFile();
        List<string>? current = null;

        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.Trim('\r', ' ', '\t', '\uFEFF', '\u00A0', '\u3000');
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            if (line.StartsWith("@class", StringComparison.OrdinalIgnoreCase))
            {
                var className = NameRules.Normalize(line[6..]);
                if (className.Length == 0)
                {
                    continue;
                }

                current = new List<string>();
                result.Classes.Add((className, current));
                continue;
            }

            var name = NameRules.Normalize(line);
            if (!NameRules.IsValidName(name, out _))
            {
                continue;
            }

            if (current is null)
            {
                current = new List<string>();
                result.Classes.Add(("示例班级", current));
            }

            current.Add(name);
        }

        return result;
    }

    private static void ImportRoster(AppHost host, RosterFile roster)
    {
        var total = 0;
        foreach (var (className, names) in roster.Classes)
        {
            if (names.Count == 0)
            {
                continue;
            }

            long classId;
            var match = host.Classes.GetAll()
                .FirstOrDefault(c => string.Equals(c.Name, className, StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                classId = host.Classes.Create(className);
            }
            else
            {
                classId = match.Id;
                if (host.Students.Count(classId) > 0)
                {
                    // 已有同名班级且有名单：不覆盖，追加到新班级以免混淆。
                    classId = host.Classes.Create(className + " (导入)");
                }
            }

            var added = host.Students.AddMany(classId, names);
            total += added;
            AppLog.Info($"已从内嵌名单导入班级「{className}」{added} 人。");
        }

        AppLog.Info($"内嵌默认名单导入完成，共 {total} 人。");
    }
}
