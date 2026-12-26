using System;
using System.IO;
using System.Runtime.InteropServices;

namespace DshMover
{
    public sealed class DirectoryStats
    {
        public long Bytes;
        public int Files;
        public int Directories;
        public int ReparsePoints;
        public string Error;
    }

    /// <summary>
    /// Small Win32 helpers for paths longer than MAX_PATH. DSH runtime folders
    /// can contain deeply nested node_modules directories, so enumeration and
    /// deletion must not rely on the legacy 260-character limit.
    /// </summary>
    public static class LongPathUtil
    {
        private const uint FILE_ATTRIBUTE_DIRECTORY = 0x10;
        private const uint FILE_ATTRIBUTE_REPARSE_POINT = 0x400;
        private const uint FILE_ATTRIBUTE_READONLY = 0x01;
        private const uint FILE_ATTRIBUTE_HIDDEN = 0x02;
        private const uint FILE_ATTRIBUTE_SYSTEM = 0x04;
        private const uint FILE_ATTRIBUTE_NORMAL = 0x80;
        private const uint INVALID_FILE_ATTRIBUTES = 0xFFFFFFFF;
        private static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WIN32_FIND_DATAW
        {
            public uint dwFileAttributes;
            public uint ftCreationLow;
            public uint ftCreationHigh;
            public uint ftAccessLow;
            public uint ftAccessHigh;
            public uint ftWriteLow;
            public uint ftWriteHigh;
            public uint nFileSizeHigh;
            public uint nFileSizeLow;
            public uint dwReserved0;
            public uint dwReserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)]
            public string cAlternateFileName;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindFirstFileW(string lpFileName, out WIN32_FIND_DATAW lpFindFileData);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool FindNextFileW(IntPtr hFindFile, out WIN32_FIND_DATAW lpFindFileData);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FindClose(IntPtr hFindFile);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool RemoveDirectoryW(string lpPathName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool DeleteFileW(string lpFileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetFileAttributesW(string lpFileName, uint dwFileAttributes);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFileAttributesW(string lpFileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateDirectoryW(string lpPathName, IntPtr lpSecurityAttributes);

        public static string ToExtendedPath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return path;
            }
            if (path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal))
            {
                return path;
            }

            bool isFullyQualified = IsFullyQualified(path);
            string full = isFullyQualified ? path : Path.GetFullPath(path);
            full = full.Replace('/', '\\');
            if (full.StartsWith(@"\\", StringComparison.Ordinal))
            {
                return @"\\?\UNC\" + full.Substring(2);
            }
            return @"\\?\" + full;
        }

        private static bool IsFullyQualified(string path)
        {
            if (path.Length >= 3 &&
                char.IsLetter(path[0]) &&
                path[1] == ':' &&
                (path[2] == '\\' || path[2] == '/'))
            {
                return true;
            }
            return path.StartsWith(@"\\", StringComparison.Ordinal);
        }

        private static string Combine(string directoryLongPath, string name)
        {
            if (directoryLongPath.EndsWith("\\", StringComparison.Ordinal))
            {
                return directoryLongPath + name;
            }
            return directoryLongPath + "\\" + name;
        }

        private static ulong FileSize(WIN32_FIND_DATAW data)
        {
            return ((ulong)data.nFileSizeHigh << 32) | data.nFileSizeLow;
        }

        private static DateTime LastWriteUtc(WIN32_FIND_DATAW data)
        {
            long fileTime = ((long)data.ftWriteHigh << 32) | data.ftWriteLow;
            return DateTime.FromFileTimeUtc(fileTime);
        }

        private static string Win32Message(int code)
        {
            return "Win32 错误 " + code.ToString();
        }

        public static void CreateDirectory(string path)
        {
            string extended = ToExtendedPath(path);
            if (!CreateDirectoryW(extended, IntPtr.Zero))
            {
                int error = Marshal.GetLastWin32Error();
                // ERROR_ALREADY_EXISTS = 183
                if (error != 183)
                {
                    throw new IOException("无法创建目录（" + Win32Message(error) + "）：" + path);
                }
            }
        }

        public static bool FileExists(string path)
        {
            uint attributes = GetFileAttributesW(ToExtendedPath(path));
            return attributes != INVALID_FILE_ATTRIBUTES && (attributes & FILE_ATTRIBUTE_DIRECTORY) == 0;
        }

        public static bool DirectoryExists(string path)
        {
            uint attributes = GetFileAttributesW(ToExtendedPath(path));
            return attributes != INVALID_FILE_ATTRIBUTES && (attributes & FILE_ATTRIBUTE_DIRECTORY) != 0;
        }

        public static bool IsReparsePoint(string path)
        {
            uint attributes = GetFileAttributesW(ToExtendedPath(path));
            return attributes != INVALID_FILE_ATTRIBUTES && (attributes & FILE_ATTRIBUTE_REPARSE_POINT) != 0;
        }

