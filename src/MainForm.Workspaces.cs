using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DshMover
{
    internal sealed partial class MainForm
    {
        private static ListView CreateDetailList(int x, int y, int width, int height, string[] columns, int[] widths)
        {
            ListView list = new ListView();
            list.Location = new Point(x, y);
            list.Size = new Size(width, height);
            list.View = View.Details;
            list.CheckBoxes = true;
            list.FullRowSelect = true;
            list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            list.MultiSelect = false;
            list.HideSelection = false;
            list.BorderStyle = BorderStyle.FixedSingle;
            list.BackColor = Color.White;
            list.ForeColor = UiPalette.Text;
            list.Font = UiPalette.FontBodySmall;
            for (int i = 0; i < columns.Length; i++)
            {
                list.Columns.Add(columns[i], widths[i], HorizontalAlignment.Left);
            }
            return list;
        }

        private void BuildWorkspacesPage()
        {
            _pageWorkspaces = CreatePage(true);
            AddPageHeader(_pageWorkspaces, "工作区", "搬家整个工作区，或把占用大的子目录移出到其他磁盘，原位置保留目录联接");

            _btnWsRefresh = MakeButton("重新检测", ModernButtonStyle.Secondary, "\uE72C", 108, 32);
            _btnWsRefresh.Location = new Point(PageWidth - ContentLeft - 108, 20);
            _btnWsRefresh.Click += BtnWsRefresh_Click;
            _pageWorkspaces.Controls.Add(_btnWsRefresh);

            RoundedPanel pickCard = AddCard(_pageWorkspaces, ContentLeft, 82, ContentWidth, 96);
            AddCardTitle(pickCard, "选择工作区", 16, 10);
            _wsCombo = new ComboBox();
            _wsCombo.Location = new Point(16, 36);
            _wsCombo.Size = new Size(ContentWidth - 32 - 128, 28);
            _wsCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _wsCombo.Font = UiPalette.FontMedium;
            _wsCombo.FlatStyle = FlatStyle.Flat;
            _wsCombo.SelectedIndexChanged += WsCombo_SelectedIndexChanged;
            pickCard.Controls.Add(_wsCombo);
            _btnWsBrowse = MakeButton("添加文件夹", ModernButtonStyle.Secondary, null, 112, 30);
            _btnWsBrowse.Location = new Point(ContentWidth - 16 - 112, 34);
            _btnWsBrowse.Font = UiPalette.FontMedium;
            _btnWsBrowse.Click += BtnWsBrowse_Click;
            pickCard.Controls.Add(_btnWsBrowse);
            _wsInfoLabel = AddLabel(pickCard, "正在检测工作区...", UiPalette.FontBodySmall, UiPalette.Muted, 16, 68, ContentWidth - 32, 20, true);

            RoundedPanel rootCard = AddCard(_pageWorkspaces, ContentLeft, 190, ContentWidth, 150);
            AddCardTitle(rootCard, "搬家整个工作区", 16, 10);
            AddLabel(rootCard, "把整个工作区复制到新根目录，校验后在原位置创建目录联接，旧数据保留为 *.dsh-mover-old 备份。", UiPalette.FontBodySmall, UiPalette.Muted, 16, 34, ContentWidth - 32, 20, true);
            AddLabel(rootCard, "新根目录", UiPalette.FontBodySmall, UiPalette.Muted, 16, 63, 64, 20, false);
            _wsBaseBox = new TextBox();
            _wsBaseBox.Location = new Point(86, 60);
            _wsBaseBox.Size = new Size(ContentWidth - 86 - 16 - 64 - 8, 28);
            _wsBaseBox.BorderStyle = BorderStyle.FixedSingle;
            _wsBaseBox.BackColor = Color.White;
            _wsBaseBox.ForeColor = UiPalette.Text;
            _wsBaseBox.Font = UiPalette.FontMedium;
            _wsBaseBox.Text = Relocator.GetDefaultBase(GetCurrentDshHomeQuietly(), "DSH-Workspaces");
            _wsBaseBox.TextChanged += WsBaseBox_TextChanged;
            rootCard.Controls.Add(_wsBaseBox);
            _btnWsBrowseBase = MakeButton("浏览", ModernButtonStyle.Secondary, null, 64, 30);
            _btnWsBrowseBase.Location = new Point(ContentWidth - 16 - 64, 58);
            _btnWsBrowseBase.Font = UiPalette.FontMedium;
            _btnWsBrowseBase.Click += BtnWsBrowseBase_Click;
            rootCard.Controls.Add(_btnWsBrowseBase);
            _btnWsMoveRoot = MakeButton("搬家整个工作区", ModernButtonStyle.Primary, null, 160, 34);
            _btnWsMoveRoot.Location = new Point(16, 100);
            _btnWsMoveRoot.Click += BtnWsMoveRoot_Click;
            rootCard.Controls.Add(_btnWsMoveRoot);
            _btnWsRestoreRoot = MakeButton("撤销上次搬家", ModernButtonStyle.Secondary, null, 124, 34);
            _btnWsRestoreRoot.Location = new Point(186, 100);
            _btnWsRestoreRoot.Font = UiPalette.FontMedium;
            _btnWsRestoreRoot.Click += BtnWsRestoreRoot_Click;
            rootCard.Controls.Add(_btnWsRestoreRoot);
            _btnWsCleanBackups = MakeButton("清理旧备份", ModernButtonStyle.Secondary, null, 110, 34);
            _btnWsCleanBackups.Location = new Point(320, 100);
            _btnWsCleanBackups.Font = UiPalette.FontMedium;
            _btnWsCleanBackups.Click += BtnWsCleanBackups_Click;
            rootCard.Controls.Add(_btnWsCleanBackups);
            _wsBackupLabel = AddLabel(rootCard, "旧备份：0 项", UiPalette.FontBodySmall, UiPalette.Muted, 444, 107, ContentWidth - 460, 20, true);

            RoundedPanel slimCard = AddCard(_pageWorkspaces, ContentLeft, 350, ContentWidth, 278);
            AddCardTitle(slimCard, "工作区瘦身", 16, 10);
            AddLabel(slimCard, "分析工作区下的直属文件夹；把占用大的目录移到瘦身根目录，原位置保留目录联接，可随时撤销。", UiPalette.FontBodySmall, UiPalette.Muted, 16, 34, ContentWidth - 32, 20, true);
            AddLabel(slimCard, "瘦身根目录", UiPalette.FontBodySmall, UiPalette.Muted, 16, 63, 82, 20, false);
            _wsSlimBox = new TextBox();
            _wsSlimBox.Location = new Point(100, 60);
            _wsSlimBox.Size = new Size(ContentWidth - 100 - 16 - 64 - 8, 28);
            _wsSlimBox.BorderStyle = BorderStyle.FixedSingle;
            _wsSlimBox.BackColor = Color.White;
            _wsSlimBox.ForeColor = UiPalette.Text;
            _wsSlimBox.Font = UiPalette.FontMedium;
            _wsSlimBox.Text = Relocator.GetDefaultBase(GetCurrentDshHomeQuietly(), "DSH-Slim");
            _wsSlimBox.TextChanged += WsSlimBox_TextChanged;
            slimCard.Controls.Add(_wsSlimBox);
            _btnWsBrowseSlim = MakeButton("浏览", ModernButtonStyle.Secondary, null, 64, 30);
            _btnWsBrowseSlim.Location = new Point(ContentWidth - 16 - 64, 58);
            _btnWsBrowseSlim.Font = UiPalette.FontMedium;
            _btnWsBrowseSlim.Click += BtnWsBrowseSlim_Click;
            slimCard.Controls.Add(_btnWsBrowseSlim);
            _btnWsAnalyze = MakeButton("分析子目录", ModernButtonStyle.Secondary, null, 120, 32);
            _btnWsAnalyze.Location = new Point(16, 100);
            _btnWsAnalyze.Font = UiPalette.FontMedium;
            _btnWsAnalyze.Click += BtnWsAnalyze_Click;
            slimCard.Controls.Add(_btnWsAnalyze);
            _btnWsMoveSlim = MakeButton("移动选中子目录", ModernButtonStyle.Primary, null, 150, 32);
            _btnWsMoveSlim.Location = new Point(146, 100);
            _btnWsMoveSlim.Click += BtnWsMoveSlim_Click;
            slimCard.Controls.Add(_btnWsMoveSlim);
            _wsSlimHint = AddLabel(slimCard, "先点击“分析子目录”，再勾选要移出的目录。", UiPalette.FontBodySmall, UiPalette.Muted, 310, 106, ContentWidth - 326, 20, true);
            _wsSlimList = CreateDetailList(16, 142, ContentWidth - 32, 122, new string[] { "目录", "大小", "文件数", "状态" }, new int[] { 280, 110, 90, 320 });
            _wsSlimList.ItemChecked += SlimItemChecked;
            slimCard.Controls.Add(_wsSlimList);

            AddLabel(_pageWorkspaces, "工作区搬家与瘦身都只在本机执行，必须完全退出 DeepSeek Harness 后操作，旧数据不会自动删除。", UiPalette.FontBodySmall, UiPalette.Muted, ContentLeft, 636, ContentWidth, 18, true);
        }

        private WorkspaceInfo SelectedWorkspace
        {
            get
            {
                if (_wsCombo == null)
                {
                    return null;
                }
                int index = _wsCombo.SelectedIndex;
                if (index < 0 || index >= _wsItems.Count)
                {
                    return null;
                }
                return _wsItems[index];
            }
        }

        private static string GetCurrentDshHomeQuietly()
        {
            try
            {
                DshHomeInfo info = DshEnvironment.GetHomeInfo();
                return info == null ? null : info.EffectivePath;
            }
            catch
            {
                return null;
            }
        }

        private async Task LoadWorkspacesAsync(bool force)
        {
            string dshHome = _home != null ? _home.EffectivePath : null;
            string error = null;
            List<WorkspaceInfo> detected = await Task.Run(delegate
            {
                string e;
                List<WorkspaceInfo> list = WorkspaceRegistry.Detect(dshHome, out e);
                error = e;
                return list;
            });
            if (IsDisposed)
            {
                return;
            }
            _wsItems = detected ?? new List<WorkspaceInfo>();
            _loadingWorkspaces = true;
            _wsCombo.Items.Clear();
            foreach (WorkspaceInfo workspace in _wsItems)
            {
                _wsCombo.Items.Add(workspace.DisplayName);
            }
            _loadingWorkspaces = false;

            if (string.IsNullOrWhiteSpace(_wsBaseBox.Text))
            {
                _wsBaseBox.Text = Relocator.GetDefaultBase(dshHome, "DSH-Workspaces");
            }
            if (string.IsNullOrWhiteSpace(_wsSlimBox.Text))
            {
                _wsSlimBox.Text = Relocator.GetDefaultBase(dshHome, "DSH-Slim");
            }
            UpdateWorkspaceBackupLabel();

            if (_wsItems.Count == 0)
            {
                _wsInfoLabel.Text = error ?? "未找到已注册的工作区。可点击“添加文件夹”手动选择。";
                _wsSlimList.Items.Clear();
                _wsCandidates.Clear();
                RefreshButtonStates();
                return;
            }
            _wsCombo.SelectedIndex = 0;
            await RefreshWorkspaceInfoAsync();
        }

        private async void WsCombo_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_loadingWorkspaces || _busy)
            {
                return;
            }
            _wsSlimList.Items.Clear();
            _wsCandidates.Clear();
            _wsSlimHint.Text = "先点击“分析子目录”，再勾选要移出的目录。";
            await RefreshWorkspaceInfoAsync();
        }

        private async Task RefreshWorkspaceInfoAsync()
        {
            WorkspaceInfo workspace = SelectedWorkspace;
            if (workspace == null)
            {
                _wsInfoLabel.Text = "请选择一个工作区。";
                RefreshButtonStates();
                return;
            }
            int version = ++_wsScanVersion;
            SetStatus("正在检查工作区：" + (workspace.Title ?? workspace.Path) + "...", UiPalette.Primary);
            SetWorkspaceInfoText(workspace, true);
            await Task.Run(delegate
            {
                WorkspaceRegistry.Scan(workspace);
            });
            if (IsDisposed || version != _wsScanVersion)
            {
                return;
            }
            SetWorkspaceInfoText(workspace, false);
            SetStatus("就绪", UiPalette.Primary);
            RefreshButtonStates();
        }

        private void SetWorkspaceInfoText(WorkspaceInfo workspace, bool scanning)
        {
            if (_wsInfoLabel == null || workspace == null)
            {
                return;
            }
            string path = workspace.Path ?? "";
            if (scanning)
            {
                _wsInfoLabel.Text = "路径：" + path + "  ·  正在检查大小和安全性...";
                return;
            }
            string state;
            if (!workspace.Exists)
            {
                state = workspace.Error ?? "目录不存在";
            }
            else if (workspace.IsLinked)
            {
                state = "已通过目录联接指向其他位置";
            }
            else if (workspace.Error != null)
            {
                state = workspace.Error;
            }
            else
            {
                state = FormatUtil.Bytes(workspace.Bytes) + "  ·  " + workspace.Files.ToString("N0") + " 个文件";
            }
            _wsInfoLabel.Text = "路径：" + path + "  ·  " + state;
        }

        private void UpdateWorkspaceBackupLabel()
        {
            if (_wsBackupLabel == null)
            {
                return;
            }
            int count = 0;
            try
            {
                count = _wsStore.WithExistingBackups().Count;
            }
            catch
            {
            }
            _wsBackupLabel.Text = "旧备份：" + count.ToString() + " 项";
        }

        private void BtnWsRefresh_Click(object sender, EventArgs e)
        {
            if (_busy || _refreshing)
            {
                return;
            }
            RunWorkspaceRefreshAsync();
        }

        private async void RunWorkspaceRefreshAsync()
        {
            _refreshing = true;
            RefreshButtonStates();
            try
            {
                await LoadWorkspacesAsync(true);
            }
            catch (Exception ex)
            {
                AppendLog("刷新工作区失败：" + ex.Message);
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

        private async void BtnWsBrowse_Click(object sender, EventArgs e)
        {
            if (_busy || _refreshing)
            {
                return;
            }
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选择要搬家的 DeepSeek 工作区文件夹";
                dialog.ShowNewFolderButton = false;
                WorkspaceInfo current = SelectedWorkspace;
                dialog.SelectedPath = current != null && Directory.Exists(current.Path) ? current.Path : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }
                string path;
                try
                {
                    path = DshEnvironment.NormalizePath(dialog.SelectedPath);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "路径无效：" + ex.Message, "无法添加", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                for (int i = 0; i < _wsItems.Count; i++)
                {
                    if (DshEnvironment.SamePath(_wsItems[i].Path, path))
                    {
                        _wsCombo.SelectedIndex = i;
                        return;
                    }
                }
                WorkspaceInfo workspace = new WorkspaceInfo();
                workspace.Path = path;
                workspace.Title = Path.GetFileName(path.TrimEnd('\\'));
                if (string.IsNullOrEmpty(workspace.Title))
                {
                    workspace.Title = path;
                }
                workspace.Exists = Directory.Exists(path);
                _wsItems.Add(workspace);
                _loadingWorkspaces = true;
                _wsCombo.Items.Add(workspace.DisplayName);
                _loadingWorkspaces = false;
                _wsCombo.SelectedIndex = _wsItems.Count - 1;
                _wsSlimList.Items.Clear();
                _wsCandidates.Clear();
                await RefreshWorkspaceInfoAsync();
            }
        }

        private void WsBaseBox_TextChanged(object sender, EventArgs e)
        {
            RefreshButtonStates();
        }

        private void WsSlimBox_TextChanged(object sender, EventArgs e)
        {
            RefreshButtonStates();
        }

        private void BtnWsBrowseBase_Click(object sender, EventArgs e)
        {
            if (_busy || _refreshing)
            {
                return;
            }
            SelectFolderInto(_wsBaseBox, "选择工作区搬家后的新根目录（建议选择 E 盘或 D 盘）");
        }

        private void BtnWsBrowseSlim_Click(object sender, EventArgs e)
        {
            if (_busy || _refreshing)
            {
                return;
            }
            SelectFolderInto(_wsSlimBox, "选择工作区瘦身后的根目录（建议选择 E 盘或 D 盘）");
        }

        private void SelectFolderInto(TextBox box, string description)
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = description;
                dialog.ShowNewFolderButton = true;
                string current = box.Text.Trim();
                dialog.SelectedPath = Directory.Exists(current) ? current : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    box.Text = dialog.SelectedPath;
                }
            }
        }

        private async void BtnWsMoveRoot_Click(object sender, EventArgs e)
        {
            if (_busy || _refreshing)
            {
                return;
            }
            if (_state != null && _state.RequiresRestart)
            {
                ShowRestartPrompt("需要先重启电脑。\n\n请完成 DSH_HOME 迁移的重启要求后，再搬家工作区。", "请保存其他程序中的工作。");
                return;
            }
            try
            {
                WorkspaceInfo workspace = SelectedWorkspace;
                if (workspace == null)
                {
                    MessageBox.Show(this, "请先选择一个工作区。", "还没有选择", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                if (!workspace.Exists)
                {
                    MessageBox.Show(this, "工作区目录不存在：\n\n" + (workspace.Path ?? ""), "找不到目录", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (workspace.IsLinked)
                {
                    MessageBox.Show(this, "这个工作区已经通过目录联接移动过，无需再次搬家。", "无需搬家", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                string basePath = _wsBaseBox.Text.Trim();
                if (basePath.Length == 0)
                {
                    MessageBox.Show(this, "请先选择工作区搬家的新根目录。", "还没有目录", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                string baseNorm;
                try
                {
                    baseNorm = DshEnvironment.NormalizePath(basePath);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "新根目录无效：" + ex.Message, "目录无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (LongPathUtil.IsRootPath(baseNorm))
                {
                    MessageBox.Show(this, "新根目录不能是磁盘根目录。", "目录无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                string folderName = Path.GetFileName(workspace.Path.TrimEnd('\\'));
                if (string.IsNullOrEmpty(folderName))
                {
                    folderName = workspace.Title ?? "workspace";
                }
                string destination = Path.Combine(baseNorm, folderName);
                RelocItem item = new RelocItem();
                item.Id = Relocator.RootRecordPrefix + workspace.Path;
                item.Title = "工作区 " + (workspace.Title ?? folderName);
                item.SourcePath = workspace.Path;
                item.DestinationPath = destination;
                List<RelocItem> items = new List<RelocItem>();
                items.Add(item);

                SetStatus("正在检查 DSH 进程...", UiPalette.Primary);
                List<string> running = await DetectRunningAsync();
                if (IsDisposed)
                {
                    return;
                }
                if (running.Count > 0)
                {
                    MessageBox.Show(this, "检测到 DeepSeek Harness 正在运行。\n\n请完全退出 DSH（包括右下角系统托盘图标），再搬家工作区。", "请先退出 DSH", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                List<string> protectedPaths = new List<string>();
                if (_home != null && !string.IsNullOrWhiteSpace(_home.EffectivePath))
                {
                    protectedPaths.Add(_home.EffectivePath);
                }
                RelocPlan plan = Relocator.BuildPlan(items, protectedPaths);
                if (!plan.Ok)
                {
                    SetStatus("检查未通过", UiPalette.Danger);
                    MessageBox.Show(this, plan.Error, "还不能搬家工作区", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    RefreshButtonStates();
                    return;
                }
                string confirmText =
                    "即将搬家整个工作区：\n\n" +
                    "原位置：" + workspace.Path + "\n" +
                    "新位置：" + destination + "\n" +
                    "数据量：" + FormatUtil.Bytes(item.Bytes) + "，" + item.Files.ToString("N0") + " 个文件\n\n" +
                    "• 原位置会改名为 *.dsh-mover-old 备份，并创建目录联接指向新位置\n" +
                    "• DeepSeek Harness 仍按原路径访问工作区，历史会话不受影响\n" +
                    "• 旧备份不会自动删除；确认正常后可点击“清理旧备份”\n" +
                    "• 请确保 DeepSeek Harness 已完全退出\n\n是否继续？";
                DialogResult answer = MessageBox.Show(this, confirmText, "确认搬家工作区", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (answer != DialogResult.Yes)
                {
                    return;
                }

                SetBusy(true);
                SetStatus("正在搬家工作区，请勿打开 DSH...", UiPalette.Primary);
                AppendLog("用户确认搬家工作区：" + workspace.Path + " → " + destination);
                Func<ExtraMoveResult> work = delegate
                {
                    return Relocator.MoveAll(items, _wsStore, true, AppendLog);
                };
                ExtraMoveResult result = await Task.Run(work);
                if (IsDisposed)
                {
                    return;
                }
                SetBusy(false);
                UpdateWorkspaceBackupLabel();
                await RefreshWorkspaceInfoAsync();
                if (IsDisposed)
                {
                    return;
                }
                if (result.Error != null)
                {
                    SetStatus("工作区搬家未完成", UiPalette.Danger);
                    AppendLog("工作区搬家未完成：" + result.Error);
                    MessageBox.Show(this, result.Error, "工作区搬家未完成", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                SetStatus("工作区搬家完成", UiPalette.SuccessText);
                AppendLog("工作区搬家完成：" + workspace.Path + " → " + destination);
                MessageBox.Show(
                    this,
                    "工作区已搬家到新位置。\n\n" +
                    "原位置已创建目录联接，DeepSeek Harness 仍可按原路径访问。\n" +
                    "旧数据保留为 *.dsh-mover-old 备份；确认 DSH 正常工作后，可以点击“清理旧备份”。",
                    "工作区搬家完成",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    SetBusy(false);
                    SetStatus("工作区搬家失败", UiPalette.Danger);
                    AppendLog("工作区搬家异常：" + ex.Message);
                    MessageBox.Show(this, "搬家工作区时发生异常：\n\n" + ex.Message, "搬家未完成", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    RefreshButtonStates();
                }
            }
        }

        private async void BtnWsAnalyze_Click(object sender, EventArgs e)
        {
            if (_busy || _refreshing)
            {
                return;
            }
            if (_state != null && _state.RequiresRestart)
            {
                return;
            }
            await AnalyzeWorkspaceAsync(true);
        }

        private async Task AnalyzeWorkspaceAsync(bool announce)
        {
            WorkspaceInfo workspace = SelectedWorkspace;
            if (workspace == null)
            {
                return;
            }
            if (!workspace.Exists && !Directory.Exists(workspace.Path))
            {
                MessageBox.Show(this, "工作区目录不存在：\n\n" + (workspace.Path ?? ""), "找不到目录", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            SetBusy(true);
            SetStatus("正在分析工作区子目录...", UiPalette.Primary);
            string error = null;
            List<SlimCandidate> found = null;
            Func<List<SlimCandidate>> work = delegate
            {
                string e;
                List<SlimCandidate> list = WorkspaceRegistry.ScanSubdirectories(workspace.Path, out e);
                error = e;
                return list;
            };
            found = await Task.Run(work);
            if (IsDisposed)
            {
                return;
            }
            SetBusy(false);
            _wsCandidates = found ?? new List<SlimCandidate>();
            PopulateSlimList();
            if (error != null)
            {
                _wsSlimHint.Text = error;
                SetStatus("分析子目录失败", UiPalette.Danger);
                if (announce)
                {
                    MessageBox.Show(this, error, "无法分析工作区", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            else
            {
                _wsSlimHint.Text = "发现 " + _wsCandidates.Count.ToString() + " 个子目录，勾选要移出的目录（带错误提示的不会移动）。";
                SetStatus("分析完成", UiPalette.Primary);
                AppendLog("已分析工作区子目录：" + workspace.Path + "，共 " + _wsCandidates.Count.ToString() + " 个。");
            }
            RefreshButtonStates();
        }

        private void PopulateSlimList()
        {
            if (_wsSlimList == null)
            {
                return;
            }
            _wsSlimList.BeginUpdate();
            try
            {
                _wsSlimList.Items.Clear();
                foreach (SlimCandidate candidate in _wsCandidates)
                {
                    ListViewItem row = new ListViewItem(candidate.Name);
                    row.SubItems.Add(FormatUtil.Bytes(candidate.Bytes));
                    row.SubItems.Add(candidate.Files.ToString("N0"));
                    string state = candidate.Error ?? "可移动";
                    row.SubItems.Add(state);
                    row.Tag = candidate;
                    row.Checked = false;
                    if (candidate.Error != null)
                    {
                        row.ForeColor = UiPalette.Muted;
                    }
                    _wsSlimList.Items.Add(row);
                }
            }
            finally
            {
                _wsSlimList.EndUpdate();
            }
        }

        private void SlimItemChecked(object sender, ItemCheckedEventArgs e)
        {
            RefreshButtonStates();
        }

        private List<SlimCandidate> GetCheckedSlimCandidates(out int skipped)
        {
            skipped = 0;
            List<SlimCandidate> checkedItems = new List<SlimCandidate>();
            foreach (ListViewItem row in _wsSlimList.Items)
            {
                if (!row.Checked)
                {
                    continue;
                }
                SlimCandidate candidate = row.Tag as SlimCandidate;
                if (candidate == null)
                {
                    continue;
                }
                if (candidate.Error != null)
                {
                    skipped++;
                    continue;
                }
                checkedItems.Add(candidate);
            }
            return checkedItems;
        }

        private async void BtnWsMoveSlim_Click(object sender, EventArgs e)
        {
            if (_busy || _refreshing)
            {
                return;
            }
            if (_state != null && _state.RequiresRestart)
            {
                ShowRestartPrompt("需要先重启电脑。\n\n请完成 DSH_HOME 迁移的重启要求后，再做工作区瘦身。", "请保存其他程序中的工作。");
                return;
            }
            try
            {
                WorkspaceInfo workspace = SelectedWorkspace;
                if (workspace == null)
                {
                    MessageBox.Show(this, "请先选择一个工作区。", "还没有选择", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                int skipped;
                List<SlimCandidate> checkedItems = GetCheckedSlimCandidates(out skipped);
                if (checkedItems.Count == 0)
                {
                    MessageBox.Show(this, "请先在列表中勾选要移出的子目录。", "还没有选择", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                string slimRoot = _wsSlimBox.Text.Trim();
                if (slimRoot.Length == 0)
                {
                    MessageBox.Show(this, "请先选择瘦身根目录。", "还没有目录", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                string slimNorm;
                try
                {
                    slimNorm = DshEnvironment.NormalizePath(slimRoot);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "瘦身根目录无效：" + ex.Message, "目录无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (LongPathUtil.IsRootPath(slimNorm))
                {
                    MessageBox.Show(this, "瘦身根目录不能是磁盘根目录。", "目录无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                string workspaceFolder = Path.GetFileName(workspace.Path.TrimEnd('\\'));
                if (string.IsNullOrEmpty(workspaceFolder))
                {
                    workspaceFolder = workspace.Title ?? "workspace";
                }
                List<RelocItem> items = new List<RelocItem>();
                long totalBytes = 0;
                foreach (SlimCandidate candidate in checkedItems)
                {
                    RelocItem item = new RelocItem();
                    item.Id = Relocator.SlimRecordPrefix + candidate.Path;
                    item.Title = (workspace.Title ?? workspaceFolder) + " / " + candidate.Name;
                    item.SourcePath = candidate.Path;
                    item.DestinationPath = Path.Combine(slimNorm, workspaceFolder, candidate.Name);
                    item.Bytes = candidate.Bytes;
                    item.Files = candidate.Files;
                    totalBytes += candidate.Bytes;
                    items.Add(item);
                }

                SetStatus("正在检查 DSH 进程...", UiPalette.Primary);
                List<string> running = await DetectRunningAsync();
                if (IsDisposed)
                {
                    return;
                }
                if (running.Count > 0)
                {
                    MessageBox.Show(this, "检测到 DeepSeek Harness 正在运行。\n\n请完全退出 DSH（包括右下角系统托盘图标），再做工作区瘦身。", "请先退出 DSH", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                List<string> protectedPaths = new List<string>();
                if (_home != null && !string.IsNullOrWhiteSpace(_home.EffectivePath))
                {
                    protectedPaths.Add(_home.EffectivePath);
                }
                RelocPlan plan = Relocator.BuildPlan(items, protectedPaths);
                if (!plan.Ok)
                {
                    SetStatus("检查未通过", UiPalette.Danger);
                    MessageBox.Show(this, plan.Error, "还不能移动子目录", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    RefreshButtonStates();
                    return;
                }
                string listText = "";
                for (int i = 0; i < items.Count && i < 8; i++)
                {
                    listText += "• " + items[i].SourcePath + " → " + items[i].DestinationPath + "\n";
                }
                if (items.Count > 8)
                {
                    listText += "… 以及其他 " + (items.Count - 8).ToString() + " 个目录\n";
                }
                string confirmText =
                    "即将移出 " + items.Count.ToString() + " 个目录（共 " + FormatUtil.Bytes(totalBytes) + "）：\n\n" + listText + "\n" +
                    "原位置会改名为 *.dsh-mover-old 备份，并创建目录联接指向新位置。\n" +
                    "DeepSeek Harness 仍按原路径访问这些目录。\n" +
                    (skipped > 0 ? "有 " + skipped.ToString() + " 个勾选项带错误提示，本次不会移动。\n" : "") +
                    "\n请确保 DeepSeek Harness 已完全退出。是否继续？";
                DialogResult answer = MessageBox.Show(this, confirmText, "确认工作区瘦身", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (answer != DialogResult.Yes)
                {
                    return;
                }

                SetBusy(true);
                SetStatus("正在移动子目录，请勿打开 DSH...", UiPalette.Primary);
                AppendLog("用户确认移出 " + items.Count.ToString() + " 个工作区子目录。");
                Func<ExtraMoveResult> work = delegate
                {
                    return Relocator.MoveAll(items, _wsStore, true, AppendLog);
                };
                ExtraMoveResult result = await Task.Run(work);
                if (IsDisposed)
                {
                    return;
                }
                SetBusy(false);
                UpdateWorkspaceBackupLabel();
                await AnalyzeWorkspaceAsync(false);
                if (IsDisposed)
                {
                    return;
                }
                if (result.Error != null)
                {
                    SetStatus("子目录移动未完成", UiPalette.Danger);
                    AppendLog("工作区瘦身未完成：" + result.Error);
                    string message = result.Error;
                    if (result.Moved.Count > 0)
                    {
                        message += "\n\n已成功移出 " + result.Moved.Count.ToString() + " 个目录，其余未移动。";
                    }
                    MessageBox.Show(this, message, "工作区瘦身未完成", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                SetStatus("工作区瘦身完成", UiPalette.SuccessText);
                AppendLog("工作区瘦身完成，共移出 " + result.Moved.Count.ToString() + " 个目录。");
                MessageBox.Show(
                    this,
                    "已移出 " + result.Moved.Count.ToString() + " 个目录。\n\n" +
                    "原位置已创建目录联接，DeepSeek Harness 仍可按原路径访问。\n" +
                    "旧数据保留为 *.dsh-mover-old 备份；确认 DSH 正常工作后，可以点击“清理旧备份”。",
                    "工作区瘦身完成",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    SetBusy(false);
                    SetStatus("工作区瘦身失败", UiPalette.Danger);
                    AppendLog("工作区瘦身异常：" + ex.Message);
                    MessageBox.Show(this, "移动子目录时发生异常：\n\n" + ex.Message, "移动未完成", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    RefreshButtonStates();
                }
            }
        }

        private async void BtnWsCleanBackups_Click(object sender, EventArgs e)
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
                List<ExtraMoveRecord> backups = _wsStore.WithExistingBackups();
                if (backups.Count == 0)
                {
                    MessageBox.Show(this, "没有需要清理的工作区旧备份。", "无需清理", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
                    "清理将永久删除以下工作区旧备份：\n\n" + backupList +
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
                SetStatus("正在清理工作区旧备份...", UiPalette.Primary);
                AppendLog("开始清理工作区旧备份。");
                string cleanError = null;
                int cleaned = 0;
                Func<int> work = delegate
                {
                    string err;
                    int count = Relocator.CleanBackups(_wsStore, AppendLog, out err);
                    cleanError = err;
                    return count;
                };
                cleaned = await Task.Run(work);
                if (IsDisposed)
                {
                    return;
                }
                SetBusy(false);
                UpdateWorkspaceBackupLabel();
                if (cleanError != null)
                {
                    SetStatus("旧备份清理未完全成功", UiPalette.WarningText);
                    AppendLog("工作区旧备份清理未完全成功：" + cleanError);
                    MessageBox.Show(this, "已清理 " + cleaned.ToString() + " 个旧备份，但存在失败：\n\n" + cleanError, "清理未完全成功", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                SetStatus("工作区旧备份已清理", UiPalette.SuccessText);
                AppendLog("工作区旧备份清理完成，共 " + cleaned.ToString() + " 个。");
                MessageBox.Show(this, "已清理 " + cleaned.ToString() + " 个工作区旧备份。", "清理完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    SetBusy(false);
                    SetStatus("清理旧备份失败", UiPalette.Danger);
                    AppendLog("清理工作区旧备份异常：" + ex.Message);
                    MessageBox.Show(this, "清理旧备份时发生异常：\n\n" + ex.Message, "清理未完成", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    RefreshButtonStates();
                }
            }
        }

        private bool HasRootBackups()
        {
            try
            {
                List<ExtraMoveRecord> records = _wsStore.Load();
                for (int i = 0; i < records.Count; i++)
                {
                    if (!string.IsNullOrEmpty(records[i].Id) &&
                        records[i].Id.StartsWith(Relocator.RootRecordPrefix, StringComparison.OrdinalIgnoreCase) &&
                        Directory.Exists(records[i].Backup))
                    {
                        return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private async void BtnWsRestoreRoot_Click(object sender, EventArgs e)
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
                if (!HasRootBackups())
                {
                    MessageBox.Show(this, "没有可撤销的工作区搬家记录。", "无需撤销", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                List<string> running = await DetectRunningAsync();
                if (IsDisposed)
                {
                    return;
                }
                if (running.Count > 0)
                {
                    MessageBox.Show(this, "检测到 DeepSeek Harness 正在运行。请完全退出 DSH 后再撤销搬家。", "请先退出 DSH", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                DialogResult answer = MessageBox.Show(
                    this,
                    "将撤销工作区搬家：\n\n" +
                    "• 移除原位置的目录联接\n" +
                    "• 把 *.dsh-mover-old 备份恢复回原位置\n" +
                    "• 删除新位置中的搬家副本\n\n" +
                    "请确保 DeepSeek Harness 已完全退出。是否继续？",
                    "确认撤销工作区搬家",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (answer != DialogResult.Yes)
                {
                    return;
                }

                SetBusy(true);
                SetStatus("正在撤销工作区搬家...", UiPalette.Primary);
                AppendLog("开始撤销工作区搬家。");
                string rollbackError = null;
                int restored = 0;
                Func<int> work = delegate
                {
                    string err;
                    int count = Relocator.RollbackRecords(_wsStore, Relocator.RootRecordPrefix, AppendLog, out err);
                    rollbackError = err;
                    return count;
                };
                restored = await Task.Run(work);
                if (IsDisposed)
                {
                    return;
                }
                SetBusy(false);
                UpdateWorkspaceBackupLabel();
                await RefreshWorkspaceInfoAsync();
                if (IsDisposed)
                {
                    return;
                }
                if (rollbackError != null)
                {
                    SetStatus("撤销未完全成功", UiPalette.WarningText);
                    AppendLog("撤销工作区搬家未完全成功：" + rollbackError);
                    MessageBox.Show(this, "已恢复 " + restored.ToString() + " 个工作区，但存在失败：\n\n" + rollbackError, "撤销未完全成功", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                SetStatus("工作区搬家已撤销", UiPalette.SuccessText);
                AppendLog("工作区搬家已撤销，共 " + restored.ToString() + " 个。");
                MessageBox.Show(this, "已撤销 " + restored.ToString() + " 个工作区搬家。", "撤销完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    SetBusy(false);
                    SetStatus("撤销失败", UiPalette.Danger);
                    AppendLog("撤销工作区搬家异常：" + ex.Message);
                    MessageBox.Show(this, "撤销时发生异常：\n\n" + ex.Message, "撤销未完成", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    RefreshButtonStates();
                }
            }
        }

        private void RefreshWorkspaceButtons(bool idle, bool canModify)
        {
            if (_btnWsRefresh == null || _wsCombo == null)
            {
                return;
            }
            WorkspaceInfo workspace = SelectedWorkspace;
            bool wsSelected = workspace != null;
            bool wsMovable = wsSelected && workspace.Exists && !workspace.IsLinked && workspace.Error == null;
            _btnWsRefresh.Enabled = idle;
            _wsCombo.Enabled = idle;
            _btnWsBrowse.Enabled = canModify;
            _wsBaseBox.Enabled = canModify;
            _btnWsBrowseBase.Enabled = canModify;
            _btnWsMoveRoot.Enabled = canModify && wsMovable;
            _btnWsRestoreRoot.Enabled = canModify && HasRootBackups();
            _btnWsCleanBackups.Enabled = false;
            try
            {
                _btnWsCleanBackups.Enabled = canModify && _wsStore.WithExistingBackups().Count > 0;
            }
            catch
            {
            }
            _wsSlimBox.Enabled = canModify;
            _btnWsBrowseSlim.Enabled = canModify;
            _btnWsAnalyze.Enabled = canModify && wsSelected && (workspace.Exists || Directory.Exists(workspace.Path));
            bool anyChecked = false;
            if (_wsSlimList != null)
            {
                foreach (ListViewItem row in _wsSlimList.Items)
                {
                    if (row.Checked)
                    {
                        SlimCandidate candidate = row.Tag as SlimCandidate;
                        if (candidate != null && candidate.Error == null)
                        {
                            anyChecked = true;
                            break;
                        }
                    }
                }
            }
            _btnWsMoveSlim.Enabled = canModify && wsSelected && anyChecked;
        }
    }
}
