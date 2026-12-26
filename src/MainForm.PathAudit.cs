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
        private void BuildPathAuditPage()
        {
            _pagePathAudit = CreatePage(true);
            AddPageHeader(_pagePathAudit, "路径修复", "检查迁移后仍指向旧路径的配置文件，确认后再修复");

            RoundedPanel pathsCard = AddCard(_pagePathAudit, ContentLeft, 82, ContentWidth, 152);
            AddCardTitle(pathsCard, "旧路径 → 新路径", 16, 10);
            AddLabel(pathsCard, "旧路径", UiPalette.FontBodySmall, UiPalette.Muted, 16, 44, 64, 20, false);
            _auditOldBox = new TextBox();
            _auditOldBox.Location = new Point(86, 40);
            _auditOldBox.Size = new Size(ContentWidth - 86 - 16, 28);
            _auditOldBox.BorderStyle = BorderStyle.FixedSingle;
            _auditOldBox.BackColor = Color.White;
            _auditOldBox.ForeColor = UiPalette.Text;
            _auditOldBox.Font = UiPalette.FontMedium;
            _auditOldBox.TextChanged += AuditBox_TextChanged;
            pathsCard.Controls.Add(_auditOldBox);
            AddLabel(pathsCard, "新路径", UiPalette.FontBodySmall, UiPalette.Muted, 16, 80, 64, 20, false);
            _auditNewBox = new TextBox();
            _auditNewBox.Location = new Point(86, 76);
            _auditNewBox.Size = new Size(ContentWidth - 86 - 16, 28);
            _auditNewBox.BorderStyle = BorderStyle.FixedSingle;
            _auditNewBox.BackColor = Color.White;
            _auditNewBox.ForeColor = UiPalette.Text;
            _auditNewBox.Font = UiPalette.FontMedium;
            _auditNewBox.TextChanged += AuditBox_TextChanged;
            pathsCard.Controls.Add(_auditNewBox);
            _btnAuditScan = MakeButton("扫描配置文件", ModernButtonStyle.Primary, null, 140, 32);
            _btnAuditScan.Location = new Point(16, 110);
            _btnAuditScan.Click += BtnAuditScan_Click;
            pathsCard.Controls.Add(_btnAuditScan);
            _auditHint = AddLabel(pathsCard, "只处理 DSH_HOME 中的配置文本文件；修复前自动写入 *.dsh-mover-bak-时间戳 备份。", UiPalette.FontBodySmall, UiPalette.Muted, 170, 116, ContentWidth - 186, 20, true);

            RoundedPanel resultCard = AddCard(_pagePathAudit, ContentLeft, 246, ContentWidth, 350);
            AddCardTitle(resultCard, "匹配结果", 16, 10);
            _auditSummaryLabel = AddLabel(resultCard, "填写路径后点击“扫描配置文件”。", UiPalette.FontBodySmall, UiPalette.Muted, 16, 34, ContentWidth - 32, 20, true);
            _auditList = CreateDetailList(16, 60, ContentWidth - 32, 232, new string[] { "文件", "行", "匹配内容" }, new int[] { 340, 50, 380 });
            _auditList.ItemChecked += AuditItemChecked;
            resultCard.Controls.Add(_auditList);
            _btnAuditFix = MakeButton("修复选中的文件", ModernButtonStyle.Primary, null, 160, 36);
            _btnAuditFix.Location = new Point(16, 302);
            _btnAuditFix.Click += BtnAuditFix_Click;
            resultCard.Controls.Add(_btnAuditFix);
            AddLabel(resultCard, "勾选要修复的行；同一文件的多个匹配项会一起修复。不会修改程序安装目录。", UiPalette.FontBodySmall, UiPalette.Muted, 190, 309, ContentWidth - 206, 20, true);

            AddLabel(_pagePathAudit, "请先退出 DeepSeek Harness 再修复；修复完成后启动 DSH，确认插件和工具能正常工作。", UiPalette.FontBodySmall, UiPalette.Muted, ContentLeft, 606, ContentWidth, 18, true);
        }

        private void InitPathAuditDefaults()
        {
            if (_auditOldBox == null || _auditNewBox == null)
            {
                return;
            }
            if (_state != null && _state.HasLastMigration)
            {
                if (_auditOldBox.Text.Trim().Length == 0 && !string.IsNullOrWhiteSpace(_state.LastSource))
                {
                    _auditOldBox.Text = _state.LastSource;
                }
                if (_auditNewBox.Text.Trim().Length == 0 && !string.IsNullOrWhiteSpace(_state.LastDestination))
                {
                    _auditNewBox.Text = _state.LastDestination;
                }
            }
            if (_auditNewBox.Text.Trim().Length == 0 && _home != null && !string.IsNullOrWhiteSpace(_home.EffectivePath))
            {
                _auditNewBox.Text = _home.EffectivePath;
            }
        }

        private void AuditBox_TextChanged(object sender, EventArgs e)
        {
            RefreshButtonStates();
        }

        private void AuditItemChecked(object sender, ItemCheckedEventArgs e)
        {
            RefreshButtonStates();
        }

        private async void BtnAuditScan_Click(object sender, EventArgs e)
        {
            await RunAuditScanAsync(true);
        }

        private async Task RunAuditScanAsync(bool announce)
        {
            if (_busy || _refreshing)
            {
                return;
            }
            string oldPath = _auditOldBox.Text.Trim();
            string newPath = _auditNewBox.Text.Trim();
            if (oldPath.Length == 0)
            {
                MessageBox.Show(this, "请先填写旧路径（通常是迁移前的 DSH_HOME）。", "还没有旧路径", MessageBoxButtons.OK, MessageBoxIcon.Information);
                _auditOldBox.Focus();
                return;
            }
            string home = _home != null ? _home.EffectivePath : null;
            SetBusy(true);
            SetStatus("正在扫描配置文件...", UiPalette.Primary);
            string error = null;
            List<PathHit> hits = null;
            Func<List<PathHit>> work = delegate
            {
                string e;
                List<PathHit> found = PathAudit.FindHits(home, oldPath, newPath, out e);
                error = e;
                return found;
            };
            hits = await Task.Run(work);
            if (IsDisposed)
            {
                return;
            }
            SetBusy(false);
            _auditHits = hits ?? new List<PathHit>();
            PopulateAuditList();
            if (error != null)
            {
                _auditSummaryLabel.Text = error;
                SetStatus("扫描未完成", UiPalette.Danger);
                AppendLog("路径扫描未完成：" + error);
                if (announce)
                {
                    MessageBox.Show(this, error, "无法扫描配置文件", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            else
            {
                int files = CountAuditFiles();
                _auditSummaryLabel.Text = _auditHits.Count == 0
                    ? "没有发现指向旧路径的配置引用。"
                    : "发现 " + _auditHits.Count.ToString() + " 处引用，涉及 " + files.ToString() + " 个文件（已全部勾选，可取消勾选）。";
                SetStatus("扫描完成", UiPalette.Primary);
                AppendLog("路径扫描完成：旧路径 " + oldPath + "，命中 " + _auditHits.Count.ToString() + " 处。");
            }
            RefreshButtonStates();
        }

        private void PopulateAuditList()
        {
            _auditList.BeginUpdate();
            try
            {
                _auditList.Items.Clear();
                foreach (PathHit hit in _auditHits)
                {
                    ListViewItem row = new ListViewItem(hit.RelativePath ?? hit.FilePath);
                    row.SubItems.Add(hit.LineNumber.ToString());
                    row.SubItems.Add(hit.LineText ?? "");
                    row.Tag = hit;
                    row.Checked = true;
                    _auditList.Items.Add(row);
                }
            }
            finally
            {
                _auditList.EndUpdate();
            }
        }

        private int CountAuditFiles()
        {
            List<string> files = new List<string>();
            foreach (PathHit hit in _auditHits)
            {
                if (string.IsNullOrEmpty(hit.FilePath))
                {
                    continue;
                }
                bool seen = false;
                for (int i = 0; i < files.Count; i++)
                {
                    if (string.Equals(files[i], hit.FilePath, StringComparison.OrdinalIgnoreCase))
                    {
                        seen = true;
                        break;
                    }
                }
                if (!seen)
                {
                    files.Add(hit.FilePath);
                }
            }
            return files.Count;
        }

        private List<PathHit> GetCheckedAuditHits()
        {
            List<PathHit> hits = new List<PathHit>();
            foreach (ListViewItem row in _auditList.Items)
            {
                if (!row.Checked)
                {
                    continue;
                }
                PathHit hit = row.Tag as PathHit;
                if (hit != null)
                {
                    hits.Add(hit);
                }
            }
            return hits;
        }

        private async void BtnAuditFix_Click(object sender, EventArgs e)
        {
            if (_busy || _refreshing)
            {
                return;
            }
            if (_state != null && _state.RequiresRestart)
            {
                ShowRestartPrompt("需要先重启电脑。\n\n请完成 DSH_HOME 迁移的重启要求后，再修复配置路径。", "请保存其他程序中的工作。");
                return;
            }
            try
            {
                List<PathHit> selected = GetCheckedAuditHits();
                if (selected.Count == 0)
                {
                    MessageBox.Show(this, "请先在列表中勾选要修复的行。", "还没有选择", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                List<string> files = new List<string>();
                foreach (PathHit hit in selected)
                {
                    bool seen = false;
                    for (int i = 0; i < files.Count; i++)
                    {
                        if (string.Equals(files[i], hit.FilePath, StringComparison.OrdinalIgnoreCase))
                        {
                            seen = true;
                            break;
                        }
                    }
                    if (!seen)
                    {
                        files.Add(hit.FilePath);
                    }
                }
                string fileList = "";
                for (int i = 0; i < files.Count && i < 10; i++)
                {
                    fileList += "• " + files[i] + "\n";
                }
                if (files.Count > 10)
                {
                    fileList += "… 以及其他 " + (files.Count - 10).ToString() + " 个文件\n";
                }
                string oldPath = _auditOldBox.Text.Trim();
                string newPath = _auditNewBox.Text.Trim();
                string confirmText =
                    "即将把以下配置文件中的旧路径替换为新路径：\n\n" +
                    "旧路径：" + oldPath + "\n" +
                    "新路径：" + newPath + "\n\n" +
                    fileList +
                    "\n将修改 " + files.Count.ToString() + " 个文件（" + selected.Count.ToString() + " 行匹配）。\n" +
                    "每个文件修复前都会写入 *.dsh-mover-bak-时间戳 备份。\n\n" +
                    "请确保 DeepSeek Harness 已完全退出。是否继续？";
                DialogResult answer = MessageBox.Show(this, confirmText, "确认修复配置路径", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (answer != DialogResult.Yes)
                {
                    return;
                }

                SetBusy(true);
                SetStatus("正在修复配置文件...", UiPalette.Primary);
                AppendLog("用户确认修复 " + files.Count.ToString() + " 个配置文件中的旧路径引用。");
                PathFixResult result = null;
                Func<PathFixResult> work = delegate
                {
                    return PathAudit.ApplyFixes(selected, oldPath, newPath, AppendLog);
                };
                result = await Task.Run(work);
                if (IsDisposed)
                {
                    return;
                }
                SetBusy(false);
                if (result.FilesChanged == 0)
                {
                    SetStatus("没有修改文件", UiPalette.WarningText);
                    MessageBox.Show(this, result.Error ?? "没有可替换的旧路径。", "没有修改文件", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    await RunAuditScanAsync(false);
                    return;
                }
                string backupList = "";
                for (int i = 0; i < result.Backups.Count && i < 5; i++)
                {
                    backupList += "\n• " + result.Backups[i];
                }
                if (result.Backups.Count > 5)
                {
                    backupList += "\n… 以及其他 " + (result.Backups.Count - 5).ToString() + " 个备份";
                }
                SetStatus(result.Errors.Count > 0 ? "部分配置已修复" : "配置路径修复完成", result.Errors.Count > 0 ? UiPalette.WarningText : UiPalette.SuccessText);
                AppendLog("路径修复完成：修改 " + result.FilesChanged.ToString() + " 个文件，替换 " + result.Replacements.ToString() + " 处。");
                string message = "已修改 " + result.FilesChanged.ToString() + " 个文件，替换 " + result.Replacements.ToString() + " 处旧路径引用。";
                if (result.Backups.Count > 0)
                {
                    message += "\n\n备份文件：" + backupList;
                }
                if (result.Errors.Count > 0)
                {
                    message += "\n\n存在失败：\n" + string.Join("\n", result.Errors.ToArray());
                }
                message += "\n\n请重新启动 DeepSeek Harness，确认插件和工具能正常工作。";
                MessageBox.Show(this, message, result.Errors.Count > 0 ? "部分配置已修复" : "配置路径修复完成", MessageBoxButtons.OK, result.Errors.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
                await RunAuditScanAsync(false);
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    SetBusy(false);
                    SetStatus("路径修复失败", UiPalette.Danger);
                    AppendLog("路径修复异常：" + ex.Message);
                    MessageBox.Show(this, "修复配置路径时发生异常：\n\n" + ex.Message, "修复未完成", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    RefreshButtonStates();
                }
            }
        }

        private void RefreshPathAuditButtons(bool idle, bool canModify)
        {
            if (_btnAuditScan == null || _auditList == null)
            {
                return;
            }
            _btnAuditScan.Enabled = idle;
            _auditOldBox.Enabled = canModify;
            _auditNewBox.Enabled = canModify;
            bool anyChecked = false;
            foreach (ListViewItem row in _auditList.Items)
            {
                if (row.Checked)
                {
                    anyChecked = true;
                    break;
                }
            }
            _btnAuditFix.Enabled = canModify && anyChecked;
        }
    }
}
