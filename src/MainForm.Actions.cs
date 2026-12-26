using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DshMover
{
    internal sealed partial class MainForm
    {
        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _state = StateStore.Load();
            _settings = SettingsStore.Load();
            ApplySettingsToUi();
            await InitializeAsync();
            if (IsDisposed || _state == null || !_state.RequiresRestart)
            {
                return;
            }
            ShowStartupRestartPrompt();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (_busy)
            {
                e.Cancel = true;
                MessageBox.Show(this, "迁移或清理正在进行，请等待完成后再关闭。", "请稍候", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                SaveExtrasBase();
            }
            catch
            {
            }
        }

        private void ApplySettingsToUi()
        {
            _loadingSettings = true;
            _chkRequireRestart.Checked = _settings.RequireRestart;
            _loadingSettings = false;
            if (!string.IsNullOrWhiteSpace(_settings.ExtrasBase))
            {
                _loadingExtrasUi = true;
                _extrasBaseBox.Text = _settings.ExtrasBase;
                _loadingExtrasUi = false;
            }
            UpdateMigrationHint();
        }

        private async Task InitializeAsync()
        {
            if (_busy || _refreshing)
            {
                return;
            }
            _refreshing = true;
            RefreshButtonStates();
            try
            {
                AppendLog("工具已启动。只迁移 DSH_HOME 和明确选中的附加数据。");
                ResolveRestartState();
                await LoadHomeAsync(true);
                await LoadExtrasAsync();
                InitPathAuditDefaults();
                await LoadWorkspacesAsync(false);
                UpdateAlert();
                UpdateSidebarStatus();
                UpdateIdleStatus();
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    AppendLog("初始化失败：" + ex.Message);
                    SetStatus("初始化失败", UiPalette.Danger);
                }
            }
            finally
            {
                _refreshing = false;
                if (!IsDisposed)
                {
                    RefreshButtonStates();
                }
            }
        }

        private void ResolveRestartState()
        {
            if (_state == null || !_state.RequiresRestart)
            {
                return;
            }
            if (SystemState.HasRestartedSince(_state.PendingBootTimeUtc, _state.PendingTickCount))
            {
                _state.RequiresRestart = false;
                _state.PendingBootTimeUtc = DateTime.MinValue;
                _state.PendingTickCount = 0;
                try
                {
                    StateStore.Save(_state);
                }
                catch
                {
                }
                AppendLog("检测到电脑已经重启，重启要求已完成。");
            }
        }

        private async Task LoadHomeAsync(bool rescan)
        {
            DshHomeInfo info = DshEnvironment.GetHomeInfo();
            _home = info;
            _sourceBox.Text = info.EffectivePath ?? "";
            bool needScan = rescan ||
                _sourceStats == null ||
                _statsPath == null ||
                !DshEnvironment.SamePath(_statsPath, info.EffectivePath);
            if (needScan)
            {
                _sourceStats = null;
                _statsPath = null;
                UpdateSourceInfo();
            }

            List<string> running = await Task.Run(new Func<List<string>>(DshProcesses.ListRunning));
            if (IsDisposed)
            {
                return;
            }
            UpdateRunning(running);

            if (needScan)
            {
                string sourcePath = info.EffectivePath;
                DirectoryStats stats = await Task.Run(delegate { return LongPathUtil.ScanDirectory(sourcePath); });
                if (IsDisposed)
                {
                    return;
                }
                _sourceStats = stats;
                _statsPath = sourcePath;
                UpdateSourceInfo();
            }
            else
            {
                UpdateSourceInfo();
            }
            UpdateCoreRow();
            UpdateDestInfo();
            UpdateAlert();
            UpdateSidebarStatus();
        }

        private async Task LoadExtrasAsync()
        {
            List<OptionalDataItem> items = await Task.Run(new Func<List<OptionalDataItem>>(OptionalData.DetectItems));
            if (IsDisposed)
            {
                return;
            }
            _extras = items;
            _extraRecords = ExtraStateStore.Load();
            if (string.IsNullOrWhiteSpace(_extrasBaseBox.Text))
            {
                string basePath = !string.IsNullOrWhiteSpace(_settings.ExtrasBase)
                    ? _settings.ExtrasBase
                    : OptionalData.GetDefaultBase(_home != null ? _home.EffectivePath : "");
                _loadingExtrasUi = true;
                _extrasBaseBox.Text = basePath;
                _loadingExtrasUi = false;
                if (string.IsNullOrWhiteSpace(_settings.ExtrasBase))
                {
                    _settings.ExtrasBase = basePath;
                    try
                    {
                        SettingsStore.Save(_settings);
                    }
                    catch
                    {
                    }
                }
            }
            UpdateExtraRows();
            PersistSelectedExtras(true);
            UpdateExtrasSummary();
            UpdateExtrasInfo();
            UpdateCoreRow();
            RefreshButtonStates();
        }

        private async Task RefreshHomeOnlyAsync()
        {
            if (_busy || _refreshing)
            {
                return;
            }
            _refreshing = true;
            RefreshButtonStates();
            try
            {
                SetStatus("正在检查当前 DSH 数据目录...", UiPalette.Primary);
                await LoadHomeAsync(true);
                UpdateIdleStatus();
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    AppendLog("刷新状态失败：" + ex.Message);
                    SetStatus("刷新状态失败", UiPalette.Danger);
                }
            }
            finally
            {
                _refreshing = false;
                if (!IsDisposed)
                {
                    RefreshButtonStates();
                }
            }
        }

        private async Task RefreshExtrasOnlyAsync()
        {
            if (_busy || _refreshing)
            {
                return;
            }
            _refreshing = true;
            RefreshButtonStates();
            try
            {
                SetStatus("正在检查附加数据...", UiPalette.Primary);
                await LoadExtrasAsync();
                UpdateIdleStatus();
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    AppendLog("检测附加数据失败：" + ex.Message);
                    SetStatus("检测附加数据失败", UiPalette.Danger);
                }
            }
            finally
            {
                _refreshing = false;
                if (!IsDisposed)
                {
                    RefreshButtonStates();
                }
            }
        }

        private async void BtnRefresh_Click(object sender, EventArgs e)
        {
            await RefreshHomeOnlyAsync();
        }

        private async void BtnRefreshExtras_Click(object sender, EventArgs e)
        {
            await RefreshExtrasOnlyAsync();
        }

        private void BtnBrowse_Click(object sender, EventArgs e)
        {
            if (_busy || _refreshing)
            {
                return;
            }
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选择新的 DSH 数据目录（建议选择一个空目录）";
                dialog.ShowNewFolderButton = true;
                dialog.SelectedPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    _destBox.Text = dialog.SelectedPath;
                }
            }
        }

        private void DestBox_TextChanged(object sender, EventArgs e)
        {
            UpdateDestInfo();
            RefreshButtonStates();
        }

        private void BtnBrowseExtras_Click(object sender, EventArgs e)
        {
            if (_busy || _refreshing)
            {
                return;
            }
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选择附加数据根目录（建议选择 E 盘或 D 盘的空目录）";
                dialog.ShowNewFolderButton = true;
                string current = _extrasBaseBox.Text.Trim();
                dialog.SelectedPath = Directory.Exists(current) ? current : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    _extrasBaseBox.Text = dialog.SelectedPath;
                }
            }
        }

        private void ExtrasBaseBox_TextChanged(object sender, EventArgs e)
        {
            if (_loadingExtrasUi)
            {
                return;
            }
            SaveExtrasBase();
            UpdateExtrasInfo();
            RefreshButtonStates();
        }

        private void SaveExtrasBase()
        {
            if (_loadingExtrasUi || _settings == null)
            {
                return;
            }
            string value = _extrasBaseBox.Text.Trim();
            if (!string.Equals(_settings.ExtrasBase, value, StringComparison.Ordinal))
            {
                _settings.ExtrasBase = value;
                try
                {
                    SettingsStore.Save(_settings);
                }
                catch
                {
                }
            }
        }

        private void ExtraCheckChanged(object sender, EventArgs e)
        {
            if (_loadingExtrasUi)
            {
                return;
            }
            PersistSelectedExtras(true);
            UpdateExtrasSummary();
            UpdateExtrasInfo();
            RefreshButtonStates();
        }

        private void ExtraRowLabel_Click(object sender, EventArgs e)
        {
            if (_loadingExtrasUi || _busy || _refreshing)
            {
                return;
            }
            Control control = sender as Control;
            if (control == null || control.Tag == null)
            {
                return;
            }
            string id = control.Tag as string;
            ExtraRowControls row;
            if (id == null || !_extraRows.TryGetValue(id, out row))
            {
                return;
            }
            if (row.Check.Enabled)
            {
                row.Check.Checked = !row.Check.Checked;
            }
        }

        private void RestartSetting_CheckedChanged(object sender, EventArgs e)
        {
            if (_loadingSettings)
            {
                return;
            }
            _settings.RequireRestart = _chkRequireRestart.Checked;
            try
            {
                SettingsStore.Save(_settings);
            }
            catch (Exception ex)
            {
                AppendLog("保存设置失败：" + ex.Message);
            }
            UpdateMigrationHint();
        }

        private void UpdateMigrationHint()
        {
            if (_migrationHintLabel == null || _settings == null)
            {
                return;
            }
            _migrationHintLabel.Text = _settings.RequireRestart
                ? "旧目录不会自动删除；迁移成功后必须重启电脑，才能继续使用和清理旧数据。"
                : "旧目录不会自动删除；建议迁移后重启电脑并启动 DSH 验证。";
        }

        private async void BtnMigrate_Click(object sender, EventArgs e)
        {
            if (_busy || _refreshing)
            {
                return;
            }
            if (_state != null && _state.RequiresRestart)
            {
                ShowRestartPrompt("需要先重启电脑。\n\n迁移已经完成，必须重启后才能继续操作。", "请保存其他程序中的工作。");
                return;
            }
            try
            {
                DshHomeInfo info = DshEnvironment.GetHomeInfo();
                if (info.ProcessOverrides)
                {
                    MessageBox.Show(
                        this,
                        "检测到 DSH_HOME 来自当前进程的临时环境变量，和持久化配置不一致。\n\n" +
                        "这通常是因为本工具从旧的终端或旧的资源管理器环境启动。请关闭当前终端/资源管理器环境后，从开始菜单或新的资源管理器重新打开本工具，再迁移。",
                        "需要重新打开工具",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }
                if (string.IsNullOrEmpty(info.EffectivePath) || !info.Exists)
                {
                    MessageBox.Show(this, "当前 DSH 数据目录不存在，无法迁移：\n\n" + (info.EffectivePath ?? ""), "找不到数据目录", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                string destination = _destBox.Text.Trim();
                if (destination.Length == 0)
                {
                    MessageBox.Show(this, "请先选择新的数据目录。", "还没有选择目录", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    _destBox.Focus();
                    return;
                }

                SetStatus("正在检查 DSH 进程...", UiPalette.Primary);
                List<string> running = await DetectRunningAsync();
                if (IsDisposed)
                {
                    return;
                }
                if (running.Count > 0)
                {
                    MessageBox.Show(
                        this,
                        "检测到 DeepSeek Harness 正在运行。\n\n请完全退出 DSH（包括右下角系统托盘图标），然后点击右上角的“刷新”，再开始迁移。",
                        "请先退出 DSH",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }

                DirectoryStats stats = _sourceStats;
                if (stats == null || stats.Error != null || !DshEnvironment.SamePath(_statsPath, info.EffectivePath))
                {
                    SetStatus("正在检查当前数据目录...", UiPalette.Primary);
                    string sourcePath = info.EffectivePath;
                    stats = await Task.Run(delegate { return LongPathUtil.ScanDirectory(sourcePath); });
                    if (IsDisposed)
                    {
                        return;
                    }
                    _sourceStats = stats;
                    _statsPath = sourcePath;
                    UpdateSourceInfo();
                }

                MigrationValidation validation = DataMigrator.Validate(info.EffectivePath, destination, stats);
                if (!validation.Ok)
                {
                    SetStatus("检查未通过", UiPalette.Danger);
                    MessageBox.Show(this, validation.Error, "还不能开始迁移", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    RefreshButtonStates();
                    return;
                }

                string resumeNote = validation.Resume
                    ? "\n• 检测到上次未完成的副本，本次会续传并重新校验"
                    : "";
                string confirmText =
                    "即将把 DeepSeek Harness 数据迁移到新目录：\n\n" +
                    "当前目录：" + info.EffectivePath + "\n" +
                    "新目录：" + destination + "\n" +
                    "数据量：" + FormatUtil.Bytes(stats.Bytes) + "，" + stats.Files.ToString("N0") + " 个文件\n" +
                    "目标盘剩余：" + (validation.HasFreeSpaceInfo ? FormatUtil.Bytes(validation.FreeBytes) : "未知") + "\n\n" +
                    "• 请先完全退出 DSH（包括系统托盘）\n" +
                    "• 新目录必须为空或尚不存在\n" +
                    "• 复制后会再次进行只读校验\n" +
                    "• 校验通过才会设置 DSH_HOME\n" +
                    "• 旧目录会保留，不会自动删除" +
                    (_settings.RequireRestart ? "\n• 迁移成功后必须重启电脑" : "") + resumeNote + "\n\n" +
                    "是否开始？";
                DialogResult answer = MessageBox.Show(
                    this,
                    confirmText,
                    "确认迁移",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2);
                if (answer != DialogResult.Yes)
                {
                    SetStatus("已取消迁移", UiPalette.Muted);
                    return;
                }

                SetBusy(true);
                SetStatus("正在开始迁移...", UiPalette.Primary);
                AppendLog("用户确认开始迁移。");
                string source = info.EffectivePath;
                bool requireRestart = _settings.RequireRestart;
                Func<MigrationOutcome> work = delegate
                {
                    return ExecuteMigrationSync(
                        source,
                        destination,
                        requireRestart,
                        AppendLog,
                        delegate(string text, Color color) { SetStatusSafe(text, color); });
                };
                MigrationOutcome outcome = await Task.Run(work);
                if (IsDisposed)
                {
                    return;
                }
                if (!outcome.Success)
                {
                    SetBusy(false);
                    _state = StateStore.Load();
                    SetStatus("迁移失败", UiPalette.Danger);
                    AppendLog("迁移失败：" + outcome.Error);
                    RefreshButtonStates();
                    MessageBox.Show(this, outcome.Error, "迁移未完成", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                _destBox.Text = "";
                _state = StateStore.Load();
                SetBusy(false);
                await RefreshHomeOnlyAsync();
                if (IsDisposed)
                {
                    return;
                }
                if (!string.IsNullOrEmpty(outcome.Warning))
                {
                    AppendLog("提示：" + outcome.Warning);
                }

                if (_state != null && _state.RequiresRestart)
                {
                    SetStatus("迁移完成，需要重启电脑", UiPalette.WarningText);
                    AppendLog("迁移完成。DSH_HOME 已指向 " + destination + "；按设置要求必须重启电脑。");
                    string detail = "新的位置：" + destination + "\n旧数据仍保留：" + source + "\n重启后请启动 DSH 验证，再清理旧目录。";
                    ShowRestartPrompt("迁移完成，数据已复制并通过校验。\n\n必须重启电脑后，DSH_HOME 的更改才会完全生效。", detail);
                }
                else
                {
                    SetStatus("迁移完成，请启动 DSH 验证", UiPalette.SuccessText);
                    AppendLog("迁移完成。DSH_HOME 已指向 " + destination + "。旧目录仍保留：" + source);
                    string successText =
                        "迁移完成。\n\n" +
                        "DSH_HOME 已设置为：\n" + destination + "\n\n" +
                        "旧数据仍保留在：\n" + source + "\n\n" +
                        "请启动 DeepSeek Harness，确认会话、设置和插件都在。确认正常并完全退出 DSH 后，可以回来清理旧目录。\n\n" +
                        "建议重启电脑后再验证 DSH。";
                    if (!string.IsNullOrEmpty(outcome.Warning))
                    {
                        successText += "\n\n注意：" + outcome.Warning;
                    }
                    MessageBox.Show(this, successText, "迁移完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    SetBusy(false);
                    _state = StateStore.Load();
                    SetStatus("迁移失败", UiPalette.Danger);
                    AppendLog("迁移异常：" + ex.Message);
                    MessageBox.Show(this, "迁移过程中发生异常：\n\n" + ex.Message, "迁移未完成", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    RefreshButtonStates();
                }
            }
        }

        private MigrationOutcome ExecuteMigrationSync(
            string source,
            string destination,
            bool requireRestart,
            Action<string> log,
            Action<string, Color> status)
        {
            MigrationOutcome outcome = new MigrationOutcome();
            try
            {
                DshHomeInfo startInfo = DshEnvironment.GetHomeInfo();
                if (startInfo.ProcessOverrides)
                {
                    outcome.Error = "DSH_HOME 来自临时进程环境变量，无法安全迁移。请从新的资源管理器/开始菜单重新打开本工具。";
                    return outcome;
                }
                if (!DshEnvironment.SamePath(startInfo.EffectivePath, source))
                {
                    outcome.Error = "当前 DSH 数据目录在检查后发生了变化。请关闭本工具并重新打开后再试。";
                    return outcome;
                }

                log("再次确认 DSH 进程已退出...");
                List<string> running = DshProcesses.ListRunning();
                if (running.Count > 0)
                {
                    outcome.Error = "检测到 DeepSeek Harness 正在运行。请完全退出 DSH 后再开始迁移。";
                    return outcome;
                }

                status("正在检查源目录...", UiPalette.Muted);
                log("检查当前数据目录（包含符号链接检测）...");
                DirectoryStats stats = LongPathUtil.ScanDirectory(source);
                if (stats.Error != null)
                {
                    outcome.Error = "无法读取当前数据目录：" + stats.Error;
                    return outcome;
                }
                MigrationValidation validation = DataMigrator.Validate(source, destination, stats);
                if (!validation.Ok)
                {
                    outcome.Error = validation.Error;
                    return outcome;
                }
                log("源目录：" + stats.Files.ToString("N0") + " 个文件，" + FormatUtil.Bytes(stats.Bytes) +
                    "；目标盘剩余 " + (validation.HasFreeSpaceInfo ? FormatUtil.Bytes(validation.FreeBytes) : "未知") + "。");

                string error;
                if (!DataMigrator.PrepareDestination(source, destination, out error))
                {
                    outcome.Error = error;
                    return outcome;
                }

                status("正在复制数据，请勿打开 DSH...", UiPalette.Primary);
                log(validation.Resume ? "检测到上次未完成的副本，继续迁移并校验。" : "开始复制数据。");
                if (!DataMigrator.CopyAndVerify(source, destination, log, out error))
                {
                    outcome.Error = error;
                    return outcome;
                }

                status("正在确认 DSH 没有在复制期间启动...", UiPalette.Muted);
                running = DshProcesses.ListRunning();
                if (running.Count > 0)
                {
                    outcome.Error = "数据已经复制并校验，但检测到 DeepSeek Harness 在复制期间启动。DSH_HOME 尚未修改。请完全退出 DSH 后重新点击“开始迁移”，工具会续传并再次校验。";
                    return outcome;
                }

                DateTime migratedAt = DateTime.UtcNow;
                MoverState previousState = StateStore.Load();
                MoverState state = new MoverState();
                state.HasLastMigration = true;
                state.LastSource = source;
                state.LastDestination = destination;
                state.PreviousUserPresent = startInfo.UserPresent;
                state.PreviousUserValue = startInfo.UserRawValue;
                state.MigratedAtUtc = migratedAt;
                state.RequiresRestart = requireRestart;
                if (requireRestart)
                {
                    state.PendingBootTimeUtc = SystemState.GetBootTimeUtc();
                    state.PendingTickCount = SystemState.GetTickCountMilliseconds();
                }
                try
                {
                    StateStore.Save(state);
                }
                catch (Exception ex)
                {
                    RestorePreviousState(previousState);
                    outcome.Error = "无法保存迁移状态，DSH_HOME 未修改：" + ex.Message;
                    return outcome;
                }

                status("正在设置用户环境变量 DSH_HOME...", UiPalette.Primary);
                log("复制与校验完成，正在设置用户环境变量 DSH_HOME。");
                try
                {
                    DshEnvironment.SetUserHome(destination);
                }
                catch (Exception ex)
                {
                    string rollback = "";
                    try
                    {
                        DshEnvironment.RestoreUserEnvironment(startInfo.UserPresent, startInfo.UserRawValue);
                    }
                    catch (Exception rollbackError)
                    {
                        rollback = "；回滚环境变量也失败：" + rollbackError.Message;
                    }
                    RestorePreviousState(previousState);
                    outcome.Error = "设置 DSH_HOME 失败：" + ex.Message + rollback;
                    return outcome;
                }

                log("已设置 DSH_HOME = " + destination);
                try
                {
                    DataMigrator.RemovePendingMarker(destination);
                }
                catch (Exception ex)
                {
                    outcome.Warning = "迁移成功，但未完成的标记文件未能删除：" + ex.Message;
                }
                if (requireRestart)
                {
                    log("按设置要求：迁移完成后必须重启电脑。");
                }
                else
                {
                    log("未启用强制重启；建议重启电脑后验证 DSH。");
                }
                outcome.Success = true;
                return outcome;
            }
            catch (Exception ex)
            {
                outcome.Error = "迁移失败：" + ex.Message;
                return outcome;
            }
        }

        private static void RestorePreviousState(MoverState previousState)
        {
            try
            {
                if (previousState != null && previousState.HasLastMigration)
                {
                    StateStore.Save(previousState);
                }
                else
                {
                    StateStore.Clear();
                }
            }
            catch
            {
            }
        }

        private async void BtnRestore_Click(object sender, EventArgs e)
        {
            if (_busy || _refreshing)
            {
                return;
            }
            if (_state != null && _state.RequiresRestart)
            {
                ShowRestartPrompt("需要先重启电脑。\n\n当前仍处于迁移后的重启要求中。", "请保存其他程序中的工作。");
                return;
            }
            try
            {
                if (_state == null || !_state.HasLastMigration)
                {
                    MessageBox.Show(this, "没有可恢复的迁移记录。", "无法恢复", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                DshHomeInfo info = DshEnvironment.GetHomeInfo();
                if (_state.LastDestination == null || !DshEnvironment.SamePath(info.EffectivePath, _state.LastDestination))
                {
                    MessageBox.Show(this, "当前 DSH 数据目录已经不是上次迁移的目标目录，无法自动恢复。", "无法恢复", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (string.IsNullOrEmpty(_state.LastSource) || !Directory.Exists(_state.LastSource))
                {
                    MessageBox.Show(this, "旧数据目录已经不存在，无法恢复。", "无法恢复", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                List<string> running = await DetectRunningAsync();
                if (IsDisposed)
                {
                    return;
                }
                if (running.Count > 0)
                {
                    MessageBox.Show(this, "检测到 DeepSeek Harness 仍在运行。请完全退出 DSH 后再恢复。", "请先退出 DSH", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                string oldDestination = _state.LastDestination;
                DialogResult answer = MessageBox.Show(
                    this,
                    "将把 DSH_HOME 恢复为迁移前的位置：\n\n" + _state.LastSource +
                    "\n\n新目录中的副本会保留，不会删除。\n\n确认恢复？",
                    "确认恢复",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2);
                if (answer != DialogResult.Yes)
                {
                    return;
                }

                running = await DetectRunningAsync();
                if (IsDisposed)
                {
                    return;
                }
                if (running.Count > 0)
                {
                    MessageBox.Show(this, "检测到 DeepSeek Harness 刚刚启动。请完全退出后再恢复。", "请先退出 DSH", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                SetBusy(true);
                SetStatus("正在恢复 DSH_HOME...", UiPalette.Primary);
                try
                {
                    DshEnvironment.RestoreUserEnvironment(_state.PreviousUserPresent, _state.PreviousUserValue);
                    StateStore.Clear();
                    _state = new MoverState();
                }
                catch (Exception ex)
                {
                    SetBusy(false);
                    SetStatus("恢复失败", UiPalette.Danger);
                    AppendLog("恢复失败：" + ex.Message);
                    MessageBox.Show(this, "恢复 DSH_HOME 失败：\n\n" + ex.Message, "恢复失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    RefreshButtonStates();
                    return;
                }

                SetBusy(false);
                await RefreshHomeOnlyAsync();
                if (IsDisposed)
                {
                    return;
                }
                SetStatus("已恢复迁移前的 DSH_HOME 设置", UiPalette.SuccessText);
                AppendLog("已恢复迁移前的 DSH_HOME 设置。新目录副本仍保留：" + oldDestination);
                MessageBox.Show(
                    this,
                    "已恢复迁移前的 DSH_HOME 设置。\n\n新目录中的副本仍保留在：\n" + oldDestination + "\n\n建议重启电脑后启动 DSH 验证旧数据。",
                    "已恢复",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    SetBusy(false);
                    SetStatus("恢复失败", UiPalette.Danger);
                    AppendLog("恢复异常：" + ex.Message);
                    MessageBox.Show(this, "恢复过程中发生异常：\n\n" + ex.Message, "恢复失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private async void BtnClean_Click(object sender, EventArgs e)
        {
            if (_busy || _refreshing)
            {
                return;
            }
            if (_state != null && _state.RequiresRestart)
            {
                ShowRestartPrompt("需要先重启电脑。\n\n重启并验证 DSH 正常后，才能清理旧数据目录。", "请保存其他程序中的工作。");
                return;
            }
            try
            {
                if (_state == null || !_state.HasLastMigration || string.IsNullOrEmpty(_state.LastSource) || !Directory.Exists(_state.LastSource))
                {
                    MessageBox.Show(this, "没有可以清理的旧数据目录。", "无法清理", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                DshHomeInfo info = DshEnvironment.GetHomeInfo();
                if (_state.LastDestination == null || !DshEnvironment.SamePath(info.EffectivePath, _state.LastDestination))
                {
                    MessageBox.Show(this, "当前 DSH 数据目录已经不是上次迁移的目标目录，不能清理旧目录。", "无法清理", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (!Directory.Exists(_state.LastDestination))
                {
                    MessageBox.Show(this, "新数据目录不存在，无法确认新目录可以正常使用，已取消清理。", "无法清理", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                List<string> running = await DetectRunningAsync();
                if (IsDisposed)
                {
                    return;
                }
                if (running.Count > 0)
                {
                    MessageBox.Show(this, "检测到 DeepSeek Harness 仍在运行。请完全退出 DSH 后再清理旧目录。", "请先退出 DSH", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                SetStatus("正在确认 DSH 是否已使用新目录...", UiPalette.Primary);
                bool hasNewer = false;
                int newerCount = 0;
                string checkError = null;
                DirectoryStats oldStats = null;
                string oldDestination = _state.LastDestination;
                string oldSource = _state.LastSource;
                DateTime migratedAt = _state.MigratedAtUtc;
                await Task.Run(delegate
                {
                    hasNewer = LongPathUtil.HasFileNewerThan(oldDestination, migratedAt, out newerCount, out checkError);
                    oldStats = LongPathUtil.ScanDirectory(oldSource);
                });
                if (IsDisposed)
                {
                    return;
                }
                if (checkError != null)
                {
                    SetStatus("无法确认新目录是否被使用", UiPalette.Danger);
                    MessageBox.Show(this, "检查新目录时出错，已取消清理：\n\n" + checkError, "无法清理", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (!hasNewer)
                {
                    SetStatus("尚未检测到新目录被使用", UiPalette.WarningText);
                    MessageBox.Show(
                        this,
                        "还没有检测到 DSH 在迁移后向新目录写入数据。\n\n请先启动 DeepSeek Harness，确认会话、设置和插件都正常，然后完全退出 DSH，再回来清理旧目录。",
                        "还不能清理",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }

                running = await DetectRunningAsync();
                if (IsDisposed)
                {
                    return;
                }
                if (running.Count > 0)
                {
                    MessageBox.Show(this, "检测到 DeepSeek Harness 刚刚启动。请完全退出后再清理。", "请先退出 DSH", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                string sizeText = oldStats != null && oldStats.Error == null
                    ? FormatUtil.Bytes(oldStats.Bytes) + "，" + oldStats.Files.ToString("N0") + " 个文件"
                    : "大小未知";
                DialogResult first = MessageBox.Show(
                    this,
                    "已检测到 DSH 在迁移后使用了新目录。\n\n" +
                    "清理将永久删除旧数据目录：\n" + oldSource + "\n（" + sizeText + "）\n\n" +
                    "请确认新目录中的会话、设置和插件都正常。\n\n是否继续？",
                    "确认清理旧目录",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (first != DialogResult.Yes)
                {
                    SetStatus("已取消清理", UiPalette.Muted);
                    return;
                }

                DialogResult second = MessageBox.Show(
                    this,
                    "最后确认：删除后无法恢复。\n\n旧目录：\n" + oldSource + "\n\n确定要删除吗？",
                    "最后确认",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (second != DialogResult.Yes)
                {
                    SetStatus("已取消清理", UiPalette.Muted);
                    return;
                }

                SetBusy(true);
                SetStatus("正在删除旧数据目录...", UiPalette.Primary);
                AppendLog("开始删除旧数据目录：" + oldSource);
                string deleteError = null;
                bool deleted = false;
                await Task.Run(delegate { deleted = LongPathUtil.DeleteDirectory(oldSource, out deleteError); });
                if (IsDisposed)
                {
                    return;
                }
                SetBusy(false);
                if (!deleted)
                {
                    SetStatus("清理旧目录失败", UiPalette.Danger);
                    AppendLog("清理旧目录失败：" + deleteError);
                    RefreshButtonStates();
                    MessageBox.Show(this, "删除旧目录失败：\n\n" + deleteError, "清理未完成", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                AppendLog("旧数据目录已删除：" + oldSource);
                await RefreshHomeOnlyAsync();
                if (IsDisposed)
                {
                    return;
                }
                SetStatus("旧数据目录已清理", UiPalette.SuccessText);
                MessageBox.Show(this, "旧数据目录已删除。\n\n新的 DSH 数据目录不受影响，请继续使用 DeepSeek Harness。", "清理完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    SetBusy(false);
                    SetStatus("清理失败", UiPalette.Danger);
                    AppendLog("清理异常：" + ex.Message);
                    MessageBox.Show(this, "清理过程中发生异常：\n\n" + ex.Message, "清理未完成", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    RefreshButtonStates();
                }
            }
        }

        private async void BtnMoveExtras_Click(object sender, EventArgs e)
        {
            if (_busy || _refreshing)
            {
                return;
            }
            if (_state != null && _state.RequiresRestart)
            {
                ShowRestartPrompt("需要先重启电脑。\n\n重启并完成 DSH_HOME 切换后，再移动附加数据。", "请保存其他程序中的工作。");
                return;
            }
            try
            {
                List<OptionalDataItem> selected = GetSelectedExtras();
                if (selected.Count == 0)
                {
                    MessageBox.Show(this, "请先勾选要移动的附加数据。", "还没有选择", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                string basePath = _extrasBaseBox.Text.Trim();
                if (basePath.Length == 0)
                {
                    MessageBox.Show(this, "请先选择附加数据根目录。", "还没有目录", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                List<string> running = await DetectRunningAsync();
                if (IsDisposed)
                {
                    return;
                }
                if (running.Count > 0)
                {
                    MessageBox.Show(this, "检测到 DeepSeek Harness 正在运行。请完全退出 DSH 后再移动附加数据。", "请先退出 DSH", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                ExtraPlan plan = ExtraMigrator.BuildPlan(basePath, selected);
                if (!plan.Ok)
                {
                    MessageBox.Show(this, plan.Error, "还不能移动附加数据", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                string moveList = "";
                for (int i = 0; i < selected.Count; i++)
                {
                    moveList += "• " + selected[i].Title + " → " + Path.Combine(plan.BasePath, selected[i].DestinationFolder) + "\n";
                }
                string confirmText =
                    "即将移动以下附加数据：\n\n" + moveList + "\n" +
                    "原位置会改名为 *.dsh-mover-old 备份，并创建目录联接指向新位置。\n" +
                    "DSH 仍可通过原路径访问这些数据。\n\n" +
                    "请确保 DeepSeek Harness 已完全退出。是否继续？";
                DialogResult answer = MessageBox.Show(
                    this,
                    confirmText,
                    "确认移动附加数据",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2);
                if (answer != DialogResult.Yes)
                {
                    return;
                }

                SetBusy(true);
                SetStatus("正在移动附加数据，请勿打开 DSH...", UiPalette.Primary);
                AppendLog("用户确认移动 " + selected.Count.ToString() + " 项附加数据。");
                Func<ExtraMoveResult> work = delegate
                {
                    return ExtraMigrator.MoveAll(basePath, selected, AppendLog);
                };
                ExtraMoveResult result = await Task.Run(work);
                if (IsDisposed)
                {
                    return;
                }
                _extraRecords = ExtraStateStore.Load();
                SetBusy(false);
                await RefreshExtrasOnlyAsync();
                if (IsDisposed)
                {
                    return;
                }

                if (result.Error != null)
                {
                    SetStatus("附加数据移动未完成", UiPalette.Danger);
                    AppendLog("附加数据移动未完成：" + result.Error);
                    string message = result.Error;
                    if (result.Moved.Count > 0)
                    {
                        message += "\n\n已成功移动 " + result.Moved.Count.ToString() + " 项，其余未移动。";
                    }
                    MessageBox.Show(this, message, "附加数据移动未完成", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                SetStatus("附加数据移动完成", UiPalette.SuccessText);
                AppendLog("附加数据移动完成，共 " + result.Moved.Count.ToString() + " 项。");
                MessageBox.Show(
                    this,
                    "已移动 " + result.Moved.Count.ToString() + " 项附加数据。\n\n" +
                    "原位置已创建目录联接，DeepSeek Harness 仍可按原路径访问。\n" +
                    "旧数据保留为 *.dsh-mover-old 备份；确认 DSH 正常工作后，可以点击“清理旧备份”。",
                    "附加数据移动完成",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    SetBusy(false);
                    SetStatus("附加数据移动失败", UiPalette.Danger);
                    AppendLog("附加数据移动异常：" + ex.Message);
                    MessageBox.Show(this, "移动附加数据时发生异常：\n\n" + ex.Message, "移动未完成", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    RefreshButtonStates();
                }
            }
        }

        private async void BtnCleanExtras_Click(object sender, EventArgs e)
        {
            if (_busy || _refreshing)
            {
                return;
            }
            if (_state != null && _state.RequiresRestart)
            {
                ShowRestartPrompt("需要先重启电脑。\n\n请完成 DSH_HOME 迁移的重启要求。", "请保存其他程序中的工作。");
                return;
            }
            try
            {
                List<ExtraMoveRecord> backups = ExtraStateStore.WithExistingBackups();
                if (backups.Count == 0)
                {
                    MessageBox.Show(this, "没有需要清理的附加数据旧备份。", "无需清理", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                List<string> running = await DetectRunningAsync();
                if (IsDisposed)
                {
                    return;
                }
                if (running.Count > 0)
                {
                    MessageBox.Show(this, "检测到 DeepSeek Harness 正在运行。请完全退出 DSH 后再清理旧备份。", "请先退出 DSH", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                string backupList = "";
                for (int i = 0; i < backups.Count && i < 6; i++)
                {
                    backupList += "• " + (backups[i].Title ?? backups[i].Id) + "：" + backups[i].Backup + "\n";
                }
                if (backups.Count > 6)
                {
                    backupList += "… 以及其他 " + (backups.Count - 6).ToString() + " 项\n";
                }
                DialogResult first = MessageBox.Show(
                    this,
                    "清理将永久删除以下附加数据旧备份：\n\n" + backupList +
                    "\n请确认 DeepSeek Harness 已能在新位置正常工作。\n\n是否继续？",
                    "确认清理旧备份",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (first != DialogResult.Yes)
                {
                    return;
                }
                DialogResult second = MessageBox.Show(
                    this,
                    "最后确认：删除后无法恢复。\n\n将删除 " + backups.Count.ToString() + " 个 *.dsh-mover-old 备份目录，\n目录联接和新位置的数据不会受影响。\n\n确定要删除吗？",
                    "最后确认",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (second != DialogResult.Yes)
                {
                    return;
                }

                SetBusy(true);
                SetStatus("正在清理附加数据旧备份...", UiPalette.Primary);
                AppendLog("开始清理附加数据旧备份。");
                string cleanError = null;
                int cleaned = 0;
                await Task.Run(delegate
                {
                    cleaned = ExtraMigrator.CleanBackups(AppendLog, out cleanError);
                });
                if (IsDisposed)
                {
                    return;
                }
                _extraRecords = ExtraStateStore.Load();
                SetBusy(false);
                await RefreshExtrasOnlyAsync();
                if (IsDisposed)
                {
                    return;
                }
                if (cleanError != null)
                {
                    SetStatus("旧备份清理未完全成功", UiPalette.WarningText);
                    AppendLog("旧备份清理未完全成功：" + cleanError);
                    MessageBox.Show(
                        this,
                        "已清理 " + cleaned.ToString() + " 个旧备份，但存在失败：\n\n" + cleanError,
                        "清理未完全成功",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }
                SetStatus("附加数据旧备份已清理", UiPalette.SuccessText);
                AppendLog("附加数据旧备份清理完成，共 " + cleaned.ToString() + " 个。");
                MessageBox.Show(this, "已清理 " + cleaned.ToString() + " 个附加数据旧备份。", "清理完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    SetBusy(false);
                    SetStatus("清理旧备份失败", UiPalette.Danger);
                    AppendLog("清理旧备份异常：" + ex.Message);
                    MessageBox.Show(this, "清理旧备份时发生异常：\n\n" + ex.Message, "清理未完成", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    RefreshButtonStates();
                }
            }
        }

        private void BtnManageExtras_Click(object sender, EventArgs e)
        {
            ShowPage(_pageExtras, _navExtras);
        }

        private void BtnOpen_Click(object sender, EventArgs e)
        {
            if (_home == null || string.IsNullOrEmpty(_home.EffectivePath) || !Directory.Exists(_home.EffectivePath))
            {
                return;
            }
            try
            {
                ProcessStartInfo startInfo = new ProcessStartInfo();
                startInfo.FileName = "explorer.exe";
                startInfo.Arguments = "\"" + _home.EffectivePath + "\"";
                startInfo.UseShellExecute = true;
                Process.Start(startInfo);
            }
            catch (Exception ex)
            {
                AppendLog("无法打开目录：" + ex.Message);
            }
        }

        private void BtnClearLog_Click(object sender, EventArgs e)
        {
            if (_logBox != null)
            {
                _logBox.Clear();
            }
        }

        private async void AlertRestart_Click(object sender, EventArgs e)
        {
            await Task.Yield();
            PromptAndRestart();
        }

        private void ShowStartupRestartPrompt()
        {
            string path = _home != null && !string.IsNullOrEmpty(_home.EffectivePath) ? _home.EffectivePath : "";
            string detail = "新的位置：" + path + "\n重启后请启动 DSH 验证，再清理旧数据。";
            ShowRestartPrompt("DSH_HOME 已迁移到新位置。\n\n必须重启电脑后，DeepSeek Harness 才会完全使用新的数据目录。", detail);
        }

        private void ShowRestartPrompt(string message, string detail)
        {
            using (RestartRequiredDialog dialog = new RestartRequiredDialog(message, detail))
            {
                dialog.ShowDialog(this);
                if (dialog.RestartNow)
                {
                    PromptAndRestart();
                }
            }
        }

        private void PromptAndRestart()
        {
            if (_busy)
            {
                return;
            }
            DialogResult answer = MessageBox.Show(
                this,
                "将立即重启电脑。\n\n请先保存其他程序中未保存的工作。\n\n确定现在重启吗？",
                "确认重启",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes)
            {
                return;
            }
            try
            {
                string systemDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System);
                string shutdown = string.IsNullOrEmpty(systemDirectory)
                    ? "shutdown.exe"
                    : Path.Combine(systemDirectory, "shutdown.exe");
                ProcessStartInfo startInfo = new ProcessStartInfo();
                startInfo.FileName = shutdown;
                startInfo.Arguments = "/r /t 0 /c \"DSH 数据搬家需要重启电脑以应用 DSH_HOME。\"";
                startInfo.UseShellExecute = false;
                startInfo.CreateNoWindow = true;
                Process.Start(startInfo);
                AppendLog("已发起重启电脑请求。");
                SetStatus("已请求重启电脑", UiPalette.WarningText);
            }
            catch (Exception ex)
            {
                AppendLog("发起重启失败：" + ex.Message);
                MessageBox.Show(this, "无法发起重启，请手动重启电脑。\n\n" + ex.Message, "重启失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async Task<List<string>> DetectRunningAsync()
        {
            List<string> running = await Task.Run(new Func<List<string>>(DshProcesses.ListRunning));
            if (!IsDisposed)
            {
                UpdateRunning(running);
            }
            return running;
        }

        private void UpdateRunning(List<string> running)
        {
            _runningCount = running == null ? 0 : running.Count;
            if (_runningLabel != null)
            {
                if (_runningCount == 0)
                {
                    _runningLabel.Text = "● 未检测到 DeepSeek Harness 进程";
                    _runningLabel.ForeColor = UiPalette.SuccessText;
                }
                else
                {
                    _runningLabel.Text = "● 检测到 " + _runningCount.ToString() + " 个 DSH 进程，迁移前请完全退出";
                    _runningLabel.ForeColor = UiPalette.Danger;
                }
            }
            UpdateAlert();
            UpdateSidebarStatus();
            if (!_busy)
            {
                UpdateIdleStatus();
            }
        }

        private void UpdateSourceInfo()
        {
            if (_sourceInfoLabel == null || _home == null)
            {
                return;
            }
            string origin = _home.Origin ?? "未知";
            string sizeText;
            Color color = UiPalette.Muted;
            if (_sourceStats == null)
            {
                sizeText = "正在计算大小...";
            }
            else if (_sourceStats.Error != null)
            {
                sizeText = "无法读取（" + _sourceStats.Error + "）";
                color = UiPalette.Danger;
            }
            else if (_sourceStats.Files == 0)
            {
                sizeText = "空目录";
            }
            else
            {
                sizeText = FormatUtil.Bytes(_sourceStats.Bytes) + " · " + _sourceStats.Files.ToString("N0") + " 个文件";
                if (_sourceStats.ReparsePoints > 0)
                {
                    sizeText += " · 含 " + _sourceStats.ReparsePoints.ToString("N0") + " 个链接（不支持迁移）";
                    color = UiPalette.Danger;
                }
            }
            if (_home.ProcessOverrides)
            {
                origin = "当前进程环境变量（临时覆盖，可能与下次启动不一致）";
                if (color == UiPalette.Muted)
                {
                    color = UiPalette.WarningText;
                }
            }
            _sourceInfoLabel.Text = "来源：" + origin + " · 大小：" + sizeText;
            _sourceInfoLabel.ForeColor = color;
        }

        private void UpdateDestInfo()
        {
            if (_destInfoLabel == null || _destSpaceLabel == null)
            {
                return;
            }
            string destination = _destBox == null ? "" : _destBox.Text.Trim();
            if (destination.Length == 0 || _home == null)
            {
                _destInfoLabel.Text = "请选择一个空目录或尚不存在的目录。";
                _destInfoLabel.ForeColor = UiPalette.Muted;
                _destSpaceLabel.Text = "";
                return;
            }

            try
            {
                string destinationPath = DshEnvironment.NormalizePath(destination);
                string sourcePath = _home.EffectivePath;
                string text;
                Color color = UiPalette.Muted;
                bool canUse = true;
                bool resume = false;
                if (!string.IsNullOrEmpty(sourcePath) && DshEnvironment.SamePath(sourcePath, destinationPath))
                {
                    text = "不能用当前数据目录本身作为新目录。";
                    color = UiPalette.Danger;
                    canUse = false;
                }
                else if (!string.IsNullOrEmpty(sourcePath) && DshEnvironment.IsSameOrSubPath(destinationPath, sourcePath))
                {
                    text = "新目录不能位于当前数据目录内部。";
                    color = UiPalette.Danger;
                    canUse = false;
                }
                else if (!string.IsNullOrEmpty(sourcePath) && DshEnvironment.IsSameOrSubPath(sourcePath, destinationPath))
                {
                    text = "当前数据目录不能位于新目录内部。";
                    color = UiPalette.Danger;
                    canUse = false;
                }
                else if (File.Exists(destinationPath))
                {
                    text = "目标路径是一个文件，不是目录。";
                    color = UiPalette.Danger;
                    canUse = false;
                }
                else if (Directory.Exists(destinationPath))
                {
                    string[] entries = Directory.GetFileSystemEntries(destinationPath);
                    if (entries.Length == 0)
                    {
                        text = "目标目录为空，可以使用。";
                        color = UiPalette.SuccessText;
                    }
                    else
                    {
                        string marker = DataMigrator.PendingMarkerPath(destinationPath);
                        bool onlyMarker = entries.Length == 1 &&
                            string.Equals(Path.GetFullPath(entries[0]), Path.GetFullPath(marker), StringComparison.OrdinalIgnoreCase) &&
                            File.Exists(marker);
                        if (onlyMarker)
                        {
                            string markerSource = File.ReadAllText(marker).Trim();
                            if (DshEnvironment.SamePath(markerSource, sourcePath))
                            {
                                text = "检测到上次未完成的迁移副本，再次开始会续传并校验。";
                                color = UiPalette.WarningText;
                                resume = true;
                            }
                            else
                            {
                                text = "目标目录中有一个未完成的迁移副本，但来源与当前数据目录不一致。";
                                color = UiPalette.Danger;
                                canUse = false;
                            }
                        }
                        else
                        {
                            text = "目标目录已存在且非空，请选择空目录或新目录。";
                            color = UiPalette.Danger;
                            canUse = false;
                        }
                    }
                }
                else
                {
                    string root = Path.GetPathRoot(destinationPath);
                    if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                    {
                        text = "目标磁盘不存在或不可用。";
                        color = UiPalette.Danger;
                        canUse = false;
                    }
                    else
                    {
                        text = "新目录尚不存在，开始时将创建。";
                    }
                }

                string spaceText = "";
                if (canUse && _sourceStats != null && _sourceStats.Error == null && _sourceStats.Files > 0)
                {
                    try
                    {
                        long free = DshEnvironment.GetAvailableFreeSpace(destinationPath);
                        long required = DataMigrator.CalculateRequiredBytes(_sourceStats);
                        if (!resume && free < required)
                        {
                            spaceText = "目标盘剩余 " + FormatUtil.Bytes(free) + "，空间不足（需要约 " + FormatUtil.Bytes(required) + "）。";
                            color = UiPalette.Danger;
                        }
                        else
                        {
                            spaceText = "目标盘剩余 " + FormatUtil.Bytes(free) + "。";
                        }
                    }
                    catch
                    {
                    }
                }

                _destInfoLabel.Text = text;
                _destInfoLabel.ForeColor = color;
                _destSpaceLabel.Text = spaceText;
                _destSpaceLabel.ForeColor = color == UiPalette.Danger ? UiPalette.Danger : UiPalette.Muted;
            }
            catch (Exception ex)
            {
                _destInfoLabel.Text = "路径无效：" + ex.Message;
                _destInfoLabel.ForeColor = UiPalette.Danger;
                _destSpaceLabel.Text = "";
            }
        }

        private void UpdateAlert()
        {
            if (_alertCard == null)
            {
                return;
            }
            bool pending = _state != null && _state.RequiresRestart;
            if (pending)
            {
                _alertCard.BackColor = UiPalette.WarningSoft;
                _alertCard.BorderColor = Color.FromArgb(255, 212, 138);
                _alertGlyph.Text = "\uE777";
                _alertGlyph.ForeColor = UiPalette.WarningText;
                _alertTitle.Text = "需要重启电脑";
                _alertTitle.ForeColor = UiPalette.WarningText;
                _alertText.Text = "DSH_HOME 已更改。必须重启电脑后，DeepSeek Harness 才会完全使用新的数据目录。";
                _alertText.ForeColor = UiPalette.TextSecondary;
                _alertRestartButton.Visible = true;
            }
            else if (_runningCount > 0)
            {
                _alertCard.BackColor = UiPalette.DangerSoft;
                _alertCard.BorderColor = Color.FromArgb(245, 181, 181);
                _alertGlyph.Text = "\uE7BA";
                _alertGlyph.ForeColor = UiPalette.Danger;
                _alertTitle.Text = "DeepSeek Harness 正在运行";
                _alertTitle.ForeColor = UiPalette.Danger;
                _alertText.Text = "请完全退出 DSH（包括系统托盘）后再开始迁移。";
                _alertText.ForeColor = UiPalette.TextSecondary;
                _alertRestartButton.Visible = false;
            }
            else
            {
                _alertCard.BackColor = UiPalette.PrimarySoft;
                _alertCard.BorderColor = Color.FromArgb(191, 220, 255);
                _alertGlyph.Text = "\uE946";
                _alertGlyph.ForeColor = UiPalette.Primary;
                _alertTitle.Text = "准备就绪";
                _alertTitle.ForeColor = Color.FromArgb(21, 92, 190);
                _alertText.Text = "迁移前请确认 DSH 已退出；复制并校验通过后才会设置 DSH_HOME。";
                _alertText.ForeColor = UiPalette.TextSecondary;
                _alertRestartButton.Visible = false;
            }
            _alertCard.Invalidate(true);
            if (_alertRestartButton != null)
            {
                _alertRestartButton.Enabled = pending && !_busy;
            }
        }

        private void UpdateSidebarStatus()
        {
            if (_sidebarStatusLabel == null)
            {
                return;
            }
            bool pending = _state != null && _state.RequiresRestart;
            if (_runningCount > 0)
            {
                _sidebarStatusLabel.Text = "运行中（" + _runningCount.ToString() + " 个进程）";
                _sidebarStatusGlyph.ForeColor = UiPalette.Danger;
            }
            else
            {
                _sidebarStatusLabel.Text = "已退出";
                _sidebarStatusGlyph.ForeColor = UiPalette.Success;
            }
            if (_sidebarPendingLabel != null)
            {
                _sidebarPendingLabel.Visible = pending;
                _sidebarPendingLabel.Text = pending ? "需要重启电脑" : "";
            }
        }

        private void UpdateIdleStatus()
        {
            if (_state != null && _state.RequiresRestart)
            {
                SetStatus("需要重启电脑", UiPalette.WarningText);
            }
            else if (_runningCount > 0)
            {
                SetStatus("DSH 正在运行，请完全退出", UiPalette.Danger);
            }
            else
            {
                SetStatus("就绪", UiPalette.Primary);
            }
        }

        private void UpdateCoreRow()
        {
            if (_coreRow == null)
            {
                return;
            }
            if (_sourceStats == null)
            {
                _coreRow.Size.Text = "…";
            }
            else if (_sourceStats.Error != null)
            {
                _coreRow.Size.Text = "—";
            }
            else
            {
                _coreRow.Size.Text = FormatUtil.Bytes(_sourceStats.Bytes) + " · " + _sourceStats.Files.ToString("N0") + " 个文件";
            }
        }

        private void UpdateExtraRows()
        {
            if (_extraRows.Count == 0)
            {
                UpdateCoreRow();
                return;
            }
            HashSet<string> selected = ParseSelectedExtras(_settings.SelectedExtras);
            _loadingExtrasUi = true;
            try
            {
                foreach (KeyValuePair<string, ExtraRowControls> pair in _extraRows)
                {
                    ExtraRowControls row = pair.Value;
                    OptionalDataItem item = FindExtraItem(pair.Key);
                    if (item == null)
                    {
                        row.Title.Text = ExtraName(pair.Key);
                        row.Description.Text = "未找到";
                        row.Description.ForeColor = UiPalette.Muted;
                        row.Size.Text = "—";
                        row.Check.Checked = false;
                        row.Check.Enabled = false;
                        row.Title.ForeColor = UiPalette.Muted;
                        row.Size.ForeColor = UiPalette.DisabledText;
                        row.Title.Cursor = Cursors.Default;
                        row.Description.Cursor = Cursors.Default;
                        continue;
                    }

                    row.Title.Text = item.Title;
                    row.Check.Checked = false;
                    if (!item.Exists)
                    {
                        row.Description.Text = "未找到：" + (item.SourcePath ?? "");
                        row.Description.ForeColor = UiPalette.Muted;
                        row.Size.Text = "—";
                        row.Check.Enabled = false;
                        row.Title.ForeColor = UiPalette.Muted;
                        row.Size.ForeColor = UiPalette.DisabledText;
                        row.Title.Cursor = Cursors.Default;
                        row.Description.Cursor = Cursors.Default;
                    }
                    else if (item.IsLinked)
                    {
                        ExtraMoveRecord record = FindExtraRecord(pair.Key);
                        string destination = record != null && !string.IsNullOrEmpty(record.Destination)
                            ? " → " + record.Destination
                            : "";
                        row.Description.Text = "原位置已是目录联接（已迁移）" + destination;
                        row.Description.ForeColor = UiPalette.Muted;
                        row.Size.Text = "—";
                        row.Check.Enabled = false;
                        row.Title.ForeColor = UiPalette.Text;
                        row.Size.ForeColor = UiPalette.DisabledText;
                        row.Title.Cursor = Cursors.Default;
                        row.Description.Cursor = Cursors.Default;
                    }
                    else if (item.Error != null)
                    {
                        row.Description.Text = item.Error + " · " + (item.SourcePath ?? "");
                        row.Description.ForeColor = UiPalette.Danger;
                        row.Size.Text = "—";
                        row.Check.Enabled = false;
                        row.Title.ForeColor = UiPalette.Text;
                        row.Size.ForeColor = UiPalette.DisabledText;
                        row.Title.Cursor = Cursors.Default;
                        row.Description.Cursor = Cursors.Default;
                    }
                    else
                    {
                        row.Description.Text = item.SourcePath ?? "";
                        row.Description.ForeColor = UiPalette.Muted;
                        row.Size.Text = FormatUtil.Bytes(item.Bytes) + " · " + item.Files.ToString("N0") + " 个文件";
                        row.Check.Checked = selected.Contains(pair.Key);
                        row.Title.ForeColor = UiPalette.Text;
                        row.Size.ForeColor = UiPalette.Muted;
                        row.Title.Cursor = Cursors.Hand;
                        row.Description.Cursor = Cursors.Hand;
                    }
                }
            }
            finally
            {
                _loadingExtrasUi = false;
            }
            UpdateCoreRow();
        }

        private void PersistSelectedExtras(bool save)
        {
            List<string> selected = new List<string>();
            foreach (KeyValuePair<string, ExtraRowControls> pair in _extraRows)
            {
                if (!pair.Value.Check.Checked)
                {
                    continue;
                }
                OptionalDataItem item = FindExtraItem(pair.Key);
                if (item != null && item.Exists && !item.IsLinked && item.Error == null)
                {
                    selected.Add(pair.Key);
                }
            }
            selected.Sort(StringComparer.Ordinal);
            string value = string.Join(",", selected.ToArray());
            if (string.Equals(_settings.SelectedExtras ?? "", value, StringComparison.Ordinal))
            {
                return;
            }
            _settings.SelectedExtras = value;
            if (save)
            {
                try
                {
                    SettingsStore.Save(_settings);
                }
                catch
                {
                }
            }
        }

        private void UpdateExtrasSummary()
        {
            if (_extrasSummaryLabel == null)
            {
                return;
            }
            List<OptionalDataItem> selected = GetSelectedExtras();
            long bytes = 0;
            for (int i = 0; i < selected.Count; i++)
            {
                bytes += selected[i].Bytes;
            }
            _extrasSummaryLabel.Text = selected.Count > 0
                ? "已选 " + selected.Count.ToString() + " 项，约 " + FormatUtil.Bytes(bytes) + "。"
                : "还没有选择附加数据。";
            if (_extrasBackupHint != null)
            {
                _extrasBackupHint.Text = "旧备份：" + CountExistingBackups().ToString() + " 项";
            }
        }

        private void UpdateExtrasInfo()
        {
            if (_extrasSpaceLabel == null)
            {
                return;
            }
            string baseText = _extrasBaseBox == null ? "" : _extrasBaseBox.Text.Trim();
            if (baseText.Length == 0)
            {
                _extrasSpaceLabel.Text = "请选择附加数据根目录。";
                _extrasSpaceLabel.ForeColor = UiPalette.Muted;
                return;
            }
            try
            {
                string basePath = DshEnvironment.NormalizePath(baseText);
                long free = DshEnvironment.GetAvailableFreeSpace(basePath);
                List<OptionalDataItem> selected = GetSelectedExtras();
                long bytes = 0;
                for (int i = 0; i < selected.Count; i++)
                {
                    bytes += selected[i].Bytes;
                }
                string text = "目标盘剩余 " + FormatUtil.Bytes(free);
                if (selected.Count > 0)
                {
                    text += " · 已选约 " + FormatUtil.Bytes(bytes) + "（移动时会复制到该目录）";
                }
                _extrasSpaceLabel.Text = text;
                _extrasSpaceLabel.ForeColor = UiPalette.Muted;
            }
            catch (Exception ex)
            {
                _extrasSpaceLabel.Text = "无法检查目标盘剩余空间：" + ex.Message;
                _extrasSpaceLabel.ForeColor = UiPalette.Danger;
            }
        }

        private List<OptionalDataItem> GetSelectedExtras()
        {
            List<OptionalDataItem> selected = new List<OptionalDataItem>();
            if (_extraRows == null)
            {
                return selected;
            }
            foreach (KeyValuePair<string, ExtraRowControls> pair in _extraRows)
            {
                if (!pair.Value.Check.Checked)
                {
                    continue;
                }
                OptionalDataItem item = FindExtraItem(pair.Key);
                if (item != null && item.Exists && !item.IsLinked && item.Error == null)
                {
                    selected.Add(item);
                }
            }
            return selected;
        }

        private OptionalDataItem FindExtraItem(string id)
        {
            for (int i = 0; i < _extras.Count; i++)
            {
                if (string.Equals(_extras[i].Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return _extras[i];
                }
            }
            return null;
        }

        private ExtraMoveRecord FindExtraRecord(string id)
        {
            for (int i = 0; i < _extraRecords.Count; i++)
            {
                if (string.Equals(_extraRecords[i].Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return _extraRecords[i];
                }
            }
            return null;
        }

        private int CountExistingBackups()
        {
            int count = 0;
            for (int i = 0; i < _extraRecords.Count; i++)
            {
                string backup = _extraRecords[i].Backup;
                if (!string.IsNullOrEmpty(backup) && Directory.Exists(backup))
                {
                    count++;
                }
            }
            return count;
        }

        private static HashSet<string> ParseSelectedExtras(string value)
        {
            HashSet<string> result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(value))
            {
                return result;
            }
            string[] parts = value.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i].Trim();
                if (part.Length > 0)
                {
                    result.Add(part);
                }
            }
            return result;
        }

        private void ApplyExtraInteractivity()
        {
            if (_extraRows == null)
            {
                return;
            }
            bool idle = !_busy && !_refreshing;
            bool locked = _state != null && _state.RequiresRestart;
            bool canModify = idle && !locked;
            foreach (KeyValuePair<string, ExtraRowControls> pair in _extraRows)
            {
                ExtraRowControls row = pair.Value;
                OptionalDataItem item = FindExtraItem(pair.Key);
                bool available = item != null && item.Exists && !item.IsLinked && item.Error == null;
                row.Check.Enabled = canModify && available;
                row.Title.Cursor = (canModify && available) ? Cursors.Hand : Cursors.Default;
                row.Description.Cursor = (canModify && available) ? Cursors.Hand : Cursors.Default;
            }
        }

        private void RefreshButtonStates()
        {
            if (_btnRefresh == null)
            {
                return;
            }
            bool idle = !_busy && !_refreshing;
            bool locked = _state != null && _state.RequiresRestart;
            bool canModify = idle && !locked;
            _btnRefresh.Enabled = idle;
            _btnRefreshExtras.Enabled = idle;
            _btnBrowse.Enabled = canModify;
            _btnMigrate.Enabled = canModify &&
                _home != null &&
                _sourceStats != null &&
                _sourceStats.Error == null &&
                _sourceStats.Files > 0 &&
                _sourceStats.ReparsePoints == 0;
            bool currentExists = false;
            try
            {
                currentExists = _home != null && !string.IsNullOrEmpty(_home.EffectivePath) && Directory.Exists(_home.EffectivePath);
            }
            catch
            {
            }
            _btnOpen.Enabled = idle && currentExists;
            _btnManageExtras.Enabled = idle;
            _btnBrowseExtras.Enabled = canModify;
            _extrasBaseBox.Enabled = canModify;
            _chkRequireRestart.Enabled = canModify;
            _btnClearLog.Enabled = idle;
            _alertRestartButton.Enabled = !_busy && locked;

            bool stateActive = _state != null &&
                _state.HasLastMigration &&
                _home != null &&
                !string.IsNullOrEmpty(_state.LastDestination) &&
                DshEnvironment.SamePath(_home.EffectivePath, _state.LastDestination);
            bool oldExists = stateActive &&
                !string.IsNullOrEmpty(_state.LastSource) &&
                Directory.Exists(_state.LastSource);
            _btnRestore.Enabled = canModify && oldExists;
            _btnClean.Enabled = canModify && oldExists;

            bool extrasSelected = false;
            foreach (KeyValuePair<string, ExtraRowControls> pair in _extraRows)
            {
                if (pair.Value.Check.Checked)
                {
                    OptionalDataItem item = FindExtraItem(pair.Key);
                    if (item != null && item.Exists && !item.IsLinked && item.Error == null)
                    {
                        extrasSelected = true;
                        break;
                    }
                }
            }
            _btnMoveExtras.Enabled = canModify && extrasSelected;
            _btnCleanExtras.Enabled = canModify && CountExistingBackups() > 0;
            ApplyExtraInteractivity();
            RefreshWorkspaceButtons(idle, canModify);
            RefreshPathAuditButtons(idle, canModify);
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            if (_progress != null)
            {
                _progress.Indeterminate = busy;
                if (!busy)
                {
                    _progress.Value = 0;
                }
            }
            if (_btnMigrate != null)
            {
                _btnMigrate.Text = busy ? "处理中..." : "开始迁移主数据";
            }
            RefreshButtonStates();
        }

        private void SetStatus(string text, Color color)
        {
            if (IsDisposed || _statusLabel == null)
            {
                return;
            }
            _statusLabel.Text = text;
            _statusLabel.ForeColor = UiPalette.TextSecondary;
            if (_statusGlyph != null)
            {
                _statusGlyph.ForeColor = color;
            }
        }

        private void SetStatusSafe(string text, Color color)
        {
            if (IsDisposed)
            {
                return;
            }
            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action<string, Color>(SetStatus), text, color);
                }
                catch
                {
                }
                return;
            }
            SetStatus(text, color);
        }

        private void AppendLog(string message)
        {
            if (IsDisposed || _logBox == null)
            {
                return;
            }
            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action<string>(AppendLog), message);
                }
                catch
                {
                }
                return;
            }
            try
            {
                _logBox.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + message + Environment.NewLine);
                _logBox.SelectionStart = _logBox.TextLength;
                _logBox.ScrollToCaret();
            }
            catch
            {
            }
        }
    }
}