        public static DirectoryStats ScanDirectory(string root)
        {
            DirectoryStats stats = new DirectoryStats();
            string full;
            try
            {
                full = Path.GetFullPath(root);
            }
            catch (Exception ex)
            {
                stats.Error = "路径无效：" + ex.Message;
                return stats;
            }

            string extended = ToExtendedPath(full);
            uint rootAttributes = GetFileAttributesW(extended);
            if (rootAttributes == INVALID_FILE_ATTRIBUTES)
            {
                stats.Error = "找不到目录或无法读取：" + full;
                return stats;
            }
            if ((rootAttributes & FILE_ATTRIBUTE_DIRECTORY) == 0)
            {
                stats.Error = "不是目录：" + full;
                return stats;
            }
            if ((rootAttributes & FILE_ATTRIBUTE_REPARSE_POINT) != 0)
            {
                stats.ReparsePoints++;
                stats.Error = "当前数据目录本身是符号链接或目录联接，当前版本不支持直接迁移。";
                return stats;
            }

            string error = null;
            ScanRecursive(extended, stats, ref error);
            stats.Error = error;
            return stats;
        }

        private static void ScanRecursive(string directoryLongPath, DirectoryStats stats, ref string error)
        {
            if (error != null)
            {
                return;
            }
            string pattern = Combine(directoryLongPath, "*");
            WIN32_FIND_DATAW data;
            IntPtr handle = FindFirstFileW(pattern, out data);
            if (handle == INVALID_HANDLE_VALUE)
            {
                int code = Marshal.GetLastWin32Error();
                if (code != 2 && code != 18)
                {
                    error = "读取目录失败（" + Win32Message(code) + "）：" + directoryLongPath;
                }
                return;
            }

            try
            {
                do
                {
                    string name = data.cFileName;
                    if (name == "." || name == "..")
                    {
                        continue;
                    }
                    bool isDirectory = (data.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) != 0;
                    bool isReparse = (data.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) != 0;
                    if (isReparse)
                    {
                        stats.ReparsePoints++;
                    }
                    string child = Combine(directoryLongPath, name);
                    if (isDirectory)
                    {
                        stats.Directories++;
                        if (!isReparse)
                        {
                            ScanRecursive(child, stats, ref error);
                            if (error != null)
                            {
                                break;
                            }
                        }
                    }
                    else
                    {
                        stats.Files++;
                        ulong size = FileSize(data);
                        if (size > (ulong)long.MaxValue - (ulong)stats.Bytes)
                        {
                            error = "目录大小超出可表示范围：" + directoryLongPath;
                            break;
                        }
                        stats.Bytes += (long)size;
                    }
                }
                while (FindNextFileW(handle, out data));

                if (error == null)
                {
                    int code = Marshal.GetLastWin32Error();
                    if (code != 18 && code != 0)
                    {
                        error = "遍历目录失败（" + Win32Message(code) + "）：" + directoryLongPath;
                    }
                }
            }
            finally
            {
                FindClose(handle);
            }
        }

        public static bool HasFileNewerThan(string root, DateTime utc, out int newerCount, out string error)
        {
            newerCount = 0;
            error = null;

            string full;
            try
            {
                full = Path.GetFullPath(root);
            }
            catch (Exception ex)
            {
                error = "路径无效：" + ex.Message;
                return false;
            }

            string extended = ToExtendedPath(full);
            uint rootAttributes = GetFileAttributesW(extended);
            if (rootAttributes == INVALID_FILE_ATTRIBUTES || (rootAttributes & FILE_ATTRIBUTE_DIRECTORY) == 0)
            {
                error = "找不到目录：" + full;
                return false;
            }
            if ((rootAttributes & FILE_ATTRIBUTE_REPARSE_POINT) != 0)
            {
                error = "目标目录本身是符号链接或目录联接。";
                return false;
            }

            bool found = false;
            HasNewerRecursive(extended, utc, ref found, out error);
            if (found)
            {
                newerCount = 1;
            }
            return found;
        }

        private static void HasNewerRecursive(string directoryLongPath, DateTime utc, ref bool found, out string error)
        {
            error = null;
            if (found)
            {
                return;
            }
            string pattern = Combine(directoryLongPath, "*");
            WIN32_FIND_DATAW data;
            IntPtr handle = FindFirstFileW(pattern, out data);
            if (handle == INVALID_HANDLE_VALUE)
            {
                int code = Marshal.GetLastWin32Error();
                if (code != 2 && code != 18)
                {
                    error = "读取目录失败（" + Win32Message(code) + "）：" + directoryLongPath;
                }
                return;
            }

            try
            {
                do
                {
                    string name = data.cFileName;
                    if (name == "." || name == "..")
                    {
                        continue;
                    }
                    bool isDirectory = (data.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) != 0;
                    bool isReparse = (data.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) != 0;
                    string child = Combine(directoryLongPath, name);
                    if (isDirectory)
                    {
                        if (!isReparse)
                        {
                            HasNewerRecursive(child, utc, ref found, out error);
                            if (error != null || found)
                            {
                                break;
                            }
                        }
                    }
                    else
                    {
                        try
                        {
                            if (LastWriteUtc(data) > utc)
                            {
                                found = true;
                                break;
                            }
                        }
                        catch (ArgumentOutOfRangeException)
                        {
                            // A malformed timestamp cannot prove that DSH wrote anything.
                        }
                    }
                }
                while (FindNextFileW(handle, out data));
            }
            finally
            {
                FindClose(handle);
            }
        }

