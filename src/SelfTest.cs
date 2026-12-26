using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace DshMover
{
    internal static class SelfTest
    {
        private static int _failures;
        private static readonly Encoding Utf8 = new UTF8Encoding(false);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFileW(
            string fileName,
            uint desiredAccess,
            uint shareMode,
            IntPtr securityAttributes,
            uint creationDisposition,
            uint flagsAndAttributes,
            IntPtr templateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteFile(
            IntPtr file,
            byte[] buffer,
            uint numberOfBytesToWrite,
            out uint numberOfBytesWritten,
            IntPtr overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        private static void Main()
        {
            try
            {
                Console.OutputEncoding = Encoding.UTF8;
            }
            catch
            {
            }

            string root = Path.Combine(Path.GetTempPath(), "DSH-Mover-SelfTest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            MoverStorage.DataDirectory = Path.Combine(root, "mover-data");
            try
            {
                TestEnvironmentInfo(root);
                TestRestartStateAndSettings(root);
                TestScanAndCopy(root);
                TestJunctionHandling(root);
                TestOptionalMove(root);
                TestWorkspaceRegistry(root);
                TestRelocator(root);
                TestPathAudit(root);
            }
            catch (Exception ex)
            {
                _failures++;
                Console.WriteLine("FAIL unexpected exception: " + ex);
            }
            finally
            {
                TryDelete(root);
            }

            Console.WriteLine();
            if (_failures == 0)
            {
                Console.WriteLine("ALL TESTS PASSED");
                Environment.ExitCode = 0;
            }
            else
            {
                Console.WriteLine(_failures.ToString() + " TEST(S) FAILED");
                Environment.ExitCode = 1;
            }
        }

        private static void Check(bool condition, string name)
        {
            if (condition)
            {
                Console.WriteLine("PASS " + name);
            }
            else
            {
                _failures++;
                Console.WriteLine("FAIL " + name);
            }
        }

        private static void TestEnvironmentInfo(string root)
        {
            Console.WriteLine("-- environment --");
            string original = Environment.GetEnvironmentVariable("DSH_HOME");
            string processHome = Path.Combine(root, "process-home");
            try
            {
                Environment.SetEnvironmentVariable("DSH_HOME", processHome);
                DshHomeInfo info = DshEnvironment.GetHomeInfo();
                Check(info.ProcessOverrides, "temporary process DSH_HOME is detected as an override");
                Check(DshEnvironment.SamePath(info.EffectivePath, processHome), "process override becomes the effective path");
                Check(DshEnvironment.NormalizePath(processHome + "\\") == processHome, "normalize trims a trailing separator");
                Check(DshEnvironment.IsSameOrSubPath(Path.Combine(processHome, "child"), processHome), "subpath detection");
                Check(!DshEnvironment.IsSameOrSubPath(processHome + "-other", processHome), "subpath detection does not match sibling prefix");
            }
            finally
            {
                Environment.SetEnvironmentVariable("DSH_HOME", original);
            }
        }

        private static void TestScanAndCopy(string root)
        {
            Console.WriteLine("-- scan and copy --");
            string source = Path.Combine(root, "scan-source");
            string destination = Path.Combine(root, "scan-dest");
            Directory.CreateDirectory(source);

            byte[] aBytes = Utf8.GetBytes("hello");
            byte[] readOnlyBytes = Utf8.GetBytes("readonly");
            byte[] chineseBytes = Utf8.GetBytes("中文内容");
            byte[] deepBytes = new byte[1024];
            for (int i = 0; i < deepBytes.Length; i++)
            {
                deepBytes[i] = (byte)(i % 251);
            }

            string aPath = Path.Combine(source, "a.txt");
            string readOnlyPath = Path.Combine(source, "只读.txt");
            string chinesePath = Path.Combine(source, "中文 文件.txt");
            File.WriteAllBytes(aPath, aBytes);
            File.WriteAllBytes(readOnlyPath, readOnlyBytes);
            File.SetAttributes(readOnlyPath, FileAttributes.ReadOnly);
            File.WriteAllBytes(chinesePath, chineseBytes);
            Directory.CreateDirectory(Path.Combine(source, "empty-subdir"));

            String deepDirectory = source;
            for (int i = 0; i < 9; i++)
            {
                deepDirectory = Path.Combine(deepDirectory, new string((char)('d' + (i % 5)), 48) + i.ToString());
                LongPathUtil.CreateDirectory(deepDirectory);
            }
            string deepFile = Path.Combine(deepDirectory, "deep.bin");
            long expectedBytes = (long)aBytes.Length + readOnlyBytes.Length + chineseBytes.Length + deepBytes.Length;
            WriteBytesLong(deepFile, deepBytes);
            Check(deepFile.Length > 260, "fixture contains a path longer than MAX_PATH");
            Check(LongPathUtil.FileExists(deepFile), "extended-path file exists");

            DirectoryStats stats = LongPathUtil.ScanDirectory(source);
            Check(stats.Error == null, "scan source without error");
            Check(stats.Files == 4, "scan finds four files");
            Check(stats.Bytes == expectedBytes, "scan reports exact bytes");
            Check(stats.ReparsePoints == 0, "scan reports no links");

            int newerCount;
            string checkError;
            Check(!LongPathUtil.HasFileNewerThan(source, DateTime.UtcNow.AddMinutes(3), out newerCount, out checkError), "future timestamp finds no files");
            Check(checkError == null, "newer-file scan has no error");
            Check(LongPathUtil.HasFileNewerThan(source, DateTime.UtcNow.AddMinutes(-3), out newerCount, out checkError), "past timestamp finds files");

            MigrationValidation validation = DataMigrator.Validate(source, destination, stats, false);
            Check(validation.Ok && !validation.Resume, "validate an empty destination");
            Check(!DataMigrator.Validate(source, source, stats, false).Ok, "reject source equal to destination");
            Check(!DataMigrator.Validate(source, Path.Combine(source, "child"), stats, false).Ok, "reject destination inside source");

            string nonEmpty = Path.Combine(root, "non-empty");
            Directory.CreateDirectory(nonEmpty);
            File.WriteAllText(Path.Combine(nonEmpty, "other.txt"), "x");
            Check(!DataMigrator.Validate(source, nonEmpty, stats, false).Ok, "reject non-empty destination");

            string error;
            Check(DataMigrator.PrepareDestination(source, destination, out error), "prepare destination");
            Check(File.Exists(DataMigrator.PendingMarkerPath(destination)), "pending marker is written");
            validation = DataMigrator.Validate(source, destination, stats, false);
            Check(validation.Ok && validation.Resume, "pending destination is accepted as resume");

            StringBuilder log = new StringBuilder();
            Action<string> logger = delegate(string message)
            {
                log.AppendLine(message);
                Console.WriteLine("  [robocopy] " + message);
            };
            Check(DataMigrator.CopyAndVerify(source, destination, logger, out error), "copy and verify succeeds");
            if (error != null)
            {
                Console.WriteLine("  error: " + error);
            }

            string relativeDeep = deepFile.Substring(source.Length).TrimStart('\\');
            string destDeepFile = Path.Combine(destination, relativeDeep);
            Check(LongPathUtil.FileExists(destDeepFile), "deep file was copied");
            Check((File.GetAttributes(Path.Combine(destination, "只读.txt")) & FileAttributes.ReadOnly) != 0, "read-only attribute was preserved");

            File.WriteAllBytes(aPath, Utf8.GetBytes("hello changed"));
            RobocopyResult verify = DataMigrator.VerifyTree(source, destination);
            Check(verify.ExitCode != 0, "verification detects a changed source file");
            Check(DataMigrator.CopyAndVerify(source, destination, logger, out error), "copy and verify succeeds after source change");

            DataMigrator.RemovePendingMarker(destination);
            Check(!File.Exists(DataMigrator.PendingMarkerPath(destination)), "pending marker removal");
            Check(LongPathUtil.DeleteDirectory(destination, out error), "delete destination including read-only files");
            if (error != null)
            {
                Console.WriteLine("  delete error: " + error);
            }
            Check(!Directory.Exists(destination), "destination is gone");
            Check(LongPathUtil.DeleteDirectory(source, out error), "delete source including a deep path");
            if (error != null)
            {
                Console.WriteLine("  delete error: " + error);
            }
            Check(!Directory.Exists(source), "source is gone");
        }

        private static void TestRestartStateAndSettings(string root)
        {
            Console.WriteLine("-- restart state and settings --");
            DateTime boot = SystemState.GetBootTimeUtc();
            Check(boot != DateTime.MinValue && boot <= DateTime.UtcNow.AddMinutes(2), "system boot time is available");
            Check(!SystemState.HasRestartedSince(boot, SystemState.GetTickCountMilliseconds()), "same boot session is not reported as a restart");
            Check(SystemState.HasRestartedSince(boot.AddHours(-2), 0), "an older boot marker is detected as a restart");
            Check(SystemState.HasRestartedSince(DateTime.MinValue, SystemState.GetTickCountMilliseconds() + 120000), "a reset uptime counter is detected as a restart");

            MoverState state = new MoverState();
            state.HasLastMigration = true;
            state.LastSource = Path.Combine(root, "old-home");
            state.LastDestination = Path.Combine(root, "new-home");
            state.PreviousUserPresent = true;
            state.PreviousUserValue = Path.Combine(root, "old-home");
            state.MigratedAtUtc = DateTime.UtcNow;
            state.RequiresRestart = true;
            state.PendingBootTimeUtc = boot;
            state.PendingTickCount = SystemState.GetTickCountMilliseconds();
            StateStore.Save(state);
            MoverState loaded = StateStore.Load();
            Check(loaded.RequiresRestart, "restart flag round-trips");
            Check(loaded.PendingTickCount == state.PendingTickCount, "restart tick marker round-trips");
            Check(loaded.PendingBootTimeUtc == state.PendingBootTimeUtc, "restart boot time round-trips");

            MoverSettings settings = new MoverSettings();
            settings.RequireRestart = false;
            settings.ExtrasBase = Path.Combine(root, "extra-base");
            settings.SelectedExtras = "workspace,electron";
            SettingsStore.Save(settings);
            MoverSettings loadedSettings = SettingsStore.Load();
            Check(!loadedSettings.RequireRestart, "require-restart setting round-trips");
            Check(loadedSettings.ExtrasBase == settings.ExtrasBase, "extra base setting round-trips");
            Check(loadedSettings.SelectedExtras == "workspace,electron", "selected extras setting round-trips");
        }

        private static void TestJunctionHandling(string root)
        {
            Console.WriteLine("-- junction handling --");
            string linkRoot = Path.Combine(root, "link-root");
            string target = Path.Combine(root, "junction-target");
            Directory.CreateDirectory(linkRoot);
            Directory.CreateDirectory(target);
            File.WriteAllText(Path.Combine(target, "keep.txt"), "keep");
            string junction = Path.Combine(linkRoot, "junction");

            if (RunMklinkJunction(junction, target) != 0)
            {
                Console.WriteLine("SKIP could not create a test junction");
                return;
            }

            DirectoryStats stats = LongPathUtil.ScanDirectory(linkRoot);
            Check(stats.Error == null && stats.ReparsePoints > 0, "scan detects a junction");
            MigrationValidation validation = DataMigrator.Validate(linkRoot, Path.Combine(root, "junction-dest"), stats, false);
            Check(!validation.Ok, "migration refuses a source containing a junction");

            string error;
            Check(LongPathUtil.DeleteDirectory(linkRoot, out error), "delete a directory tree containing a junction");
            if (error != null)
            {
                Console.WriteLine("  delete error: " + error);
            }
            Check(!Directory.Exists(linkRoot), "link root is gone");
            Check(File.Exists(Path.Combine(target, "keep.txt")), "junction target was not deleted");
            LongPathUtil.DeleteDirectory(target, out error);
        }

        private static void TestOptionalMove(string root)
        {
            Console.WriteLine("-- optional data move --");
            string source = Path.Combine(root, "extra-source");
            string destinationBase = Path.Combine(root, "extra-base");
            Directory.CreateDirectory(source);
            byte[] bytes = Utf8.GetBytes("optional data");
            File.WriteAllBytes(Path.Combine(source, "data.txt"), bytes);
            DirectoryStats stats = LongPathUtil.ScanDirectory(source);
            Check(stats.Error == null, "scan optional source");

            OptionalDataItem item = new OptionalDataItem();
            item.Id = "test";
            item.Title = "测试附加数据";
            item.SourcePath = source;
            item.DestinationFolder = "test-extra";
            item.Exists = true;
            item.Bytes = stats.Bytes;
            item.Files = stats.Files;
            List<OptionalDataItem> selected = new List<OptionalDataItem>();
            selected.Add(item);

            ExtraPlan plan = ExtraMigrator.BuildPlan(destinationBase, selected);
            Check(plan.Ok, "optional plan validates");
            if (!plan.Ok)
            {
                Console.WriteLine("  plan error: " + plan.Error);
                return;
            }

            Action<string> logger = delegate(string message) { Console.WriteLine("  [extras] " + message); };
            ExtraMoveResult result = ExtraMigrator.MoveAll(destinationBase, selected, false, logger);
            Check(result.Success && result.Moved.Count == 1, "optional move succeeds");
            if (result.Error != null)
            {
                Console.WriteLine("  move error: " + result.Error);
            }
            Check(LongPathUtil.IsReparsePoint(source), "source became a junction");
            string destination = Path.Combine(destinationBase, "test-extra");
            Check(File.Exists(Path.Combine(destination, "data.txt")), "optional data exists at destination");
            string backup = source + ".dsh-mover-old";
            Check(Directory.Exists(backup), "optional backup is retained");
            List<ExtraMoveRecord> records = ExtraStateStore.Load();
            Check(records.Count == 1, "optional move record is saved");

            string error;
            int cleaned = ExtraMigrator.CleanBackups(logger, out error);
            Check(cleaned == 1 && error == null, "optional backup cleanup deletes backup");
            Check(!Directory.Exists(backup), "optional backup is gone");
            Check(ExtraStateStore.Load().Count == 0, "optional move record is removed");

            Check(OptionalData.RemoveJunction(source, out error), "test junction is removed");
            Check(!Directory.Exists(source), "junction link is gone");
            Check(Directory.Exists(destination), "destination remains after junction removal");
            LongPathUtil.DeleteDirectory(destination, out error);
        }

        private static void TestWorkspaceRegistry(string root)
        {
            Console.WriteLine("-- workspace registry --");
            string home = Path.Combine(root, "ws-home");
            string storages = Path.Combine(home, "storages");
            Directory.CreateDirectory(storages);
            string workspaceA = Path.Combine(root, "ws-alpha");
            string workspaceB = Path.Combine(root, "ws-beta");
            Directory.CreateDirectory(Path.Combine(workspaceA, "big"));
            Directory.CreateDirectory(Path.Combine(workspaceA, "small"));
            File.WriteAllText(Path.Combine(workspaceA, "big", "a.bin"), new string('x', 4096), Utf8);
            File.WriteAllText(Path.Combine(workspaceA, "small", "b.txt"), "b", Utf8);
            Directory.CreateDirectory(Path.Combine(workspaceB, "only"));
            string json =
                "{\"global\":{\"defaultWorkspaceId\":\"id-b\"},\"tables\":{\"workspaces\":{" +
                "\"id-a\":{\"path\":\"" + EscapeJson(workspaceA) + "\",\"title\":\"alpha\"}," +
                "\"id-b\":{\"path\":\"" + EscapeJson(workspaceB) + "\",\"title\":\"beta\"}}}}";
            File.WriteAllText(Path.Combine(storages, "workspace.json"), json, Utf8);

            string error;
            List<WorkspaceInfo> list = WorkspaceRegistry.Detect(home, out error);
            Check(error == null && list.Count == 2, "workspace registry detects registered workspaces");
            Check(list.Count == 2 && list[0].IsDefault && list[0].Title == "beta", "default workspace is listed first");
            if (list.Count == 2)
            {
                WorkspaceRegistry.Scan(list[0]);
                Check(list[0].Exists && list[0].Error == null && list[0].Files == 0, "workspace scan handles an empty workspace");
                WorkspaceRegistry.Scan(list[1]);
                Check(list[1].Exists && list[1].Error == null && list[1].Files == 2 && list[1].Bytes >= 4096, "workspace scan counts files and bytes");
                List<SlimCandidate> candidates = WorkspaceRegistry.ScanSubdirectories(workspaceA, out error);
                Check(error == null && candidates.Count == 2, "slim scan lists direct subdirectories");
                Check(candidates.Count == 2 && candidates[0].Name == "big" && candidates[1].Name == "small", "slim scan sorts by size");
            }
        }

        private static void TestRelocator(string root)
        {
            Console.WriteLine("-- workspace relocation --");
            string source = Path.Combine(root, "reloc-ws");
            Directory.CreateDirectory(Path.Combine(source, "sub"));
            File.WriteAllText(Path.Combine(source, "sub", "data.txt"), "reloc data", Utf8);
            string destinationBase = Path.Combine(root, "reloc-base");
            string destination = Path.Combine(destinationBase, "reloc-ws");
            RelocItem item = new RelocItem();
            item.Id = Relocator.RootRecordPrefix + source;
            item.Title = "测试工作区";
            item.SourcePath = source;
            item.DestinationPath = destination;
            List<RelocItem> items = new List<RelocItem>();
            items.Add(item);

            RelocPlan plan = Relocator.BuildPlan(items, new List<string>());
            Check(plan.Ok, "relocation plan validates");
            if (!plan.Ok)
            {
                Console.WriteLine("  plan error: " + plan.Error);
                return;
            }
            Action<string> logger = delegate(string message) { Console.WriteLine("  [reloc] " + message); };
            RelocStateStore store = new RelocStateStore("reloc-test.ini");
            ExtraMoveResult result = Relocator.MoveAll(items, store, false, logger);
            Check(result.Success && result.Moved.Count == 1, "relocation move succeeds");
            if (result.Error != null)
            {
                Console.WriteLine("  move error: " + result.Error);
            }
            Check(LongPathUtil.IsReparsePoint(source), "relocation source became a junction");
            Check(File.Exists(Path.Combine(destination, "sub", "data.txt")), "relocated data exists at destination");
            Check(Directory.Exists(source + ".dsh-mover-old"), "relocation backup is retained");
            Check(store.Load().Count == 1, "relocation record is saved");

            string error;
            int restored = Relocator.RollbackRecords(store, Relocator.RootRecordPrefix, logger, out error);
            Check(restored == 1 && error == null, "relocation rollback succeeds");
            Check(!LongPathUtil.IsReparsePoint(source) && Directory.Exists(source), "relocation source is a real directory again");
            Check(File.Exists(Path.Combine(source, "sub", "data.txt")), "relocation restores original data");
            Check(!Directory.Exists(destination), "relocation rollback removes the moved copy");
            Check(store.Load().Count == 0, "relocation record is removed after rollback");

            RelocItem nested = new RelocItem();
            nested.Id = "bad";
            nested.SourcePath = source;
            nested.DestinationPath = Path.Combine(source, "nested");
            List<RelocItem> badItems = new List<RelocItem>();
            badItems.Add(nested);
            RelocPlan badPlan = Relocator.BuildPlan(badItems, new List<string>());
            Check(!badPlan.Ok, "relocation rejects a destination inside the source");
        }

        private static void TestPathAudit(string root)
        {
            Console.WriteLine("-- path audit --");
            string home = Path.Combine(root, "audit-home");
            string profiles = Path.Combine(home, "profiles", "desktop");
            Directory.CreateDirectory(profiles);
            string oldPath = Path.Combine(root, "old-home");
            string newPath = Path.Combine(root, "new-home");
            string oldDouble = oldPath.Replace("\\", "\\\\");
            string newDouble = newPath.Replace("\\", "\\\\");
            string configFile = Path.Combine(profiles, "cordis.patch.yml");
            File.WriteAllText(configFile, "bridge:\n  command: '" + oldDouble + "\\bin\\tool.exe'\n", Utf8);

            string error;
            List<PathHit> hits = PathAudit.FindHits(home, oldPath, newPath, out error);
            Check(error == null && hits.Count == 1, "path audit finds a doubled-backslash reference");
            int count;
            string replaced = PathAudit.ReplaceVariants(
                "a=" + oldPath + "\\x; b=" + oldPath.Replace("\\", "/") + "/y",
                oldPath,
                newPath,
                out count);
            Check(count == 2 && replaced.Contains(newPath) && replaced.Contains(newPath.Replace("\\", "/")),
                "path audit replaces single and forward-slash variants");

            Action<string> logger = delegate(string message) { Console.WriteLine("  [audit] " + message); };
            PathFixResult fix = PathAudit.ApplyFixes(hits, oldPath, newPath, logger);
            Check(fix.Success && fix.FilesChanged == 1 && fix.Replacements == 1, "path audit fix rewrites a config file");
            Check(fix.Backups.Count == 1 && File.Exists(fix.Backups[0]), "path audit keeps a backup copy");
            string after = File.ReadAllText(configFile, Utf8);
            Check(after.Contains(newDouble) && !after.Contains(oldDouble), "config now points at the new path");
            List<PathHit> hitsAfter = PathAudit.FindHits(home, oldPath, newPath, out error);
            Check(error == null && hitsAfter.Count == 0, "path audit reports no remaining references");
        }

        private static string EscapeJson(string value)
        {
            return value.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        private static int RunMklinkJunction(string junction, string target)
        {
            ProcessStartInfo startInfo = new ProcessStartInfo();
            startInfo.FileName = "cmd.exe";
            startInfo.Arguments = "/c mklink /J \"" + junction + "\" \"" + target + "\"";
            startInfo.UseShellExecute = false;
            startInfo.CreateNoWindow = true;
            startInfo.RedirectStandardOutput = true;
            startInfo.RedirectStandardError = true;
            using (Process process = Process.Start(startInfo))
            {
                process.StandardOutput.ReadToEnd();
                process.StandardError.ReadToEnd();
                process.WaitForExit();
                return process.ExitCode;
            }
        }

        private static void WriteBytesLong(string path, byte[] bytes)
        {
            string extended = LongPathUtil.ToExtendedPath(path);
            IntPtr handle = CreateFileW(extended, 0x40000000, 0, IntPtr.Zero, 2, 0x80, IntPtr.Zero);
            if (handle == new IntPtr(-1))
            {
                throw new IOException("CreateFileW failed: Win32 " + Marshal.GetLastWin32Error());
            }
            try
            {
                uint written;
                if (!WriteFile(handle, bytes, (uint)bytes.Length, out written, IntPtr.Zero) || written != (uint)bytes.Length)
                {
                    throw new IOException("WriteFile failed: Win32 " + Marshal.GetLastWin32Error());
                }
            }
            finally
            {
                CloseHandle(handle);
            }
        }

        private static void TryDelete(string path)
        {
            string error;
            if (!LongPathUtil.DeleteDirectory(path, out error))
            {
                try
                {
                    Directory.Delete(path, true);
                }
                catch
                {
                }
                Console.WriteLine("WARN test temp cleanup: " + error);
            }
        }
    }
}
