using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace DshMover
{
    public sealed class WorkspaceInfo
    {
        public string Id;
        public string Title;
        public string Path;
        public bool IsDefault;
        public bool IsLinked;
        public bool Exists;
        public long Bytes;
        public int Files;
        public string Error;

        public string DisplayName
        {
            get
            {
                if (string.IsNullOrWhiteSpace(Title))
                {
                    return Path ?? "";
                }
                if (string.IsNullOrWhiteSpace(Path))
                {
                    return Title;
                }
                return Title + "  —  " + Path;
            }
        }
    }

    public sealed class SlimCandidate
    {
        public string Name;
        public string Path;
        public long Bytes;
        public int Files;
        public string Error;
        public bool IsLinked;
    }

    /// <summary>
    /// Reads the list of registered DeepSeek Harness workspaces from
    /// <c>&lt;DSH_HOME&gt;/storages/workspace.json</c> and scans workspace
    /// directories for size and relocation safety.
    /// </summary>
    public static class WorkspaceRegistry
    {
        public static List<WorkspaceInfo> Detect(string dshHome, out string error)
        {
            error = null;
            List<WorkspaceInfo> result = new List<WorkspaceInfo>();
            string home;
            try
            {
                home = DshEnvironment.NormalizePath(dshHome);
            }
            catch
            {
                home = null;
            }
            if (string.IsNullOrEmpty(home))
            {
                error = "无法确定 DSH 数据目录。";
                return result;
            }
            string registryPath = Path.Combine(home, "storages", "workspace.json");
            if (!File.Exists(registryPath))
            {
                error = "未找到工作区注册表：" + registryPath;
                return result;
            }

            string defaultId = null;
            try
            {
                string text = File.ReadAllText(registryPath, Encoding.UTF8);
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = 64 * 1024 * 1024;
                Dictionary<string, object> root = serializer.DeserializeObject(text) as Dictionary<string, object>;
                if (root == null)
                {
                    error = "工作区注册表格式无法识别。";
                    return result;
                }
                Dictionary<string, object> global = GetDictionary(root, "global");
                if (global != null)
                {
                    defaultId = GetString(global, "defaultWorkspaceId");
                }
                Dictionary<string, object> tables = GetDictionary(root, "tables");
                Dictionary<string, object> workspaces = tables == null ? null : GetDictionary(tables, "workspaces");
                if (workspaces == null)
                {
                    error = "工作区注册表中没有工作区列表。";
                    return result;
                }
                foreach (KeyValuePair<string, object> pair in workspaces)
                {
                    Dictionary<string, object> entry = pair.Value as Dictionary<string, object>;
                    if (entry == null)
                    {
                        continue;
                    }
                    string rawPath = GetString(entry, "path");
                    if (string.IsNullOrWhiteSpace(rawPath))
                    {
                        continue;
                    }
                    WorkspaceInfo info = new WorkspaceInfo();
                    info.Id = pair.Key;
                    info.Title = GetString(entry, "title");
                    if (string.IsNullOrWhiteSpace(info.Title))
                    {
                        info.Title = rawPath;
                    }
                    try
                    {
                        info.Path = DshEnvironment.NormalizePath(rawPath);
                    }
                    catch
                    {
                        info.Path = rawPath.Trim();
                    }
                    info.IsDefault = defaultId != null && string.Equals(defaultId, pair.Key, StringComparison.OrdinalIgnoreCase);
                    info.Exists = Directory.Exists(info.Path);
                    try
                    {
                        info.IsLinked = info.Exists && LongPathUtil.IsReparsePoint(info.Path);
                    }
                    catch
                    {
                    }
                    result.Add(info);
                }
            }
            catch (Exception ex)
            {
                error = "读取工作区注册表失败：" + ex.Message;
                return result;
            }

            // Default workspace first, then keep the registry's remaining order.
            List<WorkspaceInfo> ordered = new List<WorkspaceInfo>();
            for (int i = 0; i < result.Count; i++)
            {
                if (result[i].IsDefault)
                {
                    ordered.Add(result[i]);
                }
            }
            for (int i = 0; i < result.Count; i++)
            {
                if (!result[i].IsDefault)
                {
                    ordered.Add(result[i]);
                }
            }
            return ordered;
        }

        public static void Scan(WorkspaceInfo workspace)
        {
            if (workspace == null)
            {
                return;
            }
            workspace.Error = null;
            workspace.Bytes = 0;
            workspace.Files = 0;
            workspace.Exists = false;
            workspace.IsLinked = false;
            if (string.IsNullOrWhiteSpace(workspace.Path))
            {
                workspace.Error = "路径为空";
                return;
            }
            try
            {
                workspace.Exists = Directory.Exists(workspace.Path);
                if (!workspace.Exists)
                {
                    workspace.Error = "目录不存在";
                    return;
                }
                workspace.IsLinked = LongPathUtil.IsReparsePoint(workspace.Path);
                if (workspace.IsLinked)
                {
                    return;
                }
                DirectoryStats stats = LongPathUtil.ScanDirectory(workspace.Path);
                workspace.Bytes = stats.Bytes;
                workspace.Files = stats.Files;
                if (stats.Error != null)
                {
                    workspace.Error = stats.Error;
                }
                else if (stats.ReparsePoints > 0)
                {
                    workspace.Error = "目录中包含符号链接或目录联接，暂不支持整体搬家";
                }
            }
            catch (Exception ex)
            {
                workspace.Error = ex.Message;
            }
        }

        public static List<SlimCandidate> ScanSubdirectories(string workspacePath, out string error)
        {
            error = null;
            List<SlimCandidate> result = new List<SlimCandidate>();
            string root;
            try
            {
                root = DshEnvironment.NormalizePath(workspacePath);
            }
            catch (Exception ex)
            {
                error = "工作区路径无效：" + ex.Message;
                return result;
            }
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                error = "工作区目录不存在。";
                return result;
            }
            string[] directories;
            try
            {
                directories = Directory.GetDirectories(root);
            }
            catch (Exception ex)
            {
                error = "无法列出工作区子目录：" + ex.Message;
                return result;
            }
            for (int i = 0; i < directories.Length; i++)
            {
                SlimCandidate candidate = new SlimCandidate();
                candidate.Path = directories[i];
                candidate.Name = Path.GetFileName(directories[i].TrimEnd('\\'));
                try
                {
                    candidate.IsLinked = LongPathUtil.IsReparsePoint(candidate.Path);
                    if (candidate.IsLinked)
                    {
                        continue;
                    }
                    DirectoryStats stats = LongPathUtil.ScanDirectory(candidate.Path);
                    candidate.Bytes = stats.Bytes;
                    candidate.Files = stats.Files;
                    if (stats.Error != null)
                    {
                        candidate.Error = stats.Error;
                    }
                    else if (stats.ReparsePoints > 0)
                    {
                        candidate.Error = "包含符号链接或目录联接";
                    }
                }
                catch (Exception ex)
                {
                    candidate.Error = ex.Message;
                }
                result.Add(candidate);
            }
            result.Sort(delegate(SlimCandidate left, SlimCandidate right)
            {
                int bySize = right.Bytes.CompareTo(left.Bytes);
                if (bySize != 0)
                {
                    return bySize;
                }
                return string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
            });
            return result;
        }

        private static Dictionary<string, object> GetDictionary(Dictionary<string, object> parent, string key)
        {
            object value;
            if (parent != null && parent.TryGetValue(key, out value))
            {
                return value as Dictionary<string, object>;
            }
            return null;
        }

        private static string GetString(Dictionary<string, object> parent, string key)
        {
            object value;
            if (parent != null && parent.TryGetValue(key, out value) && value != null)
            {
                return value.ToString();
            }
            return null;
        }
    }
}
