using System.IO;
using ClassRollCall.Core;

namespace ClassRollCall.App;

/// <summary>
/// 数据目录的兜底选择。
///
/// 排障背景：学校机房常见两种情况会让程序无法启动 ——
///   · %LOCALAPPDATA% 被组策略重定向到不可写的位置；
///   · 用户目录配额或权限受限，无法创建子目录。
/// 以前 AppPaths 直接 Directory.CreateDirectory，失败就抛异常，
/// 整个启动流程中断，用户看到"双击没反应"。
///
/// 现在的策略：优先用标准位置；写不进去就依次退到 EXE 同目录、公共文档、临时目录，
/// 并且把最终选择记进日志，方便排查。
/// </summary>
internal static class DataDirectoryResolver
{
    /// <summary>
    /// 解析并准备数据目录。成功返回 true，out 参数为最终使用的目录。
    /// </summary>
    public static bool TryResolve(out string dataDirectory, out string? error)
    {
        error = null;

        foreach (var (root, folderName) in Candidates())
        {
            try
            {
                // 标准位置沿用既有的 "ClassRollCall" 目录名，保证升级后老数据仍被找到；
                // 备用位置用 "ClassRollCallData"，避免和标准位置混淆。
                var dataDir = Path.Combine(root, folderName);
                var logDir = Path.Combine(dataDir, "logs");

                // 标准位置：如果目录已经存在（老用户），只要确实可写就直接用，不再做额外校验以外的改动。
                Directory.CreateDirectory(dataDir);
                Directory.CreateDirectory(logDir);

                // 真正写一个文件确认可写，避免"目录能建但文件写不进"的情况。
                var probe = Path.Combine(logDir, ".write-test");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);

                dataDirectory = dataDir;
                return true;
            }
            catch (Exception ex)
            {
                error ??= $"{root}: {ex.Message}";
            }
        }

        dataDirectory = string.Empty;
        return false;
    }

    private static IEnumerable<(string Root, string FolderName)> Candidates()
    {
        // 1) 标准位置 %LOCALAPPDATA%\ClassRollCall —— 与旧版本完全一致，优先保证存量数据可读
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(localAppData))
        {
            yield return (localAppData, AppPaths.FolderName);
        }

        // 2) EXE 所在目录（老师常放桌面或 U 盘）
        var exeDir = Path.GetDirectoryName(Environment.ProcessPath ?? string.Empty);
        if (!string.IsNullOrWhiteSpace(exeDir))
        {
            yield return (exeDir, "ClassRollCallData");
        }

        // 3) 公共文档
        var commonDocuments = Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments);
        if (!string.IsNullOrWhiteSpace(commonDocuments))
        {
            yield return (commonDocuments, "ClassRollCallData");
        }

        // 4) 用户文档
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (!string.IsNullOrWhiteSpace(documents))
        {
            yield return (documents, "ClassRollCallData");
        }

        // 5) 临时目录（最容易失败，放最后）
        var temp = Path.GetTempPath();
        if (!string.IsNullOrWhiteSpace(temp))
        {
            yield return (temp, "ClassRollCallData");
        }
    }
}