        public static bool DeleteDirectory(string root, out string error)
        {
            error = null;
            string full;
            try
            {
                full = Path.GetFullPath(root);
            }
            catch (Exception ex)
            {
                error = "路径无效：" + ex.Message;
                return false;
            }
            if (IsRootPath(full))
            {
                error = "拒绝删除磁盘根目录。";
                return false;
            }

            string extended = ToExtendedPath(full);
            uint attributes = GetFileAttributesW(extended);
            if (attributes == INVALID_FILE_ATTRIBUTES)
            {
                error = "找不到目录：" + full;
                return false;
            }
            if ((attributes & FILE_ATTRIBUTE_DIRECTORY) == 0)
            {
                error = "目标路径不是目录：" + full;
                return false;
            }
            if ((attributes & FILE_ATTRIBUTE_REPARSE_POINT) != 0)
            {
                error = "目标目录本身是符号链接或目录联接，拒绝删除。";
                return false;
            }

            DeleteRecursive(extended, ref error);
            if (error != null)
            {
                return false;
            }
            if (!RemoveDirectoryW(extended))
            {
                int code = Marshal.GetLastWin32Error();
                if (!ClearReadOnly(extended, FILE_ATTRIBUTE_DIRECTORY) || !RemoveDirectoryW(extended))
                {
                    code = Marshal.GetLastWin32Error();
                    error = "删除目录失败（" + Win32Message(code) + "）：" + full;
                    return false;
                }
            }
            return true;
        }

        private static void DeleteRecursive(string directoryLongPath, ref string error)
        {
            if (error != null)
            {
                return;
            }
            string pattern = Combine(directoryLongPath, "*");
            WIN32_FIND_DATAW data;
            IntPtr handle = FindFirstFileW(pattern, out data);
            if (handle == INVALID_HANDLE_VALUE)
            {
                int code = Marshal.GetLastWin32Error();
                if (code != 2 && code != 18)
                {
                    error = "读取目录失败（" + Win32Message(code) + "）：" + directoryLongPath;
                }
                return;
            }

            try
            {
                do
                {
                    string name = data.cFileName;
                    if (name == "." || name == "..")
                    {
                        continue;
                    }
                    bool isDirectory = (data.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) != 0;
                    bool isReparse = (data.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) != 0;
                    string child = Combine(directoryLongPath, name);
                    if (isDirectory)
                    {
                        if (!isReparse)
                        {
                            DeleteRecursive(child, ref error);
                            if (error != null)
                            {
                                break;
                            }
                        }
                        if (!RemoveDirectoryW(child))
                        {
                            if (isReparse)
                            {
                                // Removing a junction must not descend into its target.
                                // Clearing attributes on the link itself is safe.
                                if (!ClearReadOnly(child, FILE_ATTRIBUTE_DIRECTORY) || !RemoveDirectoryW(child))
                                {
                                    error = "删除目录链接失败（" + Win32Message(Marshal.GetLastWin32Error()) + "）：" + child;
                                    break;
                                }
                            }
                            else
                            {
                                error = "删除目录失败（" + Win32Message(Marshal.GetLastWin32Error()) + "）：" + child;
                                break;
                            }
                        }
                    }
                    else
                    {
                        if (!DeleteFileW(child))
                        {
                            int code = Marshal.GetLastWin32Error();
                            if (!ClearReadOnly(child, 0) || !DeleteFileW(child))
                            {
                                code = Marshal.GetLastWin32Error();
                                error = "删除文件失败（" + Win32Message(code) + "）：" + child;
                                break;
                            }
                        }
                    }
                }
                while (FindNextFileW(handle, out data));
            }
            finally
            {
                FindClose(handle);
            }
        }

        private static bool ClearReadOnly(string longPath, uint keepAttributes)
        {
            uint attributes = GetFileAttributesW(longPath);
            if (attributes == INVALID_FILE_ATTRIBUTES)
            {
                return false;
            }
            uint clearMask = FILE_ATTRIBUTE_READONLY | FILE_ATTRIBUTE_HIDDEN | FILE_ATTRIBUTE_SYSTEM;
            uint newAttributes = attributes & ~clearMask;
            if (newAttributes == 0)
            {
                newAttributes = FILE_ATTRIBUTE_NORMAL;
            }
            if (keepAttributes != 0)
            {
                newAttributes |= keepAttributes;
            }
            return SetFileAttributesW(longPath, newAttributes);
        }

        public static bool IsRootPath(string path)
        {
            string full;
            try
            {
                full = Path.GetFullPath(path);
            }
            catch
            {
                return false;
            }
            string root = Path.GetPathRoot(full);
            if (string.IsNullOrEmpty(root))
            {
                return false;
            }
            return string.Equals(full.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }
    }
}
