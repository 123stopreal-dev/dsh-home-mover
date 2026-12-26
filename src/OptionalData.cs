using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace DshMover
{
    public sealed class OptionalDataItem
    {
        public string Id;
        public string Title;
        public string Description;
        public string SourcePath;
        public string DestinationFolder;
        public string Kind;
        public bool Exists;
        public bool IsLinked;
        public bool IsCore;
        public long Bytes;
        public int Files;
        public string Error;
    }

    public sealed class ExtraMoveRecord
    {
        public string Id;
        public string Title;
        public string Source;
        public string Destination;
        public string Backup;
        public DateTime MovedAtUtc;
    }

    public sealed class ExtraPlan
    {
        public bool Ok;
        public string Error;
        public string BasePath;
        public long RequiredBytes;
        public long FreeBytes;
        public bool HasFreeSpaceInfo;
    }

    public sealed class ExtraMoveResult
    {
        public bool Success;
        public string Error;
        public List<ExtraMoveRecord> Moved = new List<ExtraMoveRecord>();
    }

    public static class OptionalData
    {
        public static List<OptionalDataItem> DetectItems()
        {
            List<OptionalDataItem> items = new List<OptionalDataItem>();

            string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (string.IsNullOrWhiteSpace(documents))
            {
                documents = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents");
            }
            string workspace = Path.Combine(documents, "deepseek-harness", "default-workspace");
            items.Add(CreateItem(
                "workspace",
                "默认工作区",
                "默认项目目录。通过目录联接移动后，DSH 仍从原路径打开。",
                workspace,
                "default-workspace",
                "workspace"));

            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            items.Add(CreateItem(
                "electron",
                "桌面端用户数据（Electron）",
                "窗口状态、本地存储、缓存和插件操作记录。",
                Path.Combine(roaming, "@deepseek-ai", "dsh-desktop"),
                "dsh-desktop",
                "electron"));

            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            items.Add(CreateItem(
                "updater",
                "更新缓存",
                "已下载的安装包缓存，可由 DSH 重新下载。",
                Path.Combine(local, "@deepseek-aidsh-desktop-updater"),
                "dsh-desktop-updater",
                "updater"));

            items.Add(CreateItem(
                "agents",
                "共享 Agent 配置（~/.agents 或 DSH_AGENTS_HOME）",
                "全局 AGENTS.md 和 skills，也会被其他 agent 工具读取。",
                GetAgentsHome(),
                "agents",
                "agents"));

            foreach (OptionalDataItem item in items)
            {
                ScanItem(item);
            }
            return items;
        }

        private static OptionalDataItem CreateItem(
            string id,
            string title,
            string description,
            string source,
            string destinationFolder,
            string kind)
        {
            OptionalDataItem item = new OptionalDataItem();
            item.Id = id;
            item.Title = title;
            item.Description = description;
            item.SourcePath = SafeNormalize(source);
            item.DestinationFolder = destinationFolder;
            item.Kind = kind;
            return item;
        }

        private static string SafeNormalize(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return null;
            }
            try
            {
                return DshEnvironment.NormalizePath(path);
            }
            catch
            {
                return path.Trim();
            }
        }

        private static string GetAgentsHome()
        {
            string value = Environment.GetEnvironmentVariable("DSH_AGENTS_HOME");
            if (string.IsNullOrWhiteSpace(value))
            {
                value = Environment.GetEnvironmentVariable("DSH_AGENTS_HOME", EnvironmentVariableTarget.User);
            }
            if (string.IsNullOrWhiteSpace(value))
            {
                value = Environment.GetEnvironmentVariable("DSH_AGENTS_HOME", EnvironmentVariableTarget.Machine);
            }
            if (string.IsNullOrWhiteSpace(value))
            {
                string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (string.IsNullOrWhiteSpace(profile))
                {
                    return null;
                }
                value = Path.Combine(profile, ".agents");
            }
            try
            {
                return Environment.ExpandEnvironmentVariables(value.Trim());
            }
            catch
            {
                return value.Trim();
            }
        }

        private static void ScanItem(OptionalDataItem item)
        {
            if (string.IsNullOrWhiteSpace(item.SourcePath))
            {
                item.Exists = false;
                item.Error = "无法确定路径";
                return;
            }
            try
            {
                item.Exists = Directory.Exists(item.SourcePath);
                if (!item.Exists)
                {
                    return;
                }
                item.IsLinked = LongPathUtil.IsReparsePoint(item.SourcePath);
                if (item.IsLinked)
                {
                    return;
                }
                DirectoryStats stats = LongPathUtil.ScanDirectory(item.SourcePath);
                item.Bytes = stats.Bytes;
                item.Files = stats.Files;
                if (stats.Error != null)
                {
                    item.Error = stats.Error;
                }
                else if (stats.ReparsePoints > 0)
                {
                    item.Error = "包含符号链接或目录联接，暂不支持移动。";
                }
            }
            catch (Exception ex)
            {
                item.Error = ex.Message;
            }
        }

        public static string GetDefaultBase(string currentDshHome)
        {
            try
            {
                string home = DshEnvironment.NormalizePath(currentDshHome);
                string root = Path.GetPathRoot(home);
                if (!string.IsNullOrEmpty(root) &&
                    !root.StartsWith("C:", StringComparison.OrdinalIgnoreCase) &&
                    Directory.Exists(root))
                {
                    return Path.Combine(root, "DSH-Extras");
                }
            }
            catch
            {
            }

            string[] candidates = new string[] { @"E:\", @"D:\", @"F:\" };
            for (int i = 0; i < candidates.Length; i++)
            {
                if (Directory.Exists(candidates[i]))
                {
                    return Path.Combine(candidates[i], "DSH-Extras");
                }
            }

            try
            {
                string home = DshEnvironment.NormalizePath(currentDshHome);
                if (!string.IsNullOrEmpty(home))
                {
                    string parent = Path.GetDirectoryName(home.TrimEnd('\\'));
                    if (!string.IsNullOrEmpty(parent))
                    {
                        return Path.Combine(parent, "DSH-Extras");
                    }
                }
            }
            catch
            {
            }

            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(profile, "DSH-Extras");
        }

        public static bool CreateJunction(string link, string target, out string error)
        {
            error = null;
            try
            {
                if (Directory.Exists(link) || File.Exists(link))
                {
                    error = "原位置已经存在，无法创建目录联接：" + link;
                    return false;
                }
                string systemDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System);
                string cmd = string.IsNullOrEmpty(systemDirectory)
                    ? "cmd.exe"
                    : Path.Combine(systemDirectory, "cmd.exe");
                ProcessStartInfo startInfo = new ProcessStartInfo();
                startInfo.FileName = cmd;
                startInfo.Arguments = "/d /c mklink /J \"" + link + "\" \"" + target + "\"";
                startInfo.UseShellExecute = false;
                startInfo.CreateNoWindow = true;
                startInfo.RedirectStandardOutput = true;
                startInfo.RedirectStandardError = true;
                string output;
                string errorOutput;
                int exitCode;
                using (Process process = new Process())
                {
                    process.StartInfo = startInfo;
                    process.Start();
                    output = process.StandardOutput.ReadToEnd();
                    errorOutput = process.StandardError.ReadToEnd();
                    process.WaitForExit();
                    exitCode = process.ExitCode;
                }
                if (exitCode != 0 || !LongPathUtil.IsReparsePoint(link))
                {
                    string detail = (output + " " + errorOutput).Trim();
                    error = "创建目录联接失败：" + detail;
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = "创建目录联接失败：" + ex.Message;
                return false;
            }
        }

        public static bool RemoveJunction(string link, out string error)
        {
            error = null;
            try
            {
                if (!LongPathUtil.IsReparsePoint(link))
                {
                    error = "原位置不是目录联接：" + link;
                    return false;
                }
                Directory.Delete(link, false);
                return true;
            }
            catch (Exception ex)
            {
                error = "移除目录联接失败：" + ex.Message;
                return false;
            }
        }
    }

    public static class ExtraStateStore
    {
        private static string FilePath
        {
            get
            {
                return Path.Combine(MoverStorage.DataDirectory, "extras.ini");
            }
        }

        public static List<ExtraMoveRecord> Load()
        {
            List<ExtraMoveRecord> records = new List<ExtraMoveRecord>();
            try
            {
                if (!File.Exists(FilePath))
                {
                    return records;
                }
                ExtraMoveRecord current = null;
                foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    if (line.StartsWith("[", StringComparison.Ordinal))
                    {
                        if (current != null && !string.IsNullOrEmpty(current.Id))
                        {
                            records.Add(current);
                        }
                        current = new ExtraMoveRecord();
                        continue;
                    }
                    if (current == null)
                    {
                        continue;
                    }
                    int separator = line.IndexOf('=');
                    if (separator <= 0)
                    {
                        continue;
                    }
                    string key = line.Substring(0, separator).Trim();
                    string value = line.Substring(separator + 1);
                    if (key.Equals("Id", StringComparison.OrdinalIgnoreCase))
                    {
                        current.Id = value;
                    }
                    else if (key.Equals("Title", StringComparison.OrdinalIgnoreCase))
                    {
                        current.Title = value;
                    }
                    else if (key.Equals("Source", StringComparison.OrdinalIgnoreCase))
                    {
                        current.Source = value;
                    }
                    else if (key.Equals("Destination", StringComparison.OrdinalIgnoreCase))
                    {
                        current.Destination = value;
                    }
                    else if (key.Equals("Backup", StringComparison.OrdinalIgnoreCase))
                    {
                        current.Backup = value;
                    }
                    else if (key.Equals("MovedAtUtc", StringComparison.OrdinalIgnoreCase))
                    {
                        DateTime moved;
                        if (DateTime.TryParseExact(
                            value.Trim(),
                            "o",
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.RoundtripKind,
                            out moved))
                        {
                            current.MovedAtUtc = moved;
                        }
                    }
                }
                if (current != null && !string.IsNullOrEmpty(current.Id))
                {
                    records.Add(current);
                }
            }
            catch
            {
                return new List<ExtraMoveRecord>();
            }
            return records;
        }

        public static void Save(List<ExtraMoveRecord> records)
        {
            string path = FilePath;
            string directory = Path.GetDirectoryName(path);
            Directory.CreateDirectory(directory);
            StringBuilder builder = new StringBuilder();
            if (records != null)
            {
                foreach (ExtraMoveRecord record in records)
                {
                    builder.AppendLine("[move]");
                    builder.AppendLine("Id=" + (record.Id ?? ""));
                    builder.AppendLine("Title=" + (record.Title ?? ""));
                    builder.AppendLine("Source=" + (record.Source ?? ""));
                    builder.AppendLine("Destination=" + (record.Destination ?? ""));
                    builder.AppendLine("Backup=" + (record.Backup ?? ""));
                    builder.AppendLine("MovedAtUtc=" + record.MovedAtUtc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture));
                }
            }
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, builder.ToString(), new UTF8Encoding(false));
            if (File.Exists(path))
            {
                File.Copy(temporary, path, true);
                File.Delete(temporary);
            }
            else
            {
                File.Move(temporary, path);
            }
        }

        public static void AddOrUpdate(ExtraMoveRecord record)
        {
            List<ExtraMoveRecord> records = Load();
            records.RemoveAll(delegate(ExtraMoveRecord existing)
            {
                return existing.Id != null && string.Equals(existing.Id, record.Id, StringComparison.OrdinalIgnoreCase);
            });
            records.Add(record);
            Save(records);
        }

        public static List<ExtraMoveRecord> WithExistingBackups()
        {
            List<ExtraMoveRecord> result = new List<ExtraMoveRecord>();
            List<ExtraMoveRecord> records = Load();
            foreach (ExtraMoveRecord record in records)
            {
                if (!string.IsNullOrEmpty(record.Backup) && Directory.Exists(record.Backup))
                {
                    result.Add(record);
                }
            }
            return result;
        }
    }

    public static class ExtraMigrator
    {
        public static ExtraPlan BuildPlan(string basePath, IList<OptionalDataItem> selected)
        {
            ExtraPlan plan = new ExtraPlan();
            if (selected == null || selected.Count == 0)
            {
                plan.Error = "没有选中附加数据。";
                return plan;
            }
            string normalizedBase;
            try
            {
                normalizedBase = DshEnvironment.NormalizePath(basePath);
            }
            catch (Exception ex)
            {
                plan.Error = "附加数据根目录无效：" + ex.Message;
                return plan;
            }
            if (string.IsNullOrEmpty(normalizedBase))
            {
                plan.Error = "请选择附加数据根目录。";
                return plan;
            }
            if (LongPathUtil.IsRootPath(normalizedBase))
            {
                plan.Error = "附加数据根目录不能是磁盘根目录。";
                return plan;
            }
            if (File.Exists(normalizedBase))
            {
                plan.Error = "附加数据根目录的路径是一个文件，不是目录。";
                return plan;
            }
            string baseRoot = Path.GetPathRoot(normalizedBase);
            if (string.IsNullOrEmpty(baseRoot) || !Directory.Exists(baseRoot))
            {
                plan.Error = "附加数据根目录所在的磁盘不可用：" + baseRoot;
                return plan;
            }
            plan.BasePath = normalizedBase;

            for (int i = 0; i < selected.Count; i++)
            {
                OptionalDataItem item = selected[i];
                if (item == null)
                {
                    plan.Error = "选择项无效。";
                    return plan;
                }
                if (!item.Exists)
                {
                    plan.Error = "未找到要移动的数据：" + item.Title;
                    return plan;
                }
                if (item.IsLinked || LongPathUtil.IsReparsePoint(item.SourcePath))
                {
                    plan.Error = "原位置已经是目录联接，不能重复移动：" + item.Title;
                    return plan;
                }
                if (item.Error != null)
                {
                    plan.Error = item.Title + "：" + item.Error;
                    return plan;
                }
                if (string.IsNullOrEmpty(item.DestinationFolder) ||
                    item.DestinationFolder.IndexOf('\\') >= 0 ||
                    item.DestinationFolder.IndexOf('/') >= 0)
                {
                    plan.Error = "附加数据的目标名称无效：" + item.Title;
                    return plan;
                }
                if (DshEnvironment.IsSameOrSubPath(normalizedBase, item.SourcePath))
                {
                    plan.Error = "附加数据根目录不能位于来源目录内部：" + item.Title;
                    return plan;
                }
                string destination = Path.Combine(normalizedBase, item.DestinationFolder);
                if (DshEnvironment.IsSameOrSubPath(destination, item.SourcePath) ||
                    DshEnvironment.IsSameOrSubPath(item.SourcePath, destination))
                {
                    plan.Error = "附加数据的来源和目标不能互相包含：" + item.Title;
                    return plan;
                }
                if (LongPathUtil.IsReparsePoint(destination))
                {
                    plan.Error = "目标位置是符号链接或目录联接：" + destination;
                    return plan;
                }
                if (File.Exists(destination))
                {
                    plan.Error = "目标路径是一个文件：" + destination;
                    return plan;
                }
                if (Directory.Exists(destination))
                {
                    string[] entries;
                    try
                    {
                        entries = Directory.GetFileSystemEntries(destination);
                    }
                    catch (Exception ex)
                    {
                        plan.Error = "无法读取目标位置：" + ex.Message;
                        return plan;
                    }
                    if (entries.Length > 0)
                    {
                        plan.Error = "目标位置已存在且非空：" + destination;
                        return plan;
                    }
                }
                string backup = GetBackupPath(item.SourcePath);
                if (Directory.Exists(backup) || File.Exists(backup))
                {
                    plan.Error = "备份路径已经存在，请先处理：" + backup;
                    return plan;
                }

                plan.RequiredBytes += item.Bytes + ((long)item.Files * 8192L);
            }

            for (int i = 0; i < selected.Count; i++)
            {
                for (int j = i + 1; j < selected.Count; j++)
                {
                    if (DshEnvironment.IsSameOrSubPath(selected[i].SourcePath, selected[j].SourcePath) ||
                        DshEnvironment.IsSameOrSubPath(selected[j].SourcePath, selected[i].SourcePath))
                    {
                        plan.Error = "选中的附加数据之间存在包含关系，不能同时移动。";
                        return plan;
                    }
                }
            }

            plan.RequiredBytes += 64L * 1024L * 1024L;
            try
            {
                plan.FreeBytes = DshEnvironment.GetAvailableFreeSpace(normalizedBase);
                plan.HasFreeSpaceInfo = true;
            }
            catch
            {
                plan.HasFreeSpaceInfo = false;
            }
            if (plan.HasFreeSpaceInfo && plan.FreeBytes < plan.RequiredBytes)
            {
                plan.Error = "附加数据目标盘剩余空间不足。需要约 " + FormatUtil.Bytes(plan.RequiredBytes) +
                    "，当前可用 " + FormatUtil.Bytes(plan.FreeBytes) + "。";
                return plan;
            }

            plan.Ok = true;
            return plan;
        }

        private static string GetBackupPath(string source)
        {
            return DshEnvironment.NormalizePath(source) + ".dsh-mover-old";
        }

        public static ExtraMoveResult MoveAll(string basePath, IList<OptionalDataItem> selected, Action<string> log)
        {
            return MoveAll(basePath, selected, true, log);
        }

        public static ExtraMoveResult MoveAll(string basePath, IList<OptionalDataItem> selected, bool checkRunning, Action<string> log)
        {
            ExtraMoveResult result = new ExtraMoveResult();
            ExtraPlan plan = BuildPlan(basePath, selected);
            if (!plan.Ok)
            {
                result.Error = plan.Error;
                return result;
            }

            try
            {
                if (checkRunning && DshProcesses.ListRunning().Count > 0)
                {
                    result.Error = "检测到 DeepSeek Harness 正在运行。请完全退出 DSH 后再移动附加数据。";
                    return result;
                }
                Directory.CreateDirectory(plan.BasePath);
                for (int i = 0; i < selected.Count; i++)
                {
                    OptionalDataItem item = selected[i];
                    string destination = Path.Combine(plan.BasePath, item.DestinationFolder);
                    string backup = GetBackupPath(item.SourcePath);
                    log("开始移动附加数据：" + item.Title);

                    if (Directory.Exists(destination) && Directory.GetFileSystemEntries(destination).Length > 0)
                    {
                        result.Error = "目标位置在检查后已变为非空：" + destination;
                        return result;
                    }

                    string error;
                    if (!DataMigrator.CopyAndVerify(item.SourcePath, destination, log, out error))
                    {
                        result.Error = item.Title + "：" + error;
                        TryDeleteCopy(destination, log);
                        return result;
                    }

                    if (checkRunning && DshProcesses.ListRunning().Count > 0)
                    {
                        result.Error = item.Title + "：检测到 DSH 在复制期间启动。未修改原位置，请退出 DSH 后重试。";
                        TryDeleteCopy(destination, log);
                        return result;
                    }

                    try
                    {
                        Directory.Move(item.SourcePath, backup);
                    }
                    catch (Exception ex)
                    {
                        result.Error = item.Title + "：无法把原目录改名为备份：" + ex.Message;
                        TryDeleteCopy(destination, log);
                        return result;
                    }

                    if (!OptionalData.CreateJunction(item.SourcePath, destination, out error))
                    {
                        bool restored = TryRestoreBackup(backup, item.SourcePath, log);
                        if (restored)
                        {
                            TryDeleteCopy(destination, log);
                        }
                        else
                        {
                            log(item.Title + "：创建目录联接失败，且未能自动恢复原目录。备份保留在：" + backup + "；已复制的数据保留在：" + destination);
                        }
                        result.Error = item.Title + "：" + error;
                        return result;
                    }

                    ExtraMoveRecord record = new ExtraMoveRecord();
                    record.Id = item.Id;
                    record.Title = item.Title;
                    record.Source = item.SourcePath;
                    record.Destination = destination;
                    record.Backup = backup;
                    record.MovedAtUtc = DateTime.UtcNow;
                    try
                    {
                        ExtraStateStore.AddOrUpdate(record);
                    }
                    catch (Exception ex)
                    {
                        string rollbackError;
                        bool rolledBack = RollbackMove(record, out rollbackError);
                        if (rolledBack)
                        {
                            TryDeleteCopy(destination, log);
                        }
                        else
                        {
                            log(item.Title + "：写入备份记录失败，回滚也未完成：" + rollbackError);
                        }
                        result.Error = item.Title + "：无法保存移动记录：" + ex.Message;
                        return result;
                    }

                    result.Moved.Add(record);
                    log("已移动 " + item.Title + "：原位置已创建目录联接，旧数据备份在 " + backup + "。");
                }
                result.Success = true;
                return result;
            }
            catch (Exception ex)
            {
                result.Error = "移动附加数据时发生异常：" + ex.Message;
                return result;
            }
        }

        public static int CleanBackups(Action<string> log, out string error)
        {
            error = null;
            int cleaned = 0;
            List<string> errors = new List<string>();
            List<ExtraMoveRecord> records = ExtraStateStore.Load();
            List<ExtraMoveRecord> remaining = new List<ExtraMoveRecord>();
            foreach (ExtraMoveRecord record in records)
            {
                if (string.IsNullOrEmpty(record.Backup) || !Directory.Exists(record.Backup))
                {
                    continue;
                }
                string deleteError;
                if (LongPathUtil.DeleteDirectory(record.Backup, out deleteError))
                {
                    cleaned++;
                    log("已删除旧备份：" + record.Backup);
                }
                else
                {
                    remaining.Add(record);
                    errors.Add((record.Title ?? record.Id ?? "未知项") + "：" + deleteError);
                    log("删除旧备份失败：" + record.Backup + "（" + deleteError + "）");
                }
            }
            try
            {
                ExtraStateStore.Save(remaining);
            }
            catch (Exception ex)
            {
                errors.Add("无法更新备份记录：" + ex.Message);
            }
            if (errors.Count > 0)
            {
                error = string.Join("；", errors.ToArray());
            }
            return cleaned;
        }

        private static void TryDeleteCopy(string destination, Action<string> log)
        {
            if (!Directory.Exists(destination))
            {
                return;
            }
            string error;
            if (!LongPathUtil.DeleteDirectory(destination, out error))
            {
                log("清理未完成的目标副本失败：" + destination + "（" + error + "）");
            }
        }

        private static bool TryRestoreBackup(string backup, string source, Action<string> log)
        {
            try
            {
                if (Directory.Exists(source) || File.Exists(source))
                {
                    return false;
                }
                Directory.Move(backup, source);
                return true;
            }
            catch (Exception ex)
            {
                log("恢复原目录失败：" + ex.Message);
                return false;
            }
        }

        private static bool RollbackMove(ExtraMoveRecord record, out string error)
        {
            error = null;
            try
            {
                if (LongPathUtil.IsReparsePoint(record.Source))
                {
                    string removeError;
                    if (!OptionalData.RemoveJunction(record.Source, out removeError))
                    {
                        error = removeError;
                        return false;
                    }
                }
                if (Directory.Exists(record.Source) || File.Exists(record.Source))
                {
                    error = "原位置已被其他内容占用。";
                    return false;
                }
                Directory.Move(record.Backup, record.Source);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}
