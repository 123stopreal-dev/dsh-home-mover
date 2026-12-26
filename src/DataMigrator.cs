using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace DshMover
{
    public static class FormatUtil
    {
        private static readonly string[] Units = new string[] { "B", "KB", "MB", "GB", "TB", "PB" };

        public static string Bytes(long bytes)
        {
            double value = bytes;
            int unit = 0;
            while (Math.Abs(value) >= 1024.0 && unit < Units.Length - 1)
            {
                value /= 1024.0;
                unit++;
            }
            if (unit == 0)
            {
                return bytes.ToString("N0", CultureInfo.InvariantCulture) + " B";
            }
            return value.ToString("0.##", CultureInfo.InvariantCulture) + " " + Units[unit];
        }
    }

    public sealed class RobocopyResult
    {
        public int ExitCode;
        public string Output = "";
        public bool Parsed;
        public int DirsTotal;
        public int FilesTotal;
        public int FilesCopied;
        public int FilesSkipped;
        public int FilesMismatched;
        public int FilesFailed;
        public int DirsExtras;
        public int FilesExtras;
        public long BytesTotal;

        public string Summary
        {
            get
            {
                if (!Parsed)
                {
                    return "退出码 " + ExitCode.ToString(CultureInfo.InvariantCulture);
                }
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "目录 {0}，文件 {1}，大小 {2}，复制 {3}，跳过 {4}，不匹配 {5}，失败 {6}，其他 {7}（退出码 {8}）",
                    DirsTotal,
                    FilesTotal,
                    FormatUtil.Bytes(BytesTotal),
                    FilesCopied,
                    FilesSkipped,
                    FilesMismatched,
                    FilesFailed,
                    FilesExtras,
                    ExitCode);
            }
        }
    }

    public sealed class MigrationValidation
    {
        public bool Ok;
        public string Error;
        public bool Resume;
        public long FreeBytes;
        public long RequiredBytes;
        public bool HasFreeSpaceInfo;
        public bool EnoughFreeSpace;
    }

    public static class DataMigrator
    {
        public const string PendingMarkerName = ".dsh-mover-pending";

        private static readonly Regex StatsLineRegex = new Regex(
            @"^\s*[^\d\r\n:]+:\s*(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s*$",
            RegexOptions.Multiline | RegexOptions.Compiled);

        public static string PendingMarkerPath(string destination)
        {
            return Path.Combine(DshEnvironment.NormalizePath(destination), PendingMarkerName);
        }

        public static long CalculateRequiredBytes(DirectoryStats stats)
        {
            if (stats == null)
            {
                return 0;
            }
            // The file sizes themselves plus a small allowance for filesystem
            // allocation and metadata. This deliberately over-estimates a bit.
            return stats.Bytes + ((long)stats.Files * 8192L) + 64L * 1024L * 1024L;
        }

        public static MigrationValidation Validate(string source, string destination, DirectoryStats stats)
        {
            return Validate(source, destination, stats, true);
        }

        public static MigrationValidation Validate(string source, string destination, DirectoryStats stats, bool checkFreeSpace)
        {
            MigrationValidation result = new MigrationValidation();
            string sourcePath;
            string destinationPath;
            try
            {
                sourcePath = DshEnvironment.NormalizePath(source);
                destinationPath = DshEnvironment.NormalizePath(destination);
            }
            catch (Exception ex)
            {
                result.Error = "路径无效：" + ex.Message;
                return result;
            }

            if (string.IsNullOrEmpty(sourcePath))
            {
                result.Error = "当前 DSH 数据目录为空。";
                return result;
            }
            if (string.IsNullOrEmpty(destinationPath))
            {
                result.Error = "请选择新的 DSH 数据目录。";
                return result;
            }
            if (!Directory.Exists(sourcePath))
            {
                result.Error = "当前 DSH 数据目录不存在：" + sourcePath;
                return result;
            }
            if (LongPathUtil.IsRootPath(sourcePath))
            {
                result.Error = "当前 DSH 数据目录不能是磁盘根目录。";
                return result;
            }
            if (LongPathUtil.IsRootPath(destinationPath))
            {
                result.Error = "新数据目录不能是磁盘根目录。";
                return result;
            }
            if (DshEnvironment.SamePath(sourcePath, destinationPath))
            {
                result.Error = "新数据目录不能和当前数据目录相同。";
                return result;
            }
            if (DshEnvironment.IsSameOrSubPath(destinationPath, sourcePath))
            {
                result.Error = "新数据目录不能位于当前数据目录内部。";
                return result;
            }
            if (DshEnvironment.IsSameOrSubPath(sourcePath, destinationPath))
            {
                result.Error = "当前数据目录不能位于新数据目录内部。";
                return result;
            }
            if (File.Exists(destinationPath))
            {
                result.Error = "新数据目录的路径是一个文件，不是目录。";
                return result;
            }

            string destinationRoot = Path.GetPathRoot(destinationPath);
            if (string.IsNullOrEmpty(destinationRoot) || !Directory.Exists(destinationRoot))
            {
                result.Error = "目标磁盘不存在或不可用：" + destinationRoot;
                return result;
            }

            bool resume = false;
            if (Directory.Exists(destinationPath))
            {
                string[] entries;
                try
                {
                    entries = Directory.GetFileSystemEntries(destinationPath);
                }
                catch (Exception ex)
                {
                    result.Error = "无法读取目标目录：" + ex.Message;
                    return result;
                }
                if (entries.Length > 0)
                {
                    string marker = PendingMarkerPath(destinationPath);
                    bool onlyMarker = entries.Length == 1 &&
                        string.Equals(Path.GetFullPath(entries[0]), Path.GetFullPath(marker), StringComparison.OrdinalIgnoreCase) &&
                        File.Exists(marker);
                    if (!onlyMarker)
                    {
                        result.Error = "目标目录已存在且非空。请选择一个空目录或尚不存在的新目录。";
                        return result;
                    }
                    try
                    {
                        string markerSource = File.ReadAllText(marker).Trim();
                        if (!DshEnvironment.SamePath(markerSource, sourcePath))
                        {
                            result.Error = "目标目录中有一个未完成的迁移副本，但它的来源不是当前数据目录。请换一个新目录。";
                            return result;
                        }
                        resume = true;
                    }
                    catch (Exception ex)
                    {
                        result.Error = "无法读取未完成的迁移标记：" + ex.Message;
                        return result;
                    }
                }
            }

            if (stats == null)
            {
                result.Error = "尚未完成当前数据目录的大小检查。";
                return result;
            }
            if (stats.Error != null)
            {
                result.Error = stats.Error;
                return result;
            }
            if (stats.ReparsePoints > 0)
            {
                result.Error = "当前数据目录包含符号链接或目录联接。为避免丢失链接指向的数据，本版本不迁移这类目录。";
                return result;
            }
            if (stats.Files == 0)
            {
                result.Error = "当前数据目录为空，无需迁移。";
                return result;
            }

            result.Resume = resume;
            result.RequiredBytes = CalculateRequiredBytes(stats);
            long free;
            bool hasFree = false;
            try
            {
                free = DshEnvironment.GetAvailableFreeSpace(destinationPath);
                hasFree = true;
            }
            catch
            {
                free = 0;
            }
            result.HasFreeSpaceInfo = hasFree;
            result.FreeBytes = free;
            result.EnoughFreeSpace = resume || !hasFree || free >= result.RequiredBytes;

            if (checkFreeSpace && !resume && hasFree && free < result.RequiredBytes)
            {
                result.Error = "目标磁盘剩余空间不足。需要约 " + FormatUtil.Bytes(result.RequiredBytes) +
                    "，当前可用 " + FormatUtil.Bytes(free) + "。";
                return result;
            }

            result.Ok = true;
            return result;
        }

        public static bool PrepareDestination(string source, string destination, out string error)
        {
            error = null;
            try
            {
                string sourcePath = DshEnvironment.NormalizePath(source);
                string destinationPath = DshEnvironment.NormalizePath(destination);
                if (!Directory.Exists(destinationPath))
                {
                    Directory.CreateDirectory(destinationPath);
                }
                string[] entries = Directory.GetFileSystemEntries(destinationPath);
                string marker = PendingMarkerPath(destinationPath);
                if (entries.Length == 0)
                {
                    File.WriteAllText(marker, sourcePath, new UTF8Encoding(false));
                    return true;
                }
                if (entries.Length == 1 &&
                    string.Equals(Path.GetFullPath(entries[0]), Path.GetFullPath(marker), StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(marker))
                {
                    string markerSource = File.ReadAllText(marker).Trim();
                    if (DshEnvironment.SamePath(markerSource, sourcePath))
                    {
                        return true;
                    }
                }
                error = "目标目录在检查后已发生变化，或包含其他文件。请换一个新目录。";
                return false;
            }
            catch (Exception ex)
            {
                error = "无法准备目标目录：" + ex.Message;
                return false;
            }
        }

        public static void RemovePendingMarker(string destination)
        {
            string marker = PendingMarkerPath(destination);
            if (File.Exists(marker))
            {
                File.Delete(marker);
            }
        }

        public static RobocopyResult CopyTree(string source, string destination)
        {
            List<string> arguments = new List<string>();
            arguments.Add(source);
            arguments.Add(destination);
            arguments.Add("/E");
            arguments.Add("/COPY:DAT");
            arguments.Add("/DCOPY:DAT");
            arguments.Add("/R:1");
            arguments.Add("/W:1");
            arguments.Add("/MT:8");
            arguments.Add("/NP");
            arguments.Add("/NFL");
            arguments.Add("/NDL");
            arguments.Add("/NJH");
            arguments.Add("/BYTES");
            arguments.Add("/XJ");
            arguments.Add("/XX");
            return RunRobocopy(arguments);
        }

        public static RobocopyResult VerifyTree(string source, string destination)
        {
            List<string> arguments = new List<string>();
            arguments.Add(source);
            arguments.Add(destination);
            arguments.Add("/E");
            arguments.Add("/L");
            arguments.Add("/COPY:DAT");
            arguments.Add("/DCOPY:DAT");
            arguments.Add("/R:1");
            arguments.Add("/W:1");
            arguments.Add("/NP");
            arguments.Add("/NFL");
            arguments.Add("/NDL");
            arguments.Add("/NJH");
            arguments.Add("/BYTES");
            arguments.Add("/XJ");
            arguments.Add("/XX");
            return RunRobocopy(arguments);
        }

        public static bool CopyAndVerify(string source, string destination, Action<string> log, out string error)
        {
            error = null;
            RobocopyResult copy;
            try
            {
                copy = CopyTree(source, destination);
            }
            catch (Exception ex)
            {
                error = "无法启动 robocopy：" + ex.Message;
                return false;
            }

            log("复制完成：" + copy.Summary);
            if (copy.ExitCode >= 8)
            {
                error = "复制失败（robocopy 退出码 " + copy.ExitCode.ToString(CultureInfo.InvariantCulture) +
                    "）。旧目录和 DSH_HOME 均未修改。";
                if (!string.IsNullOrWhiteSpace(copy.Output))
                {
                    log(copy.Output.Trim());
                }
                return false;
            }

            RobocopyResult verify;
            try
            {
                verify = VerifyTree(source, destination);
            }
            catch (Exception ex)
            {
                error = "无法启动校验：" + ex.Message;
                return false;
            }

            log("校验完成：" + verify.Summary);
            bool clean = verify.ExitCode == 0;
            bool onlyPendingMarker = verify.ExitCode == 2 &&
                verify.Parsed &&
                verify.FilesCopied == 0 &&
                verify.FilesMismatched == 0 &&
                verify.FilesFailed == 0 &&
                verify.FilesExtras == 1 &&
                verify.DirsExtras == 0 &&
                IsPendingMarkerForSource(source, destination);
            bool fileProblem = verify.Parsed &&
                (verify.FilesCopied > 0 || verify.FilesMismatched > 0 || verify.FilesFailed > 0);
            bool verifyFailed = (!(clean || onlyPendingMarker)) || fileProblem;
            if (verifyFailed)
            {
                error = "复制后的校验未通过（robocopy 退出码 " + verify.ExitCode.ToString(CultureInfo.InvariantCulture) +
                    "）。可能源目录在复制过程中发生了变化；DSH_HOME 未被修改。";
                if (!string.IsNullOrWhiteSpace(verify.Output))
                {
                    log(verify.Output.Trim());
                }
                return false;
            }

            log("校验通过：新目录与当前数据目录一致。");
            return true;
        }

        private static bool IsPendingMarkerForSource(string source, string destination)
        {
            try
            {
                string marker = PendingMarkerPath(destination);
                if (!File.Exists(marker))
                {
                    return false;
                }
                return DshEnvironment.SamePath(File.ReadAllText(marker).Trim(), source);
            }
            catch
            {
                return false;
            }
        }

        private static string GetRobocopyPath()
        {
            string systemDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System);
            if (!string.IsNullOrEmpty(systemDirectory))
            {
                string candidate = Path.Combine(systemDirectory, "robocopy.exe");
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            return "robocopy.exe";
        }

        private static string QuoteArgument(string value)
        {
            if (value == null)
            {
                return "\"\"";
            }
            if (value.Length > 0 && value.IndexOfAny(new char[] { ' ', '\t', '"' }) < 0)
            {
                return value;
            }
            StringBuilder builder = new StringBuilder();
            builder.Append('"');
            int backslashes = 0;
            foreach (char character in value)
            {
                if (character == '\\')
                {
                    backslashes++;
                }
                else if (character == '"')
                {
                    builder.Append('\\', backslashes * 2 + 1);
                    builder.Append('"');
                    backslashes = 0;
                }
                else
                {
                    builder.Append('\\', backslashes);
                    builder.Append(character);
                    backslashes = 0;
                }
            }
            builder.Append('\\', backslashes * 2);
            builder.Append('"');
            return builder.ToString();
        }

        private static RobocopyResult RunRobocopy(IList<string> arguments)
        {
            StringBuilder commandLine = new StringBuilder();
            for (int i = 0; i < arguments.Count; i++)
            {
                if (i > 0)
                {
                    commandLine.Append(' ');
                }
                commandLine.Append(QuoteArgument(arguments[i]));
            }

            Encoding outputEncoding;
            try
            {
                outputEncoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            }
            catch
            {
                outputEncoding = Encoding.Default;
            }

            ProcessStartInfo startInfo = new ProcessStartInfo();
            startInfo.FileName = GetRobocopyPath();
            startInfo.Arguments = commandLine.ToString();
            startInfo.UseShellExecute = false;
            startInfo.CreateNoWindow = true;
            startInfo.RedirectStandardOutput = true;
            startInfo.RedirectStandardError = true;
            startInfo.StandardOutputEncoding = outputEncoding;
            startInfo.StandardErrorEncoding = outputEncoding;

            RobocopyResult result = new RobocopyResult();
            using (Process process = new Process())
            {
                process.StartInfo = startInfo;
                process.Start();
                Task<string> standardOutput = process.StandardOutput.ReadToEndAsync();
                Task<string> standardError = process.StandardError.ReadToEndAsync();
                process.WaitForExit();
                string output = standardOutput.Result;
                string errorOutput = standardError.Result;
                result.ExitCode = process.ExitCode;
                result.Output = output;
                if (!string.IsNullOrWhiteSpace(errorOutput))
                {
                    result.Output += Environment.NewLine + "[stderr]" + Environment.NewLine + errorOutput;
                }
                ParseStats(result);
            }
            return result;
        }

        private static void ParseStats(RobocopyResult result)
        {
            MatchCollection matches;
            try
            {
                matches = StatsLineRegex.Matches(result.Output ?? "");
            }
            catch
            {
                return;
            }
            if (matches.Count < 3)
            {
                return;
            }

            Match dirs = matches[0];
            Match files = matches[1];
            Match bytes = matches[2];
            int value;
            if (!int.TryParse(dirs.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            {
                return;
            }
            result.DirsTotal = value;
            if (!int.TryParse(dirs.Groups[6].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            {
                return;
            }
            result.DirsExtras = value;
            if (!int.TryParse(files.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            {
                return;
            }
            result.FilesTotal = value;
            if (!int.TryParse(files.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            {
                return;
            }
            result.FilesCopied = value;
            if (!int.TryParse(files.Groups[3].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            {
                return;
            }
            result.FilesSkipped = value;
            if (!int.TryParse(files.Groups[4].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            {
                return;
            }
            result.FilesMismatched = value;
            if (!int.TryParse(files.Groups[5].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            {
                return;
            }
            result.FilesFailed = value;
            if (!int.TryParse(files.Groups[6].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            {
                return;
            }
            result.FilesExtras = value;
            long byteValue;
            if (!long.TryParse(bytes.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out byteValue))
            {
                return;
            }
            result.BytesTotal = byteValue;
            result.Parsed = true;
        }
    }
}
