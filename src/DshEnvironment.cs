using System;
using System.IO;
using System.Runtime.InteropServices;

namespace DshMover
{
    public sealed class DshHomeInfo
    {
        public string EffectivePath;
        public string Origin;
        public bool Exists;
        public bool ProcessOverrides;
        public string PersistentPath;
        public string OriginPersistent;

        public string DefaultPath;
        public string UserRawValue;
        public bool UserPresent;
        public string MachineRawValue;
        public bool MachinePresent;
        public string ProcessRawValue;
        public bool ProcessPresent;
    }

    public static class DshEnvironment
    {
        private const uint WM_SETTINGCHANGE = 0x001A;
        private const uint SMTO_ABORTIFHUNG = 0x0002;
        private static readonly IntPtr HWND_BROADCAST = new IntPtr(0xffff);

        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SendMessageTimeout(
            IntPtr hWnd,
            uint msg,
            IntPtr wParam,
            string lParam,
            uint flags,
            uint timeout,
            out IntPtr result);

        public static string DefaultHome
        {
            get
            {
                string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (string.IsNullOrWhiteSpace(profile))
                {
                    profile = Environment.GetEnvironmentVariable("USERPROFILE");
                }
                if (string.IsNullOrWhiteSpace(profile))
                {
                    throw new InvalidOperationException("无法确定当前用户的主目录。");
                }
                return NormalizePath(Path.Combine(profile, ".dsh"));
            }
        }

        public static string NormalizePath(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }
            string expanded = Environment.ExpandEnvironmentVariables(value.Trim());
            string full = Path.GetFullPath(expanded);
            string root = Path.GetPathRoot(full);
            if (!string.IsNullOrEmpty(root))
            {
                while (full.Length > root.Length &&
                       (full.EndsWith("\\", StringComparison.Ordinal) || full.EndsWith("/", StringComparison.Ordinal)))
                {
                    full = full.Substring(0, full.Length - 1);
                }
            }
            return full;
        }

