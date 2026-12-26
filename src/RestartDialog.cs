using System;
using System.Drawing;
using System.Windows.Forms;

namespace DshMover
{
    public sealed class RestartRequiredDialog : Form
    {
        private readonly ModernButton _btnRestart;
        private readonly ModernButton _btnLater;
        private readonly Label _messageLabel;
        private readonly Label _detailLabel;
        private readonly Label _titleLabel;

        public bool RestartNow { get; private set; }

        public RestartRequiredDialog(string message, string detail)
        {
            Text = "需要重启电脑";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(540, 342);
            BackColor = UiPalette.Background;
            Font = UiPalette.FontBody;
            try
            {
                Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (icon != null)
                {
                    Icon = icon;
                }
            }
            catch
            {
            }

            RoundedPanel card = new RoundedPanel();
            card.Location = new Point(16, 16);
            card.Size = new Size(508, 310);
            card.BackColor = Color.White;
            card.Radius = 14;
            card.BorderColor = UiPalette.Border;
            Controls.Add(card);

            RoundedPanel iconTile = new RoundedPanel();
            iconTile.Location = new Point(24, 24);
            iconTile.Size = new Size(48, 48);
            iconTile.Radius = 24;
            iconTile.BackColor = UiPalette.WarningSoft;
            iconTile.BorderColor = UiPalette.WarningSoft;
            iconTile.BorderThickness = 0;
            card.Controls.Add(iconTile);

            Label iconLabel = UiGeometry.MakeGlyph("\uE777", UiPalette.FontIconLarge, UiPalette.WarningText);
            iconLabel.Location = new Point(0, 0);
            iconLabel.Size = new Size(48, 48);
            iconTile.Controls.Add(iconLabel);

            _titleLabel = UiGeometry.MakeLabel("需要重启电脑", UiPalette.FontTitle, UiPalette.Text);
            _titleLabel.Font = new Font("Microsoft YaHei UI", 15F, FontStyle.Bold, GraphicsUnit.Point);
            _titleLabel.Location = new Point(88, 22);
            _titleLabel.Size = new Size(396, 34);
            card.Controls.Add(_titleLabel);

            _messageLabel = UiGeometry.MakeLabel(message, UiPalette.FontBody, UiPalette.TextSecondary);
            _messageLabel.Location = new Point(88, 60);
            _messageLabel.Size = new Size(392, 84);
            _messageLabel.AutoEllipsis = true;
            card.Controls.Add(_messageLabel);

            _detailLabel = UiGeometry.MakeLabel(detail, UiPalette.FontBodySmall, UiPalette.Muted);
            _detailLabel.Location = new Point(24, 156);
            _detailLabel.Size = new Size(456, 80);
            card.Controls.Add(_detailLabel);

            _btnLater = new ModernButton();
            _btnLater.Text = "稍后重启";
            _btnLater.Kind = ModernButtonStyle.Secondary;
            _btnLater.Location = new Point(248, 252);
            _btnLater.Size = new Size(108, 36);
            _btnLater.Click += BtnLater_Click;
            card.Controls.Add(_btnLater);

            _btnRestart = new ModernButton();
            _btnRestart.Text = "立即重启";
            _btnRestart.Kind = ModernButtonStyle.Primary;
            _btnRestart.Glyph = "\uE777";
            _btnRestart.Location = new Point(368, 252);
            _btnRestart.Size = new Size(116, 36);
            _btnRestart.Click += BtnRestart_Click;
            card.Controls.Add(_btnRestart);

            CancelButton = _btnLater;
            AcceptButton = _btnLater;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _btnLater.Focus();
        }

        private void BtnLater_Click(object sender, EventArgs e)
        {
            RestartNow = false;
            Close();
        }

        private void BtnRestart_Click(object sender, EventArgs e)
        {
            RestartNow = true;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
