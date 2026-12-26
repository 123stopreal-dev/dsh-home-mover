using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace DshMover
{
    /// <summary>
    /// One directory relocation task: copy the source to DestinationPath, verify,
    /// rename the source to a *.dsh-mover-old backup, and leave a directory
    /// junction at the original path so existing absolute references keep working.
    /// </summary>
    public sealed class RelocItem
    {
        public string Id;
        public string Title;
        public string SourcePath;
        public string DestinationPath;
        public long Bytes;
        public int Files;
    }

    public sealed class RelocPlan
    {
        public bool Ok;
        public string Error;
        public long RequiredBytes;
        public long FreeBytes;
        public bool HasFreeSpaceInfo;
    }

    /// <summary>
    /// Persistent record list for relocated directories. One store is used for
    /// whole-workspace moves and another for workspace slimming moves; both share
    /// the extra-data record shape.
    /// </summary>
    public sealed class RelocStateStore
    {
        private readonly string _fileName;

        public RelocStateStore(string fileName)
        {
            _fileName = fileName;
        }

        private string FilePath
        {
            get { return Path.Combine(MoverStorage.DataDirectory, _fileName); }
        }

        public List<ExtraMoveRecord> Load()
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
                    string trimmed = line.Trim();
                    if (trimmed.Length == 0)
                    {
                        continue;
                    }
                    if (trimmed.StartsWith("[", StringComparison.Ordinal))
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

        public void Save(List<ExtraMoveRecord> records)
        {
            Directory.CreateDirectory(MoverStorage.DataDirectory);
            StringBuilder builder = new StringBuilder();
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
            string path = FilePath;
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

        public void AddOrUpdate(ExtraMoveRecord record)
        {
            List<ExtraMoveRecord> records = Load();
            records.RemoveAll(delegate(ExtraMoveRecord existing)
            {
                return existing.Id != null && string.Equals(existing.Id, record.Id, StringComparison.OrdinalIgnoreCase);
            });
            records.Add(record);
            Save(records);
        }

        public void Remove(string id)
        {
            List<ExtraMoveRecord> records = Load();
            int removed = records.RemoveAll(delegate(ExtraMoveRecord existing)
            {
                return existing.Id != null && string.Equals(existing.Id, id, StringComparison.OrdinalIgnoreCase);
            });
            if (removed > 0)
            {
                Save(records);
            }
        }

        public List<ExtraMoveRecord> WithExistingBackups()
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

    public static class Relocator
    {
        public const string RootRecordPrefix = "wsroot:";
        public const string SlimRecordPrefix = "slim:";

        public static string GetBackupPath(string source)
        {
            return DshEnvironment.NormalizePath(source) + ".dsh-mover-old";
        }

        public static string GetDefaultBase(string dshHome, string leaf)
        {
            try
            {
                string home = DshEnvironment.NormalizePath(dshHome);
                string root = Path.GetPathRoot(home);
                if (!string.IsNullOrEmpty(root) &&
                    !root.StartsWith("C:", StringComparison.OrdinalIgnoreCase) &&
                    Directory.Exists(root))
                {
                    return Path.Combine(root, leaf);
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
                    return Path.Combine(candidates[i], leaf);
                }
            }

            try
            {
                string home = DshEnvironment.NormalizePath(dshHome);
                if (!string.IsNullOrEmpty(home))
                {
                    string parent = Path.GetDirectoryName(home.TrimEnd('\\'));
                    if (!string.IsNullOrEmpty(parent))
                    {
                        return Path.Combine(parent, leaf);
                    }
                }
            }
            catch
            {
            }

            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(profile, leaf);
        }

        public static RelocPlan BuildPlan(IList<RelocItem> items, IList<string> protectedPaths)
        {
            RelocPlan plan = new RelocPlan();
            if (items == null || items.Count == 0)
            {
                plan.Error = "没有要移动的目录。";
                return plan;
            }

            // Directories that must never be carried away together with their
            // parent: the running tool itself and the current working directory.
            List<string> selfProtections = new List<string>();
            try
            {
                selfProtections.Add(AppDomain.CurrentDomain.BaseDirectory);
            }
            catch
            {
            }
            try
            {
                selfProtections.Add(Environment.CurrentDirectory);
            }
            catch
            {
            }
            // Directories that must not be relocated in either direction:
            // moving a workspace that contains DSH_HOME (or lives inside it)
            // would interfere with the main DSH_HOME migration.
            List<string> protections = new List<string>();
            if (protectedPaths != null)
            {
                for (int i = 0; i < protectedPaths.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(protectedPaths[i]))
                    {
                        protections.Add(protectedPaths[i]);
                    }
                }
            }

            long requiredBytes = 0;
            List<string> destinationRoots = new List<string>();
            List<string> sources = new List<string>();

            for (int i = 0; i < items.Count; i++)
            {
                RelocItem item = items[i];
                if (item == null)
                {
                    plan.Error = "选择项无效。";
                    return plan;
                }
                string source;
                string destination;
                try
                {
                    source = DshEnvironment.NormalizePath(item.SourcePath);
                    destination = DshEnvironment.NormalizePath(item.DestinationPath);
                }
                catch (Exception ex)
                {
                    plan.Error = (item.Title ?? "目录") + " 的路径无效：" + ex.Message;
                    return plan;
                }
                if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(destination))
                {
                    plan.Error = (item.Title ?? "目录") + " 的路径无效。";
                    return plan;
                }
                item.SourcePath = source;
                item.DestinationPath = destination;

                if (!Directory.Exists(source))
                {
                    plan.Error = "未找到要移动的目录：" + source;
                    return plan;
                }
                if (LongPathUtil.IsReparsePoint(source))
                {
                    plan.Error = "来源已经是符号链接或目录联接，不能重复移动：" + source;
                    return plan;
                }
                for (int p = 0; p < selfProtections.Count; p++)
                {
                    string protection;
                    try
                    {
                        protection = DshEnvironment.NormalizePath(selfProtections[p]);
                    }
                    catch
                    {
                        continue;
                    }
                    if (string.IsNullOrEmpty(protection))
                    {
                        continue;
                    }
                    if (DshEnvironment.IsSameOrSubPath(protection, source))
                    {
                        plan.Error = "不能移动这个目录：它与本工具自身或 DSH 数据目录重叠。请先把工具移到该目录之外，或改用对应页面。\n\n" + source;
                        return plan;
                    }
                }
                for (int p = 0; p < protections.Count; p++)
                {
                    string protection;
                    try
                    {
                        protection = DshEnvironment.NormalizePath(protections[p]);
                    }
                    catch
                    {
                        continue;
                    }
                    if (string.IsNullOrEmpty(protection))
                    {
                        continue;
                    }
                    if (DshEnvironment.IsSameOrSubPath(protection, source) ||
                        DshEnvironment.IsSameOrSubPath(source, protection))
                    {
                        plan.Error = "不能移动这个目录：它与本工具自身或 DSH 数据目录重叠。请先把工具移到该目录之外，或改用对应页面。\n\n" + source;
                        return plan;
                    }
                }

                DirectoryStats stats = LongPathUtil.ScanDirectory(source);
                if (stats.Error != null)
                {
                    plan.Error = (item.Title ?? source) + "：" + stats.Error;
                    return plan;
                }
                if (stats.ReparsePoints > 0)
                {
                    plan.Error = (item.Title ?? source) + "：目录中包含符号链接或目录联接，暂不支持移动。";
                    return plan;
                }
                item.Bytes = stats.Bytes;
                item.Files = stats.Files;

                if (LongPathUtil.IsRootPath(destination))
                {
                    plan.Error = "目标位置不能是磁盘根目录：" + destination;
                    return plan;
                }
                string destinationRoot = Path.GetPathRoot(destination);
                if (string.IsNullOrEmpty(destinationRoot) || !Directory.Exists(destinationRoot))
                {
                    plan.Error = "目标位置所在的磁盘不可用：" + destinationRoot;
                    return plan;
                }
                if (DshEnvironment.IsSameOrSubPath(destination, source) ||
                    DshEnvironment.IsSameOrSubPath(source, destination))
                {
                    plan.Error = (item.Title ?? source) + "：来源和目标不能相同或互相包含。";
                    return plan;
                }
                if (LongPathUtil.IsReparsePoint(destination))
                {
                    plan.Error = "目标位置已经是符号链接或目录联接：" + destination;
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

                requiredBytes += stats.Bytes + ((long)stats.Files * 8192L);
                bool rootSeen = false;
                for (int r = 0; r < destinationRoots.Count; r++)
                {
                    if (string.Equals(destinationRoots[r], destinationRoot, StringComparison.OrdinalIgnoreCase))
                    {
                        rootSeen = true;
                        break;
                    }
                }
                if (!rootSeen)
                {
                    destinationRoots.Add(destinationRoot);
                }
                sources.Add(source);
            }

            for (int i = 0; i < sources.Count; i++)
            {
                for (int j = i + 1; j < sources.Count; j++)
                {
                    if (DshEnvironment.IsSameOrSubPath(sources[i], sources[j]) ||
                        DshEnvironment.IsSameOrSubPath(sources[j], sources[i]))
                    {
                        plan.Error = "选中的目录之间存在包含关系，不能同时移动。";
                        return plan;
                    }
                }
            }

            plan.RequiredBytes = requiredBytes + 64L * 1024L * 1024L;
            for (int r = 0; r < destinationRoots.Count; r++)
            {
                long free;
                try
                {
                    free = DshEnvironment.GetAvailableFreeSpace(destinationRoots[r] + "\\");
                }
                catch
                {
                    continue;
                }
                plan.HasFreeSpaceInfo = true;
                plan.FreeBytes = free;
                if (free < plan.RequiredBytes)
                {
                    plan.Error = "目标盘剩余空间不足。需要约 " + FormatUtil.Bytes(plan.RequiredBytes) +
                        "，当前可用 " + FormatUtil.Bytes(free) + "。";
                    return plan;
                }
            }

            plan.Ok = true;
            return plan;
        }

        public static ExtraMoveResult MoveAll(IList<RelocItem> items, RelocStateStore store, bool checkRunning, Action<string> log)
        {
            ExtraMoveResult result = new ExtraMoveResult();
            RelocPlan plan = BuildPlan(items, null);
            if (!plan.Ok)
            {
                result.Error = plan.Error;
                return result;
            }
            if (store == null)
            {
                result.Error = "移动记录存储无效。";
                return result;
            }

            try
            {
                if (checkRunning && DshProcesses.ListRunning().Count > 0)
                {
                    result.Error = "检测到 DeepSeek Harness 正在运行。请完全退出 DSH 后再移动目录。";
                    return result;
                }
                for (int i = 0; i < items.Count; i++)
                {
                    RelocItem item = items[i];
                    string destination = item.DestinationPath;
                    string backup = GetBackupPath(item.SourcePath);
                    log("开始移动：" + (item.Title ?? item.SourcePath));

                    string parent = Path.GetDirectoryName(destination);
                    if (!string.IsNullOrEmpty(parent))
                    {
                        Directory.CreateDirectory(parent);
                    }
                    if (Directory.Exists(destination) && Directory.GetFileSystemEntries(destination).Length > 0)
                    {
                        result.Error = "目标位置在检查后已变为非空：" + destination;
                        return result;
                    }

                    string error;
                    if (!DataMigrator.CopyAndVerify(item.SourcePath, destination, log, out error))
                    {
                        result.Error = (item.Title ?? item.SourcePath) + "：" + error;
                        TryDeleteCopy(destination, log);
                        return result;
                    }

                    if (checkRunning && DshProcesses.ListRunning().Count > 0)
                    {
                        result.Error = (item.Title ?? item.SourcePath) + "：检测到 DSH 在复制期间启动。未修改原位置，请退出 DSH 后重试。";
                        TryDeleteCopy(destination, log);
                        return result;
                    }

                    try
                    {
                        Directory.Move(item.SourcePath, backup);
                    }
                    catch (Exception ex)
                    {
                        result.Error = (item.Title ?? item.SourcePath) + "：无法把原目录改名为备份：" + ex.Message;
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
                            log((item.Title ?? item.SourcePath) + "：创建目录联接失败，且未能自动恢复原目录。备份保留在：" + backup + "；已复制的数据保留在：" + destination);
                        }
                        result.Error = (item.Title ?? item.SourcePath) + "：" + error;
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
                        store.AddOrUpdate(record);
                    }
                    catch (Exception ex)
                    {
                        string rollbackError;
                        bool rolledBack = Rollback(record, store, log, out rollbackError);
                        if (!rolledBack)
                        {
                            log((item.Title ?? item.SourcePath) + "：写入移动记录失败，回滚也未完成：" + rollbackError);
                        }
                        result.Error = (item.Title ?? item.SourcePath) + "：无法保存移动记录：" + ex.Message;
                        return result;
                    }

                    result.Moved.Add(record);
                    log("已移动 " + (item.Title ?? item.SourcePath) + "：原位置已创建目录联接，旧数据备份在 " + backup + "。");
                }
                result.Success = true;
                return result;
            }
            catch (Exception ex)
            {
                result.Error = "移动目录时发生异常：" + ex.Message;
                return result;
            }
        }

        public static int CleanBackups(RelocStateStore store, Action<string> log, out string error)
        {
            error = null;
            int cleaned = 0;
            List<string> errors = new List<string>();
            List<ExtraMoveRecord> records = store.Load();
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
                store.Save(remaining);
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

        public static bool Rollback(ExtraMoveRecord record, RelocStateStore store, Action<string> log, out string error)
        {
            error = null;
            try
            {
                if (record == null || string.IsNullOrEmpty(record.Source) || string.IsNullOrEmpty(record.Backup))
                {
                    error = "移动记录无效。";
                    return false;
                }
                if (!Directory.Exists(record.Backup))
                {
                    error = "旧备份不存在：" + record.Backup;
                    return false;
                }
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
                    error = "原位置已被其他内容占用，无法恢复：" + record.Source;
                    return false;
                }
                Directory.Move(record.Backup, record.Source);
                TryDeleteCopy(record.Destination, log);
                if (store != null)
                {
                    try
                    {
                        store.Remove(record.Id);
                    }
                    catch
                    {
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static int RollbackRecords(RelocStateStore store, string idPrefix, Action<string> log, out string error)
        {
            error = null;
            int restored = 0;
            List<string> errors = new List<string>();
            List<ExtraMoveRecord> records = store.Load();
            for (int i = records.Count - 1; i >= 0; i--)
            {
                ExtraMoveRecord record = records[i];
                if (string.IsNullOrEmpty(record.Id) ||
                    !record.Id.StartsWith(idPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (!Directory.Exists(record.Backup))
                {
                    continue;
                }
                string rollbackError;
                if (Rollback(record, store, log, out rollbackError))
                {
                    restored++;
                    log("已恢复：" + record.Source);
                }
                else
                {
                    errors.Add((record.Title ?? record.Source ?? record.Id) + "：" + rollbackError);
                    log("恢复失败：" + record.Source + "（" + rollbackError + "）");
                }
            }
            if (errors.Count > 0)
            {
                error = string.Join("；", errors.ToArray());
            }
            return restored;
        }

        private static void TryDeleteCopy(string destination, Action<string> log)
        {
            if (string.IsNullOrEmpty(destination) || !Directory.Exists(destination))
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
    }
}
