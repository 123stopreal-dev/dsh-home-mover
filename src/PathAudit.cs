using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DshMover
{
    public sealed class PathHit
    {
        public string FilePath;
        public string RelativePath;
        public int LineNumber;
        public string LineText;
        public int MatchCount;
    }

    public sealed class PathFixResult
    {
        public bool Success;
        public string Error;
        public int FilesChanged;
        public int Replacements;
        public List<string> Backups = new List<string>();
        public List<string> Errors = new List<string>();
    }

    /// <summary>
    /// Finds and repairs hard-coded references to the old DSH_HOME path in DSH
    /// configuration files after a DSH_HOME migration. Matching is
    /// case-insensitive and understands single backslashes, double backslashes
    /// (as used in YAML single-quoted strings and JSON) and forward slashes.
    /// Files are only changed after an explicit confirmation from the caller and
    /// a timestamped backup copy is written first.
    /// </summary>
    public static class PathAudit
    {
        private const long MaxFileBytes = 2L * 1024L * 1024L;
        private const int MaxFiles = 4000;

        private static readonly string[] ConfigExtensions = new string[]
        {
            ".yml", ".yaml", ".json", ".ini", ".toml", ".conf", ".cfg"
        };

        private static readonly string[] RecursiveRoots = new string[]
        {
            "profiles", "plugin-data", "data"
        };

        private static readonly HashSet<string> ExcludedDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "node_modules", "sessions", "attachments", "cache", "logs", "storages",
            "dsh-runtimes", "dsh-windows-mcp", "dsh-computer-use-win", "cloudflare-run",
            "cloudflared", "office-kit", "llm-deepseek", "dsh-ops", "dsh-market", ".git"
        };

        public static List<PathHit> FindHits(string dshHome, string oldPath, string newPath, out string error)
        {
            error = null;
            List<PathHit> hits = new List<PathHit>();
            string home;
            try
            {
                home = DshEnvironment.NormalizePath(dshHome);
            }
            catch (Exception ex)
            {
                error = "DSH 数据目录无效：" + ex.Message;
                return hits;
            }
            if (string.IsNullOrEmpty(home) || !Directory.Exists(home))
            {
                error = "DSH 数据目录不存在。";
                return hits;
            }
            List<string[]> variants;
            if (!BuildVariants(oldPath, newPath, out variants, out error))
            {
                return hits;
            }

            List<string> files = CollectConfigFiles(home);
            for (int i = 0; i < files.Count; i++)
            {
                string file = files[i];
                string[] lines;
                try
                {
                    FileInfo info = new FileInfo(file);
                    if (!info.Exists || info.Length == 0 || info.Length > MaxFileBytes)
                    {
                        continue;
                    }
                    lines = File.ReadAllLines(file);
                }
                catch
                {
                    continue;
                }
                string relative = file;
                if (file.StartsWith(home, StringComparison.OrdinalIgnoreCase))
                {
                    relative = file.Substring(home.Length).TrimStart('\\', '/');
                }
                for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
                {
                    string line = lines[lineIndex];
                    int count = 0;
                    for (int v = 0; v < variants.Count; v++)
                    {
                        count += CountOccurrences(line, variants[v][0]);
                    }
                    if (count == 0)
                    {
                        continue;
                    }
                    PathHit hit = new PathHit();
                    hit.FilePath = file;
                    hit.RelativePath = relative;
                    hit.LineNumber = lineIndex + 1;
                    string text = line.Trim();
                    if (text.Length > 240)
                    {
                        text = text.Substring(0, 240) + "…";
                    }
                    hit.LineText = text;
                    hit.MatchCount = count;
                    hits.Add(hit);
                }
            }
            return hits;
        }

        public static PathFixResult ApplyFixes(IList<PathHit> hits, string oldPath, string newPath, Action<string> log)
        {
            PathFixResult result = new PathFixResult();
            List<string[]> variants;
            string error;
            if (!BuildVariants(oldPath, newPath, out variants, out error))
            {
                result.Error = error;
                return result;
            }
            List<string> files = new List<string>();
            for (int i = 0; i < hits.Count; i++)
            {
                if (hits[i] == null || string.IsNullOrEmpty(hits[i].FilePath))
                {
                    continue;
                }
                bool seen = false;
                for (int j = 0; j < files.Count; j++)
                {
                    if (string.Equals(files[j], hits[i].FilePath, StringComparison.OrdinalIgnoreCase))
                    {
                        seen = true;
                        break;
                    }
                }
                if (!seen)
                {
                    files.Add(hits[i].FilePath);
                }
            }
            if (files.Count == 0)
            {
                result.Error = "没有选中要修复的文件。";
                return result;
            }

            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            for (int f = 0; f < files.Count; f++)
            {
                string file = files[f];
                try
                {
                    if (!File.Exists(file))
                    {
                        result.Errors.Add("文件已不存在：" + file);
                        continue;
                    }
                    byte[] bytes = File.ReadAllBytes(file);
                    Encoding encoding;
                    int preamble;
                    DetectEncoding(bytes, out encoding, out preamble);
                    string text = encoding.GetString(bytes, preamble, bytes.Length - preamble);
                    int totalReplaced = 0;
                    for (int v = 0; v < variants.Count; v++)
                    {
                        int count;
                        text = ReplaceAll(text, variants[v][0], variants[v][1], out count);
                        totalReplaced += count;
                    }
                    if (totalReplaced == 0)
                    {
                        continue;
                    }
                    string backup = file + ".dsh-mover-bak-" + stamp;
                    File.Copy(file, backup, true);
                    byte[] body = encoding.GetBytes(text);
                    byte[] preambleBytes = preamble > 0 ? encoding.GetPreamble() : new byte[0];
                    byte[] output = new byte[preambleBytes.Length + body.Length];
                    Buffer.BlockCopy(preambleBytes, 0, output, 0, preambleBytes.Length);
                    Buffer.BlockCopy(body, 0, output, preambleBytes.Length, body.Length);
                    File.WriteAllBytes(file, output);
                    result.Backups.Add(backup);
                    result.FilesChanged++;
                    result.Replacements += totalReplaced;
                    if (log != null)
                    {
                        log("已修复 " + file + "：替换 " + totalReplaced.ToString() + " 处，备份在 " + backup);
                    }
                }
                catch (Exception ex)
                {
                    result.Errors.Add(file + "：" + ex.Message);
                    if (log != null)
                    {
                        log("修复失败 " + file + "：" + ex.Message);
                    }
                }
            }
            result.Success = result.FilesChanged > 0 && result.Errors.Count == 0;
            if (result.FilesChanged == 0 && result.Errors.Count == 0)
            {
                result.Error = "选中的文件中没有找到可替换的旧路径。";
            }
            else if (result.Errors.Count > 0)
            {
                result.Error = string.Join("；", result.Errors.ToArray());
            }
            return result;
        }

        public static string ReplaceVariants(string text, string oldPath, string newPath, out int count)
        {
            count = 0;
            List<string[]> variants;
            string error;
            if (!BuildVariants(oldPath, newPath, out variants, out error))
            {
                return text;
            }
            string result = text;
            int total = 0;
            for (int v = 0; v < variants.Count; v++)
            {
                int one;
                result = ReplaceAll(result, variants[v][0], variants[v][1], out one);
                total += one;
            }
            count = total;
            return result;
        }

        private static bool BuildVariants(string oldPath, string newPath, out List<string[]> variants, out string error)
        {
            variants = new List<string[]>();
            error = null;
            string oldNorm;
            string newNorm;
            try
            {
                oldNorm = DshEnvironment.NormalizePath(oldPath);
                newNorm = DshEnvironment.NormalizePath(newPath);
            }
            catch (Exception ex)
            {
                error = "路径无效：" + ex.Message;
                return false;
            }
            if (string.IsNullOrEmpty(oldNorm))
            {
                error = "请先填写旧路径。";
                return false;
            }
            if (LongPathUtil.IsRootPath(oldNorm) || oldNorm.Length < 4)
            {
                error = "旧路径不能是磁盘根目录或过短的路径。";
                return false;
            }
            if (string.IsNullOrEmpty(newNorm))
            {
                error = "请先填写新路径。";
                return false;
            }
            if (string.Equals(oldNorm, newNorm, StringComparison.OrdinalIgnoreCase))
            {
                error = "新旧路径相同，无需修复。";
                return false;
            }

            string oldDouble = oldNorm.Replace("\\", "\\\\");
            string newDouble = newNorm.Replace("\\", "\\\\");
            variants.Add(new string[] { oldDouble, newDouble });
            variants.Add(new string[] { oldNorm, newNorm });
            string oldForward = oldNorm.Replace("\\", "/");
            if (!string.Equals(oldForward, oldNorm, StringComparison.Ordinal))
            {
                variants.Add(new string[] { oldForward, newNorm.Replace("\\", "/") });
            }
            return true;
        }

        private static List<string> CollectConfigFiles(string home)
        {
            List<string> files = new List<string>();
            try
            {
                string[] top = Directory.GetFiles(home);
                for (int i = 0; i < top.Length && files.Count < MaxFiles; i++)
                {
                    if (HasConfigExtension(top[i]) && !files.Contains(top[i]))
                    {
                        files.Add(top[i]);
                    }
                }
            }
            catch
            {
            }
            for (int r = 0; r < RecursiveRoots.Length; r++)
            {
                string root = Path.Combine(home, RecursiveRoots[r]);
                if (!Directory.Exists(root) || LongPathUtil.IsReparsePoint(root))
                {
                    continue;
                }
                CollectRecursive(root, files);
            }
            return files;
        }

        private static void CollectRecursive(string directory, List<string> files)
        {
            if (files.Count >= MaxFiles)
            {
                return;
            }
            string[] childFiles;
            try
            {
                childFiles = Directory.GetFiles(directory);
            }
            catch
            {
                childFiles = new string[0];
            }
            for (int i = 0; i < childFiles.Length && files.Count < MaxFiles; i++)
            {
                if (HasConfigExtension(childFiles[i]))
                {
                    files.Add(childFiles[i]);
                }
            }
            string[] childDirectories;
            try
            {
                childDirectories = Directory.GetDirectories(directory);
            }
            catch
            {
                return;
            }
            for (int i = 0; i < childDirectories.Length && files.Count < MaxFiles; i++)
            {
                string name = Path.GetFileName(childDirectories[i].TrimEnd('\\'));
                if (ExcludedDirectories.Contains(name))
                {
                    continue;
                }
                try
                {
                    if (LongPathUtil.IsReparsePoint(childDirectories[i]))
                    {
                        continue;
                    }
                }
                catch
                {
                    continue;
                }
                CollectRecursive(childDirectories[i], files);
            }
        }

        private static bool HasConfigExtension(string path)
        {
            string extension = Path.GetExtension(path);
            if (string.IsNullOrEmpty(extension))
            {
                return false;
            }
            for (int i = 0; i < ConfigExtensions.Length; i++)
            {
                if (string.Equals(extension, ConfigExtensions[i], StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static void DetectEncoding(byte[] bytes, out Encoding encoding, out int preamble)
        {
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                encoding = new UTF8Encoding(true);
                preamble = 3;
                return;
            }
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                encoding = Encoding.Unicode;
                preamble = 2;
                return;
            }
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                encoding = Encoding.BigEndianUnicode;
                preamble = 2;
                return;
            }
            encoding = new UTF8Encoding(false);
            preamble = 0;
        }

        private static int CountOccurrences(string input, string value)
        {
            int count;
            ReplaceAll(input, value, value, out count);
            return count;
        }

        private static string ReplaceAll(string input, string oldValue, string newValue, out int count)
        {
            count = 0;
            if (input == null || string.IsNullOrEmpty(oldValue))
            {
                return input;
            }
            StringBuilder builder = null;
            int index = 0;
            while (index <= input.Length)
            {
                int found = input.IndexOf(oldValue, index, StringComparison.OrdinalIgnoreCase);
                if (found < 0)
                {
                    if (builder != null)
                    {
                        builder.Append(input, index, input.Length - index);
                    }
                    break;
                }
                if (builder == null)
                {
                    builder = new StringBuilder(input.Length + 32);
                }
                builder.Append(input, index, found - index);
                builder.Append(newValue);
                index = found + oldValue.Length;
                count++;
            }
            return builder == null ? input : builder.ToString();
        }
    }
}
