using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DshMover
{
    /// <summary>
    /// Higher-level integration checks for DSH-Mover 0.2.0.
    /// The test build substitutes a controllable DshProcesses implementation so
    /// that the real migration path can be exercised while this DSH session is
    /// still running. The user's persistent DSH_HOME is restored in a finally
    /// block, and every file the test creates lives under its own temp folder.
    /// </summary>
    internal static class IntegrationTest
    {
        private static int _failures;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        private static string _root;
        private static string _source;
        private static string _destination;
        private static MainForm _form;
        private static string _originalUser;
        private static string _originalProcess;
        private static readonly List<string> _testJunctions = new List<string>();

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

        [STAThread]
        private static int Main()
        {
            try
            {
                Console.OutputEncoding = Encoding.UTF8;
            }
            catch
            {
            }

            _originalUser = Environment.GetEnvironmentVariable("DSH_HOME", EnvironmentVariableTarget.User);
            _originalProcess = Environment.GetEnvironmentVariable("DSH_HOME");
            _root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "integration-" + Guid.NewGuid().ToString("N"));
            bool canWriteUserEnvironment = ProbeUserEnvironment();

            try
            {
                Directory.CreateDirectory(_root);
                MoverStorage.DataDirectory = Path.Combine(_root, "mover-state");
                Environment.SetEnvironmentVariable("DSH_TEST_SIMULATE_DSH_RUNNING", "0");
                SetupFixture();
                if (canWriteUserEnvironment)
                {
                    Environment.SetEnvironmentVariable("DSH_HOME", null);
                    Environment.SetEnvironmentVariable("DSH_HOME", _source, EnvironmentVariableTarget.User);
                    DshEnvironment.BroadcastEnvironmentChange();

                    DshHomeInfo info = DshEnvironment.GetHomeInfo();
                    Check(info.UserPresent && DshEnvironment.SamePath(info.UserRawValue, _source),
                        "fixture DSH_HOME is the persistent test source");
                    Check(!info.ProcessOverrides && DshEnvironment.SamePath(info.EffectivePath, _source),
                        "test source is the effective DSH_HOME");

                    _form = new MainForm();
                    TestMigration();
                    TestRunningGuard();
                    TestExtraDataMove();
                    TestRestartDialog();
                    TestRestartLockUi();
                    TestRestartResolution();
                }
                else
                {
                    Console.WriteLine("SKIP persistent DSH_HOME checks: user environment registry access is not available in this environment.");
                    Environment.SetEnvironmentVariable("DSH_HOME", _source);
                    DshEnvironment.BroadcastEnvironmentChange();
                    _form = new MainForm();
                    TestWorkspaceAndAuditPages();
                }
            }
            catch (Exception ex)
            {
                _failures++;
                Console.WriteLine("FAIL unexpected exception: " + ex);
            }
            finally
            {
                try
                {
                    Environment.SetEnvironmentVariable("DSH_TEST_SIMULATE_DSH_RUNNING", null);
                    Environment.SetEnvironmentVariable("DSH_HOME", _originalProcess);
                    if (canWriteUserEnvironment)
                    {
                        Environment.SetEnvironmentVariable("DSH_HOME", _originalUser, EnvironmentVariableTarget.User);
                        DshEnvironment.BroadcastEnvironmentChange();

                        string restoredUser = Environment.GetEnvironmentVariable("DSH_HOME", EnvironmentVariableTarget.User);
                        string restoredProcess = Environment.GetEnvironmentVariable("DSH_HOME");
                        Check((restoredUser ?? "") == (_originalUser ?? ""), "user DSH_HOME is restored");
                        Check((restoredProcess ?? "") == (_originalProcess ?? ""), "process DSH_HOME is restored");
                        DshHomeInfo restored = DshEnvironment.GetHomeInfo();
                        Check(!restored.ProcessOverrides, "restored process and persistent DSH_HOME agree");
                    }
                    else
                    {
                        Check((Environment.GetEnvironmentVariable("DSH_HOME") ?? "") == (_originalProcess ?? ""),
                            "process DSH_HOME is restored");
                    }
                }
                catch (Exception ex)
                {
                    _failures++;
                    Console.WriteLine("FAIL restoring DSH_HOME: " + ex);
                }

                if (_form != null)
                {
                    try
                    {
                        _form.Dispose();
                    }
                    catch
                    {
                    }
                    _form = null;
                }

                for (int i = 0; i < _testJunctions.Count; i++)
                {
                    string error;
                    OptionalData.RemoveJunction(_testJunctions[i], out error);
                }
                _testJunctions.Clear();

                string cleanupError;
                if (!LongPathUtil.DeleteDirectory(_root, out cleanupError))
                {
                    _failures++;
                    Console.WriteLine("FAIL integration temp cleanup: " + cleanupError);
                }
            }

            Console.WriteLine();
            if (_failures == 0)
            {
                Console.WriteLine("INTEGRATION TESTS PASSED");
                Environment.ExitCode = 0;
            }
            else
            {
                Console.WriteLine(_failures.ToString() + " INTEGRATION TEST(S) FAILED");
                Environment.ExitCode = 1;
            }
            return Environment.ExitCode;
        }

        private static void SetupFixture()
        {
            _source = Path.Combine(_root, "source data");
            _destination = Path.Combine(_root, "destination folder", "DSH Home 新");
            LongPathUtil.CreateDirectory(_source);
            Directory.CreateDirectory(Path.Combine(_source, "empty-subdir"));

            File.WriteAllBytes(Path.Combine(_source, "a.txt"), Utf8.GetBytes("hello world"));
            string readOnly = Path.Combine(_source, "只读.txt");
            File.WriteAllBytes(readOnly, Utf8.GetBytes("readonly content"));
            File.SetAttributes(readOnly, FileAttributes.ReadOnly);
            File.WriteAllBytes(Path.Combine(_source, "中文 文件.txt"), Utf8.GetBytes("中文内容"));

            string hidden = Path.Combine(_source, ".hidden.txt");
            File.WriteAllBytes(hidden, Utf8.GetBytes("hidden content"));
            File.SetAttributes(hidden, FileAttributes.Hidden);

            DateTime stamp = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(Path.Combine(_source, "a.txt"), stamp);

            string deep = _source;
            for (int i = 0; i < 9; i++)
            {
                deep = Path.Combine(deep, new string((char)('a' + (i % 5)), 48) + i.ToString());
                LongPathUtil.CreateDirectory(deep);
            }
            string deepFile = Path.Combine(deep, "deep.bin");
            byte[] deepBytes = new byte[4096];
            for (int i = 0; i < deepBytes.Length; i++)
            {
                deepBytes[i] = (byte)(i % 251);
            }
            WriteBytesLong(deepFile, deepBytes);
            Check(deepFile.Length > 260, "fixture contains a path longer than MAX_PATH");

            DirectoryStats stats = LongPathUtil.ScanDirectory(_source);
            Check(stats.Error == null && stats.Files == 5 && stats.ReparsePoints == 0,
                "fixture has five ordinary files and no links");
        }

        private static void TestMigration()
        {
            Console.WriteLine("-- migration through MainForm.ExecuteMigrationSync --");
            StringBuilder log = new StringBuilder();
            MigrationOutcome outcome = InvokeMigration(_form, _source, _destination, true, log, "migration");
            Check(outcome.Success, "migration succeeds end to end");
            if (!outcome.Success)
            {
                Console.WriteLine("  error: " + outcome.Error);
                return;
            }

            string currentUser = Environment.GetEnvironmentVariable("DSH_HOME", EnvironmentVariableTarget.User);
            Check(DshEnvironment.SamePath(currentUser, _destination), "migration writes the new persistent DSH_HOME");
            Check(DshEnvironment.SamePath(Environment.GetEnvironmentVariable("DSH_HOME"), _destination),
                "migration updates this process's DSH_HOME");

            DirectoryStats original = LongPathUtil.ScanDirectory(_source);
            DirectoryStats moved = LongPathUtil.ScanDirectory(_destination);
            Check(Directory.Exists(_source) && original.Error == null && original.Files == 5,
                "old DSH_HOME is retained unchanged");
            Check(moved.Error == null && moved.Files == 5 && moved.Bytes == original.Bytes,
                "new DSH_HOME has the same file count and byte count");
            Check(Directory.Exists(Path.Combine(_destination, "empty-subdir")), "empty subdirectory exists in the copy");
            Check(File.Exists(Path.Combine(_destination, "中文 文件.txt")), "non-ASCII file name is copied");
            Check(Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(_destination, "a.txt"))) == "hello world",
                "normal file content matches");
            Check(File.GetLastWriteTimeUtc(Path.Combine(_destination, "a.txt")) ==
                new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc), "file write time is preserved");
            Check((File.GetAttributes(Path.Combine(_destination, "只读.txt")) & FileAttributes.ReadOnly) != 0,
                "read-only attribute is preserved");
            Check((File.GetAttributes(Path.Combine(_destination, ".hidden.txt")) & FileAttributes.Hidden) != 0,
                "hidden attribute is preserved");

            string deepSourceRoot = _source;
            for (int i = 0; i < 9; i++)
            {
                deepSourceRoot = Path.Combine(deepSourceRoot, new string((char)('a' + (i % 5)), 48) + i.ToString());
            }
            string destDeep = _destination + Path.Combine(deepSourceRoot, "deep.bin").Substring(_source.Length);
            Check(LongPathUtil.FileExists(destDeep), "deep file is copied under its long path");
            Check(!File.Exists(DataMigrator.PendingMarkerPath(_destination)), "pending marker is removed after success");

            MoverState state = StateStore.Load();
            Check(state.HasLastMigration, "migration record is saved");
            Check(DshEnvironment.SamePath(state.LastSource, _source), "migration record keeps the old path");
            Check(DshEnvironment.SamePath(state.LastDestination, _destination), "migration record keeps the new path");
            Check(state.PreviousUserPresent && DshEnvironment.SamePath(state.PreviousUserValue, _source),
                "previous user environment value is recorded");
            Check(state.RequiresRestart, "restart is required after migration");
            Check(state.PendingBootTimeUtc != DateTime.MinValue && state.PendingBootTimeUtc <= DateTime.UtcNow.AddMinutes(1),
                "restart check has the current boot time");
            Check(state.PendingTickCount > 0, "restart check has an uptime marker");
            Check(log.ToString().IndexOf("校验通过", StringComparison.Ordinal) >= 0, "log records successful verification");
        }

        private static void TestRunningGuard()
        {
            Console.WriteLine("-- DSH running safety gate --");
            Environment.SetEnvironmentVariable("DSH_TEST_SIMULATE_DSH_RUNNING", "1");
            string blockedDestination = Path.Combine(_root, "blocked destination");
            MoverState before = StateStore.Load();

            MigrationOutcome blocked = InvokeMigration(_form, _destination, blockedDestination, true, new StringBuilder(), null);
            Check(!blocked.Success, "migration is refused while DSH is reported running");
            Check(blocked.Error != null && blocked.Error.IndexOf("正在运行", StringComparison.Ordinal) >= 0,
                "the refusal explains that DSH is running");
            Check(!Directory.Exists(blockedDestination), "refused migration creates no destination");
            Check(DshEnvironment.SamePath(Environment.GetEnvironmentVariable("DSH_HOME", EnvironmentVariableTarget.User), _destination),
                "refused migration leaves DSH_HOME unchanged");
            MoverState after = StateStore.Load();
            Check(after.RequiresRestart == before.RequiresRestart && after.PendingTickCount == before.PendingTickCount,
                "refused migration leaves the restart record unchanged");
            Environment.SetEnvironmentVariable("DSH_TEST_SIMULATE_DSH_RUNNING", "0");
        }

        private static void TestExtraDataMove()
        {
            Console.WriteLine("-- extra data move and backup cleanup --");
            string electronSource = Path.Combine(_root, "extra-electron");
            string updaterSource = Path.Combine(_root, "extra-updater");
            LongPathUtil.CreateDirectory(electronSource);
            LongPathUtil.CreateDirectory(Path.Combine(electronSource, "Local Storage"));
            LongPathUtil.CreateDirectory(updaterSource);
            File.WriteAllBytes(Path.Combine(electronSource, "Local Storage", "state.txt"), Utf8.GetBytes("window state"));
            File.WriteAllBytes(Path.Combine(electronSource, "Cookies"), Utf8.GetBytes("cookie data"));
            File.WriteAllBytes(Path.Combine(updaterSource, "update.bin"), new byte[200000]);

            List<OptionalDataItem> items = new List<OptionalDataItem>();
            items.Add(MakeExtra("electron", "桌面端用户数据", electronSource, "dsh-desktop"));
            items.Add(MakeExtra("updater", "更新缓存", updaterSource, "dsh-desktop-updater"));

            string basePath = Path.Combine(_root, "extra target");
            StringBuilder log = new StringBuilder();
            Environment.SetEnvironmentVariable("DSH_TEST_SIMULATE_DSH_RUNNING", "1");
            ExtraMoveResult blocked = ExtraMigrator.MoveAll(basePath, items, true, new TestLog(log, "extras-blocked").Write);
            Check(!blocked.Success && blocked.Error != null && blocked.Error.IndexOf("正在运行", StringComparison.Ordinal) >= 0,
                "extra data move is refused while DSH is reported running");
            Check(!Directory.Exists(basePath), "refused extra move creates no target folder");
            Check(!LongPathUtil.IsReparsePoint(electronSource) && Directory.Exists(electronSource),
                "refused extra move leaves the source in place");
            Environment.SetEnvironmentVariable("DSH_TEST_SIMULATE_DSH_RUNNING", "0");

            ExtraMoveResult moved = ExtraMigrator.MoveAll(basePath, items, true, new TestLog(log, "extras").Write);
            Check(moved.Success && moved.Moved.Count == 2, "two extra data items move successfully");
            if (!moved.Success)
            {
                Console.WriteLine("  error: " + moved.Error);
                return;
            }
            Check(ExtraStateStore.Load().Count == 2, "two extra move records are saved");
            for (int i = 0; i < items.Count; i++)
            {
                OptionalDataItem item = items[i];
                string destination = Path.Combine(basePath, item.DestinationFolder);
                string backup = item.SourcePath + ".dsh-mover-old";
                _testJunctions.Add(item.SourcePath);
                Check(LongPathUtil.IsReparsePoint(item.SourcePath), "extra source becomes a junction: " + item.Id);
                Check(Directory.Exists(destination), "extra destination exists: " + item.Id);
                Check(Directory.Exists(backup), "extra backup is retained: " + item.Id);
                Check(LongPathUtil.DirectoryExists(destination), "extra destination is readable: " + item.Id);
            }
            string electronLink = Path.Combine(electronSource, "Local Storage", "state.txt");
            Check(File.Exists(electronLink) && Encoding.UTF8.GetString(File.ReadAllBytes(electronLink)) == "window state",
                "DSH paths keep reading the moved data through the junction");

            string cleanError;
            int cleaned = ExtraMigrator.CleanBackups(new TestLog(log, "extras-clean").Write, out cleanError);
            Check(cleaned == 2 && cleanError == null, "backup cleanup removes both old backups");
            Check(ExtraStateStore.Load().Count == 0, "backup cleanup clears the move records");
            for (int i = 0; i < items.Count; i++)
            {
                OptionalDataItem item = items[i];
                Check(!Directory.Exists(item.SourcePath + ".dsh-mover-old"), "extra backup is gone: " + item.Id);
                Check(LongPathUtil.IsReparsePoint(item.SourcePath), "junction remains after backup cleanup: " + item.Id);
                Check(Directory.Exists(Path.Combine(basePath, item.DestinationFolder)),
                    "moved extra data remains after backup cleanup: " + item.Id);
            }
            Check(File.Exists(electronLink), "files remain readable after backup cleanup");

            for (int i = 0; i < items.Count; i++)
            {
                string error;
                bool removed = OptionalData.RemoveJunction(items[i].SourcePath, out error);
                Check(removed, "test junction is removed: " + items[i].Id);
                Check(Directory.Exists(Path.Combine(basePath, items[i].DestinationFolder)),
                    "removing the test junction leaves the moved data intact: " + items[i].Id);
                _testJunctions.Remove(items[i].SourcePath);
            }
        }

        private static OptionalDataItem MakeExtra(string id, string title, string source, string folder)
        {
            DirectoryStats stats = LongPathUtil.ScanDirectory(source);
            OptionalDataItem item = new OptionalDataItem();
            item.Id = id;
            item.Title = title;
            item.SourcePath = source;
            item.DestinationFolder = folder;
            item.Kind = id;
            item.Exists = true;
            item.IsLinked = false;
            item.Bytes = stats.Bytes;
            item.Files = stats.Files;
            return item;
        }

        private static void TestRestartLockUi()
        {
            Console.WriteLine("-- restart requirement locks the real MainForm controls --");
            SetField("_runningCount", 0);
            SetField("_home", DshEnvironment.GetHomeInfo());
            SetField("_sourceStats", LongPathUtil.ScanDirectory(_destination));
            SetField("_statsPath", _destination);

            MoverSettings settings = GetField<MoverSettings>("_settings");
            settings.SelectedExtras = "electron,updater";
            List<OptionalDataItem> extras = new List<OptionalDataItem>();
            extras.Add(MakeFakeExtra("electron", Path.Combine(_root, "ui-electron"), "dsh-desktop"));
            extras.Add(MakeFakeExtra("updater", Path.Combine(_root, "ui-updater"), "dsh-desktop-updater"));
            SetField("_extras", extras);
            SetField("_extraRecords", new List<ExtraMoveRecord>());
            InvokePrivate("UpdateExtraRows");

            MoverState state = StateStore.Load();
            Check(state.RequiresRestart, "restart record is still pending before the UI test");
            SetField("_state", state);
            InvokePrivate("UpdateAlert");
            InvokePrivate("UpdateSidebarStatus");
            InvokePrivate("UpdateIdleStatus");
            InvokePrivate("RefreshButtonStates");

            Check(LabelText("_alertTitle") == "需要重启电脑", "alert card shows the restart requirement");
            Check(LabelText("_statusLabel") == "需要重启电脑", "bottom status shows the restart requirement");
            Check(LabelText("_sidebarPendingLabel") == "需要重启电脑", "sidebar pending label shows the restart requirement");
            Check(InternalVisible((Control)GetField("_sidebarPendingLabel")), "sidebar pending label is visible");
            Check(InternalVisible((Control)GetField("_alertRestartButton")), "the immediate restart button is visible");
            Check(((Control)GetField("_alertRestartButton")).Enabled, "the immediate restart button is enabled");
            Check(!((Control)GetField("_btnMigrate")).Enabled, "primary migration is locked before restart");
            Check(!((Control)GetField("_btnRestore")).Enabled, "restore is locked before restart");
            Check(!((Control)GetField("_btnClean")).Enabled, "old-home cleanup is locked before restart");
            Check(!((Control)GetField("_btnMoveExtras")).Enabled, "extra data move is locked before restart");
            Check(!((Control)GetField("_btnCleanExtras")).Enabled, "extra backup cleanup is locked before restart");
            Check(!((Control)GetField("_chkRequireRestart")).Enabled, "restart setting is locked before restart");
            Check(!((Control)GetField("_extrasBaseBox")).Enabled, "extra base path is locked before restart");
            Dictionary<string, ExtraRowControls> rows = GetField<Dictionary<string, ExtraRowControls>>("_extraRows");
            Check(!rows["electron"].Check.Enabled && !rows["updater"].Check.Enabled,
                "extra data checkboxes are locked before restart");

            SetField("_runningCount", 12);
            InvokePrivate("UpdateAlert");
            InvokePrivate("UpdateSidebarStatus");
            InvokePrivate("UpdateIdleStatus");
            Check(LabelText("_alertTitle") == "需要重启电脑", "restart alert stays visible while DSH is running");
            Check(LabelText("_sidebarPendingLabel") == "需要重启电脑" &&
                InternalVisible((Control)GetField("_sidebarPendingLabel")),
                "sidebar restart prompt stays visible while DSH is running");
            Check(LabelText("_sidebarStatusLabel").IndexOf("运行中", StringComparison.Ordinal) >= 0,
                "sidebar still reports running DSH processes");
            Check(LabelText("_statusLabel") == "需要重启电脑", "bottom status keeps the restart requirement");

            state = StateStore.Load();
            state.RequiresRestart = false;
            SetField("_state", state);
            SetField("_runningCount", 0);
            InvokePrivate("UpdateAlert");
            InvokePrivate("UpdateSidebarStatus");
            InvokePrivate("UpdateIdleStatus");
            InvokePrivate("RefreshButtonStates");

            Check(LabelText("_alertTitle") == "准备就绪", "alert card clears after the restart requirement is gone");
            Check(LabelText("_statusLabel") == "就绪", "bottom status is ready after the restart requirement is gone");
            Check(!InternalVisible((Control)GetField("_sidebarPendingLabel")), "sidebar pending label hides after restart");
            Check(((Control)GetField("_btnMigrate")).Enabled, "primary migration is enabled after restart");
            Check(((Control)GetField("_btnRestore")).Enabled, "restore is enabled after restart");
            Check(((Control)GetField("_btnClean")).Enabled, "old-home cleanup is enabled after restart");
            Check(((Control)GetField("_chkRequireRestart")).Enabled, "restart setting is enabled after restart");
            Check(rows["electron"].Check.Enabled && rows["updater"].Check.Enabled,
                "extra data checkboxes are enabled after restart");

            SetField("_state", StateStore.Load());
        }

        private static void TestRestartDialog()
        {
            Console.WriteLine("-- restart prompt dialog --");
            const string message = "迁移完成，数据已复制并通过校验。必须重启电脑。";
            const string detail = "新的位置：E:\\test\\new-home";
            using (RestartRequiredDialog later = new RestartRequiredDialog(message, detail))
            {
                Check(later.Text == "需要重启电脑", "restart dialog title is correct");
                Check(DialogFieldText(later, "_messageLabel") == message, "restart dialog shows the migration message");
                Check(DialogFieldText(later, "_detailLabel") == detail, "restart dialog shows the destination detail");
                Check(DialogFieldText(later, "_btnRestart") == "立即重启", "restart dialog has the immediate restart button");
                Check(DialogFieldText(later, "_btnLater") == "稍后重启", "restart dialog has the later button");
                Check(later.AcceptButton == DialogField<Control>(later, "_btnLater"),
                    "Enter is a safe default on the restart dialog");
                InvokeDialogAction(later, "BtnLater_Click");
                Check(!later.RestartNow, "the later button does not request a restart");
            }

            using (RestartRequiredDialog now = new RestartRequiredDialog(message, detail))
            {
                InvokeDialogAction(now, "BtnRestart_Click");
                Check(now.RestartNow, "the immediate button requests a restart");
            }
        }

        private static string DialogFieldText(object dialog, string name)
        {
            Control control = DialogField<Control>(dialog, name);
            return control == null ? null : control.Text;
        }

        private static T DialogField<T>(object dialog, string name)
        {
            FieldInfo field = dialog.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null)
            {
                throw new InvalidOperationException("RestartRequiredDialog field was not found: " + name);
            }
            return (T)field.GetValue(dialog);
        }

        private static void InvokeDialogAction(object dialog, string methodName)
        {
            MethodInfo method = dialog.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            if (method == null)
            {
                throw new InvalidOperationException("RestartRequiredDialog method was not found: " + methodName);
            }
            method.Invoke(dialog, new object[] { dialog, EventArgs.Empty });
        }

        private static OptionalDataItem MakeFakeExtra(string id, string source, string folder)
        {
            OptionalDataItem item = new OptionalDataItem();
            item.Id = id;
            item.Title = id;
            item.SourcePath = source;
            item.DestinationFolder = folder;
            item.Exists = true;
            item.IsLinked = false;
            item.Bytes = 1024;
            item.Files = 1;
            return item;
        }

        private static void TestRestartResolution()
        {
            Console.WriteLine("-- restart resolution in MainForm --");
            MoverState state = StateStore.Load();
            state.RequiresRestart = true;
            state.PendingBootTimeUtc = SystemState.GetBootTimeUtc();
            state.PendingTickCount = SystemState.GetTickCountMilliseconds();
            StateStore.Save(state);
            SetField("_state", StateStore.Load());
            InvokePrivate("ResolveRestartState");
            Check(((MoverState)GetField("_state")).RequiresRestart, "same boot session keeps the restart lock");
            Check(StateStore.Load().RequiresRestart, "same boot session keeps the restart flag on disk");

            state = StateStore.Load();
            state.PendingBootTimeUtc = SystemState.GetBootTimeUtc().AddMinutes(-5);
            state.PendingTickCount = SystemState.GetTickCountMilliseconds();
            StateStore.Save(state);
            SetField("_state", StateStore.Load());
            InvokePrivate("ResolveRestartState");
            MoverState resolved = (MoverState)GetField("_state");
            Check(!resolved.RequiresRestart, "a later boot time clears the restart lock");
            Check(!StateStore.Load().RequiresRestart, "the cleared restart flag is saved");
            Check(resolved.PendingBootTimeUtc == DateTime.MinValue && resolved.PendingTickCount == 0,
                "clearing the lock resets its boot markers");
        }

        private static MigrationOutcome InvokeMigration(
            MainForm form,
            string source,
            string destination,
            bool requireRestart,
            StringBuilder log,
            string logPrefix)
        {
            Action<string> logger = null;
            if (!string.IsNullOrEmpty(logPrefix))
            {
                logger = new TestLog(log, logPrefix).Write;
            }
            else
            {
                logger = delegate(string message) { log.AppendLine(message); };
            }
            Action<string, Color> status = delegate(string text, Color color)
            {
                if (!string.IsNullOrEmpty(logPrefix))
                {
                    Console.WriteLine("  [" + logPrefix + "-status] " + text);
                }
            };
            MethodInfo method = typeof(MainForm).GetMethod(
                "ExecuteMigrationSync",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (method == null)
            {
                throw new InvalidOperationException("ExecuteMigrationSync was not found.");
            }
            try
            {
                return (MigrationOutcome)method.Invoke(
                    form,
                    new object[] { source, destination, requireRestart, logger, status });
            }
            catch (TargetInvocationException ex)
            {
                if (ex.InnerException != null)
                {
                    throw ex.InnerException;
                }
                throw;
            }
        }

        private sealed class TestLog
        {
            private readonly StringBuilder _builder;
            private readonly string _prefix;

            public TestLog(StringBuilder builder, string prefix)
            {
                _builder = builder;
                _prefix = prefix;
            }

            public void Write(string message)
            {
                _builder.AppendLine(message);
                Console.WriteLine("  [" + _prefix + "] " + message);
            }
        }

        private static bool ProbeUserEnvironment()
        {
            try
            {
                Environment.SetEnvironmentVariable("DSH_MOVER_TEST_PROBE", "1", EnvironmentVariableTarget.User);
                Environment.SetEnvironmentVariable("DSH_MOVER_TEST_PROBE", null, EnvironmentVariableTarget.User);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void TestWorkspaceAndAuditPages()
        {
            Console.WriteLine("-- workspace and path audit pages --");
            string workspace = Path.Combine(_root, "ui-workspace");
            Directory.CreateDirectory(Path.Combine(workspace, "junk"));
            File.WriteAllText(Path.Combine(workspace, "junk", "big.txt"), new string('z', 2048), Utf8);
            string storages = Path.Combine(_source, "storages");
            Directory.CreateDirectory(storages);
            string workspaceJson =
                "{\"global\":{\"defaultWorkspaceId\":\"ws-1\"},\"tables\":{\"workspaces\":{" +
                "\"ws-1\":{\"path\":\"" + workspace.Replace("\\", "\\\\") + "\",\"title\":\"ui-workspace\"}}}}";
            File.WriteAllText(Path.Combine(storages, "workspace.json"), workspaceJson, Utf8);

            Check(GetField("_pageWorkspaces") != null, "workspaces page is built");
            Check(GetField("_navWorkspaces") != null, "workspaces navigation item is built");
            Check(GetField("_pagePathAudit") != null, "path audit page is built");
            Check(GetField("_navPathAudit") != null, "path audit navigation item is built");
            ComboBox combo = GetField<ComboBox>("_wsCombo");
            TextBox baseBox = GetField<TextBox>("_wsBaseBox");
            TextBox slimBox = GetField<TextBox>("_wsSlimBox");
            Check(combo != null && baseBox != null && slimBox != null, "workspace page controls are created");
            Check(baseBox.Text.Length > 0 && slimBox.Text.Length > 0, "workspace destination defaults are filled");
            ListView slimList = GetField<ListView>("_wsSlimList");
            Check(slimList != null && slimList.CheckBoxes && slimList.Columns.Count == 4, "slim list is a checked details view");
            ListView auditList = GetField<ListView>("_auditList");
            Check(auditList != null && auditList.CheckBoxes && auditList.Columns.Count == 3, "path audit list is a checked details view");

            // Drive the synchronous population and refresh paths. The async
            // event handlers need a WinForms message loop, which this console
            // test host does not run.
            string detectError;
            List<WorkspaceInfo> detected = WorkspaceRegistry.Detect(_source, out detectError);
            SetField("_wsItems", detected);
            SetField("_loadingWorkspaces", true);
            combo.Items.Clear();
            foreach (WorkspaceInfo item in detected)
            {
                combo.Items.Add(item.DisplayName);
            }
            if (detected.Count > 0)
            {
                combo.SelectedIndex = 0;
            }
            SetField("_loadingWorkspaces", false);
            Check(detectError == null && detected.Count == 1 && combo.Items.Count == 1 && combo.SelectedIndex == 0,
                "workspace page lists a registered workspace");
            if (detected.Count == 1)
            {
                WorkspaceRegistry.Scan(detected[0]);
                InvokePrivate("SetWorkspaceInfoText", detected[0], false);
                Label infoLabel = GetField<Label>("_wsInfoLabel");
                Check(infoLabel.Text.Contains("路径：") && !infoLabel.Text.Contains("正在检查"),
                    "workspace page shows scanned workspace information");

                string slimError;
                List<SlimCandidate> candidates = WorkspaceRegistry.ScanSubdirectories(workspace, out slimError);
                SetField("_wsCandidates", candidates);
                InvokePrivate("PopulateSlimList");
                Check(slimError == null && slimList.Items.Count == 1 && slimList.Items[0].Text == "junk",
                    "workspace page lists slim candidates");
                if (slimList.Items.Count == 1)
                {
                    Check(!slimList.Items[0].Checked, "slim candidates start unchecked");
                    slimList.Items[0].Checked = true;
                    Check(((ModernButton)GetField("_btnWsMoveSlim")).Enabled, "workspace slim move button enables for a checked candidate");
                }
            }
            InvokePrivate("RefreshButtonStates");

            string oldPath = Path.Combine(_root, "ui-old-home");
            string profiles = Path.Combine(_source, "profiles", "desktop");
            Directory.CreateDirectory(profiles);
            string configFile = Path.Combine(profiles, "cordis.patch.yml");
            File.WriteAllText(configFile, "command: '" + oldPath.Replace("\\", "\\\\") + "\\\\bin\\\\tool.exe'\n", Utf8);
            TextBox oldBox = GetField<TextBox>("_auditOldBox");
            TextBox newBox = GetField<TextBox>("_auditNewBox");
            oldBox.Text = oldPath;
            newBox.Text = _source;
            string auditError;
            List<PathHit> hits = PathAudit.FindHits(_source, oldPath, _source, out auditError);
            SetField("_auditHits", hits);
            InvokePrivate("PopulateAuditList");
            InvokePrivate("RefreshButtonStates");
            Check(auditError == null && auditList.Items.Count == 1, "path audit page lists matching config lines");
            if (auditList.Items.Count == 1)
            {
                Check(auditList.Items[0].Checked, "path audit matches start checked");
                List<PathHit> checkedHits = InvokePrivate("GetCheckedAuditHits") as List<PathHit>;
                Check(checkedHits != null && checkedHits.Count == 1, "path audit page collects checked matches");
                Check(((ModernButton)GetField("_btnAuditFix")).Enabled, "path audit fix button enables for a checked match");
            }
            InvokePrivate("RefreshButtonStates");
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

        private static string LabelText(string fieldName)
        {
            object value = GetField(fieldName);
            return value == null ? null : Convert.ToString(((Control)value).Text);
        }

        private static object GetField(string name)
        {
            return GetField<object>(name);
        }

        private static T GetField<T>(string name)
        {
            FieldInfo field = typeof(MainForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null)
            {
                throw new InvalidOperationException("MainForm field was not found: " + name);
            }
            return (T)field.GetValue(_form);
        }

        private static void SetField(string name, object value)
        {
            FieldInfo field = typeof(MainForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null)
            {
                throw new InvalidOperationException("MainForm field was not found: " + name);
            }
            field.SetValue(_form, value);
        }

        private static object InvokePrivate(string name, params object[] arguments)
        {
            MethodInfo method = typeof(MainForm).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
            if (method == null)
            {
                throw new InvalidOperationException("MainForm method was not found: " + name);
            }
            try
            {
                return method.Invoke(_form, arguments);
            }
            catch (TargetInvocationException ex)
            {
                if (ex.InnerException != null)
                {
                    throw ex.InnerException;
                }
                throw;
            }
        }

        private static bool InternalVisible(Control control)
        {
            try
            {
                FieldInfo flagField = typeof(Control).GetField("STATE_VISIBLE", BindingFlags.Static | BindingFlags.NonPublic);
                MethodInfo getState = typeof(Control).GetMethod(
                    "GetState",
                    BindingFlags.Instance | BindingFlags.NonPublic,
                    null,
                    new Type[] { typeof(int) },
                    null);
                if (flagField != null && getState != null && control != null)
                {
                    return (bool)getState.Invoke(control, new object[] { flagField.GetValue(null) });
                }
            }
            catch
            {
            }
            return control != null && control.Visible;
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
                if (!WriteFile(handle, bytes, (uint)bytes.Length, out written, IntPtr.Zero) ||
                    written != (uint)bytes.Length)
                {
                    throw new IOException("WriteFile failed: Win32 " + Marshal.GetLastWin32Error());
                }
            }
            finally
            {
                CloseHandle(handle);
            }
        }
    }
}