        private static string SafeNormalize(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }
            try
            {
                return NormalizePath(value);
            }
            catch
            {
                return value.Trim();
            }
        }

        public static bool SamePath(string left, string right)
        {
            if (left == null || right == null)
            {
                return left == null && right == null;
            }
            try
            {
                return string.Equals(NormalizePath(left), NormalizePath(right), StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);
            }
        }

        public static bool IsSameOrSubPath(string candidate, string parent)
        {
            string childPath;
            string parentPath;
            try
            {
                childPath = NormalizePath(candidate);
                parentPath = NormalizePath(parent);
            }
            catch
            {
                return false;
            }
            if (childPath == null || parentPath == null)
            {
                return false;
            }
            if (SamePath(childPath, parentPath))
            {
                return true;
            }
            string prefix = parentPath.TrimEnd('\\') + "\\";
            return childPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        public static DshHomeInfo GetHomeInfo()
        {
            DshHomeInfo info = new DshHomeInfo();
            info.UserRawValue = Environment.GetEnvironmentVariable("DSH_HOME", EnvironmentVariableTarget.User);
            info.MachineRawValue = Environment.GetEnvironmentVariable("DSH_HOME", EnvironmentVariableTarget.Machine);
            info.ProcessRawValue = Environment.GetEnvironmentVariable("DSH_HOME");
            info.UserPresent = !string.IsNullOrWhiteSpace(info.UserRawValue);
            info.MachinePresent = !string.IsNullOrWhiteSpace(info.MachineRawValue);
            info.ProcessPresent = !string.IsNullOrWhiteSpace(info.ProcessRawValue);
            info.DefaultPath = DefaultHome;

            string userPath = info.UserPresent ? SafeNormalize(info.UserRawValue) : null;
            string machinePath = info.MachinePresent ? SafeNormalize(info.MachineRawValue) : null;
            string persistent;
            string persistentOrigin;
            if (userPath != null)
            {
                persistent = userPath;
                persistentOrigin = "用户环境变量 DSH_HOME";
            }
            else if (machinePath != null)
            {
                persistent = machinePath;
                persistentOrigin = "系统环境变量 DSH_HOME";
            }
            else
            {
                persistent = info.DefaultPath;
                persistentOrigin = "默认位置（~/.dsh）";
            }
            info.PersistentPath = persistent;
            info.OriginPersistent = persistentOrigin;

            string effective = persistent;
            string origin = persistentOrigin;
            bool processOverrides = false;
            if (info.ProcessPresent)
            {
                string processPath = SafeNormalize(info.ProcessRawValue);
                if (!SamePath(processPath, persistent))
                {
                    effective = processPath;
                    origin = "当前进程环境变量（临时覆盖）";
                    processOverrides = true;
                }
            }

            info.EffectivePath = effective;
            info.Origin = origin;
            info.ProcessOverrides = processOverrides;
            try
            {
                info.Exists = effective != null && Directory.Exists(effective);
            }
            catch
            {
                info.Exists = false;
            }
            return info;
        }

        public static string GetPersistentPath(
            out string userRaw,
            out bool userPresent,
            out string machineRaw,
            out bool machinePresent)
        {
            userRaw = Environment.GetEnvironmentVariable("DSH_HOME", EnvironmentVariableTarget.User);
            machineRaw = Environment.GetEnvironmentVariable("DSH_HOME", EnvironmentVariableTarget.Machine);
            userPresent = !string.IsNullOrWhiteSpace(userRaw);
            machinePresent = !string.IsNullOrWhiteSpace(machineRaw);

            if (userPresent)
            {
                return SafeNormalize(userRaw);
            }
            if (machinePresent)
            {
                return SafeNormalize(machineRaw);
            }
            return DefaultHome;
        }

        public static void SetUserHome(string destination)
        {
            if (string.IsNullOrWhiteSpace(destination))
            {
                throw new ArgumentException("新的 DSH_HOME 不能为空。");
            }
            string normalized = NormalizePath(destination);
            Environment.SetEnvironmentVariable("DSH_HOME", normalized, EnvironmentVariableTarget.User);
            string actual = Environment.GetEnvironmentVariable("DSH_HOME", EnvironmentVariableTarget.User);
            if (!SamePath(actual, normalized))
            {
                throw new InvalidOperationException("设置用户环境变量 DSH_HOME 后校验失败。");
            }

            // Keep this process consistent with the newly written persistent value.
            Environment.SetEnvironmentVariable("DSH_HOME", normalized);
            BroadcastEnvironmentChange();
        }

        public static void RestoreUserEnvironment(bool previousUserPresent, string previousUserValue)
        {
            if (previousUserPresent)
            {
                Environment.SetEnvironmentVariable("DSH_HOME", previousUserValue, EnvironmentVariableTarget.User);
                string actual = Environment.GetEnvironmentVariable("DSH_HOME", EnvironmentVariableTarget.User);
                if (!SamePath(actual, previousUserValue))
                {
                    throw new InvalidOperationException("恢复用户环境变量 DSH_HOME 后校验失败。");
                }
            }
            else
            {
                Environment.SetEnvironmentVariable("DSH_HOME", null, EnvironmentVariableTarget.User);
                string actual = Environment.GetEnvironmentVariable("DSH_HOME", EnvironmentVariableTarget.User);
                if (!string.IsNullOrWhiteSpace(actual))
                {
                    throw new InvalidOperationException("删除用户环境变量 DSH_HOME 后校验失败。");
                }
            }

            string userRaw;
            bool userPresent;
            string machineRaw;
            bool machinePresent;
            string persistent = GetPersistentPath(out userRaw, out userPresent, out machineRaw, out machinePresent);
            Environment.SetEnvironmentVariable("DSH_HOME", persistent);
            BroadcastEnvironmentChange();
        }

        public static void BroadcastEnvironmentChange()
        {
            try
            {
                IntPtr result;
                SendMessageTimeout(
                    HWND_BROADCAST,
                    WM_SETTINGCHANGE,
                    IntPtr.Zero,
                    "Environment",
                    SMTO_ABORTIFHUNG,
                    3000,
                    out result);
            }
            catch
            {
                // A failed broadcast is not fatal. A new logon always reloads the registry.
            }
        }

        public static long GetAvailableFreeSpace(string path)
        {
            string normalized = NormalizePath(path);
            string root = Path.GetPathRoot(normalized);
            if (string.IsNullOrEmpty(root))
            {
                throw new IOException("无法确定目标路径所在的磁盘。");
            }
            DriveInfo drive = new DriveInfo(root);
            if (!drive.IsReady)
            {
                throw new IOException("目标磁盘尚未就绪：" + root);
            }
            return drive.AvailableFreeSpace;
        }
    }
}
