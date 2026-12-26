using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DshMover
{
    public static class UiPalette
    {
        public static readonly Color Background = Color.FromArgb(245, 248, 252);
        public static readonly Color Sidebar = Color.FromArgb(5, 20, 38);
        public static readonly Color SidebarCard = Color.FromArgb(13, 41, 65);
        public static readonly Color SidebarBorder = Color.FromArgb(24, 62, 92);
        public static readonly Color SidebarText = Color.FromArgb(128, 159, 184);
        public static readonly Color SidebarTextActive = Color.White;

        public static readonly Color Card = Color.White;
        public static readonly Color Border = Color.FromArgb(226, 234, 242);
        public static readonly Color BorderStrong = Color.FromArgb(207, 220, 233);
        public static readonly Color Text = Color.FromArgb(6, 21, 43);
        public static readonly Color TextSecondary = Color.FromArgb(56, 68, 85);
        public static readonly Color Muted = Color.FromArgb(128, 159, 184);

        public static readonly Color Primary = Color.FromArgb(33, 126, 253);
        public static readonly Color PrimaryHover = Color.FromArgb(20, 105, 230);
        public static readonly Color PrimarySoft = Color.FromArgb(234, 244, 255);
        public static readonly Color Success = Color.FromArgb(26, 213, 152);
        public static readonly Color SuccessText = Color.FromArgb(5, 147, 102);
        public static readonly Color Danger = Color.FromArgb(234, 58, 61);
        public static readonly Color DangerSoft = Color.FromArgb(253, 236, 236);
        public static readonly Color Warning = Color.FromArgb(255, 181, 54);
        public static readonly Color WarningSoft = Color.FromArgb(255, 247, 230);
        public static readonly Color WarningText = Color.FromArgb(176, 117, 16);
        public static readonly Color Purple = Color.FromArgb(137, 91, 241);
        public static readonly Color LogBackground = Color.FromArgb(6, 21, 43);
        public static readonly Color LogText = Color.FromArgb(214, 226, 238);
        public static readonly Color DisabledFill = Color.FromArgb(244, 247, 250);
        public static readonly Color DisabledText = Color.FromArgb(162, 179, 196);

        public static readonly Font FontBody = new Font("Microsoft YaHei UI Light", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font FontBodySmall = new Font("Microsoft YaHei UI Light", 8.5F, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font FontMedium = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font FontBold = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font FontSection = new Font("Microsoft YaHei UI", 10.5F, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font FontTitle = new Font("Microsoft YaHei UI", 16F, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font FontSidebar = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font FontSidebarBrand = new Font("Microsoft YaHei UI", 12F, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font FontMono = new Font("Consolas", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font FontIcon = new Font("Segoe MDL2 Assets", 11F, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font FontIconLarge = new Font("Segoe MDL2 Assets", 15F, FontStyle.Regular, GraphicsUnit.Point);
    }

    public static class UiGeometry
    {
        public static GraphicsPath RoundedRectangle(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            if (radius <= 0)
            {
                path.AddRectangle(rect);
                return path;
            }
            int diameter = radius * 2;
            if (diameter > rect.Width)
            {
                diameter = rect.Width;
            }
            if (diameter > rect.Height)
            {
                diameter = rect.Height;
            }
            path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90);
            path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90);
            path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static Label MakeLabel(string text, Font font, Color color)
        {
            Label label = new Label();
            label.Text = text;
            label.AutoSize = false;
            label.Font = font;
            label.ForeColor = color;
            label.BackColor = Color.Transparent;
            label.TextAlign = ContentAlignment.MiddleLeft;
            return label;
        }

        public static Label MakeGlyph(string glyph, Font font, Color color)
        {
            Label label = new Label();
            label.Text = glyph;
            label.AutoSize = false;
            label.Font = font;
            label.ForeColor = color;
            label.BackColor = Color.Transparent;
            label.TextAlign = ContentAlignment.MiddleCenter;
            return label;
        }

        public static string ShortenPath(string path, int maxLength)
        {
            if (string.IsNullOrEmpty(path) || path.Length <= maxLength)
            {
                return path ?? "";
            }
            string[] parts = path.Split(new char[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length <= 2)
            {
                return path;
            }
            string tail = parts[parts.Length - 1];
            if (tail.Length + 10 > maxLength)
            {
                return "…" + tail.Substring(Math.Max(0, tail.Length - maxLength + 1));
            }
            string build = "…\\" + tail;
            for (int i = parts.Length - 2; i >= 0; i--)
            {
                string candidate = "…\\" + parts[i] + "\\" + build.Substring(2);
                if (candidate.Length > maxLength)
                {
                    break;
                }
                build = candidate;
            }
            return build;
        }
    }

    public sealed class RoundedPanel : Panel
    {
        private int _radius = 12;
        private Color _borderColor = UiPalette.Border;
        private int _borderThickness = 1;

        public RoundedPanel()
        {
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            BackColor = Color.White;
        }

        public int Radius
        {
            get { return _radius; }
            set
            {
                if (_radius != value)
                {
                    _radius = value;
                    UpdateRegion();
                    Invalidate();
                }
            }
        }

        public Color BorderColor
        {
            get { return _borderColor; }
            set
            {
                if (_borderColor != value)
                {
                    _borderColor = value;
                    Invalidate();
                }
            }
        }

        public int BorderThickness
        {
            get { return _borderThickness; }
            set
            {
                if (_borderThickness != value)
                {
                    _borderThickness = value;
                    Invalidate();
                }
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateRegion();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UpdateRegion();
        }

        private void UpdateRegion()
        {
            if (Width <= 0 || Height <= 0)
            {
                return;
            }
            using (GraphicsPath path = UiGeometry.RoundedRectangle(new Rectangle(0, 0, Width, Height), _radius))
            {
                Region old = Region;
                Region = new Region(path);
                if (old != null)
                {
                    old.Dispose();
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush brush = new SolidBrush(BackColor))
            {
                e.Graphics.FillRectangle(brush, ClientRectangle);
            }
            if (_borderThickness > 0)
            {
                using (Pen pen = new Pen(_borderColor, _borderThickness))
                using (GraphicsPath path = UiGeometry.RoundedRectangle(new Rectangle(0, 0, Width - 1, Height - 1), _radius))
                {
                    e.Graphics.DrawPath(pen, path);
                }
            }
        }
    }

    public enum ModernButtonStyle
    {
        Primary,
        Secondary,
        Danger
    }

    public sealed class ModernButton : Button
    {
        private bool _hover;
        private bool _pressed;
        private ModernButtonStyle _style = ModernButtonStyle.Secondary;
        private int _radius = 8;
        private string _glyph;

        public ModernButton()
        {
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            Cursor = Cursors.Hand;
            Font = UiPalette.FontBold;
            UseMnemonic = false;
        }

        public ModernButtonStyle Kind
        {
            get { return _style; }
            set { _style = value; Invalidate(); }
        }

        public int Radius
        {
            get { return _radius; }
            set { _radius = value; Invalidate(); }
        }

        public string Glyph
        {
            get { return _glyph; }
            set { _glyph = value; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill;
            Color border;
            Color text;
            GetColors(out fill, out border, out text);

            using (GraphicsPath path = UiGeometry.RoundedRectangle(new Rectangle(0, 0, Width - 1, Height - 1), _radius))
            {
                using (SolidBrush brush = new SolidBrush(fill))
                {
                    e.Graphics.FillPath(brush, path);
                }
                if (border.A > 0)
                {
                    using (Pen pen = new Pen(border, 1))
                    {
                        e.Graphics.DrawPath(pen, path);
                    }
                }
            }

            TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
            if (string.IsNullOrEmpty(_glyph))
            {
                TextRenderer.DrawText(
                    e.Graphics,
                    Text,
                    Font,
                    ClientRectangle,
                    text,
                    flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                return;
            }

            Size glyphSize = TextRenderer.MeasureText(_glyph, UiPalette.FontIcon, Size.Empty, TextFormatFlags.NoPadding);
            Size textSize = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding);
            int gap = 6;
            int total = glyphSize.Width + gap + textSize.Width;
            int left = Math.Max(4, (Width - total) / 2);
            TextRenderer.DrawText(
                e.Graphics,
                _glyph,
                UiPalette.FontIcon,
                new Rectangle(left, 0, glyphSize.Width + 2, Height),
                text,
                flags | TextFormatFlags.HorizontalCenter);
            TextRenderer.DrawText(
                e.Graphics,
                Text,
                Font,
                new Rectangle(left + glyphSize.Width + gap, 0, Width - left - glyphSize.Width - gap - 2, Height),
                text,
                flags | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }

        private void GetColors(out Color fill, out Color border, out Color text)
        {
            if (!Enabled)
            {
                if (_style == ModernButtonStyle.Primary || _style == ModernButtonStyle.Danger)
                {
                    fill = Color.FromArgb(190, 210, 236);
                    border = Color.FromArgb(190, 210, 236);
                    text = Color.FromArgb(247, 251, 255);
                }
                else
                {
                    fill = UiPalette.DisabledFill;
                    border = Color.FromArgb(233, 240, 247);
                    text = UiPalette.DisabledText;
                }
                return;
            }

            if (_style == ModernButtonStyle.Primary)
            {
                fill = _pressed ? Color.FromArgb(15, 88, 200) : (_hover ? UiPalette.PrimaryHover : UiPalette.Primary);
                border = fill;
                text = Color.White;
                return;
            }
            if (_style == ModernButtonStyle.Danger)
            {
                fill = _pressed ? Color.FromArgb(190, 35, 39) : (_hover ? Color.FromArgb(214, 45, 49) : UiPalette.Danger);
                border = fill;
                text = Color.White;
                return;
            }
            fill = _pressed ? Color.FromArgb(233, 242, 252) : (_hover ? Color.FromArgb(244, 248, 253) : Color.White);
            border = UiPalette.BorderStrong;
            text = UiPalette.TextSecondary;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            _pressed = true;
            Invalidate();
            base.OnMouseDown(mevent);
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            _pressed = false;
            Invalidate();
            base.OnMouseUp(mevent);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            Invalidate();
            base.OnTextChanged(e);
        }
    }

    public sealed class FlatCheckBox : CheckBox
    {
        private bool _hover;

        public FlatCheckBox()
        {
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            AutoSize = false;
            Text = "";
            Size = new Size(22, 22);
            Cursor = Cursors.Hand;
            BackColor = Color.White;
            Appearance = Appearance.Normal;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.Clear(BackColor);
            Rectangle box = new Rectangle(2, 2, 18, 18);
            bool isChecked = Checked;
            Color fill;
            Color border;
            if (isChecked)
            {
                fill = Enabled ? UiPalette.Primary : Color.FromArgb(150, 190, 238);
                border = fill;
            }
            else
            {
                fill = Enabled ? Color.White : UiPalette.DisabledFill;
                border = Enabled ? (_hover ? UiPalette.Primary : UiPalette.BorderStrong) : Color.FromArgb(234, 240, 247);
            }

            using (GraphicsPath path = UiGeometry.RoundedRectangle(box, 4))
            {
                using (SolidBrush brush = new SolidBrush(fill))
                {
                    e.Graphics.FillPath(brush, path);
                }
                using (Pen pen = new Pen(border, 1.5F))
                {
                    e.Graphics.DrawPath(pen, path);
                }
            }

            if (isChecked)
            {
                using (Pen pen = new Pen(Color.White, 2F))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    e.Graphics.DrawLines(pen, new Point[] { new Point(6, 11), new Point(9, 14), new Point(16, 7) });
                }
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnCheckedChanged(EventArgs e)
        {
            Invalidate();
            base.OnCheckedChanged(e);
        }
    }

    public sealed class NavItem : Control
    {
        private bool _selected;
        private bool _hover;
        private string _glyph;

        public NavItem()
        {
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            Height = 44;
            Cursor = Cursors.Hand;
            TabStop = false;
            BackColor = UiPalette.Sidebar;
            Font = UiPalette.FontSidebar;
        }

        public bool Selected
        {
            get { return _selected; }
            set
            {
                if (_selected != value)
                {
                    _selected = value;
                    Invalidate();
                }
            }
        }

        public string Glyph
        {
            get { return _glyph; }
            set { _glyph = value; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.Clear(UiPalette.Sidebar);
            Color foreground = _selected
                ? UiPalette.SidebarTextActive
                : (_hover ? Color.FromArgb(198, 216, 235) : UiPalette.SidebarText);

            if (_selected || _hover)
            {
                using (GraphicsPath path = UiGeometry.RoundedRectangle(new Rectangle(0, 0, Width - 1, Height - 1), 10))
                using (SolidBrush brush = new SolidBrush(_selected ? UiPalette.Primary : Color.FromArgb(15, 46, 72)))
                {
                    e.Graphics.FillPath(brush, path);
                }
            }

            if (!string.IsNullOrEmpty(_glyph))
            {
                TextRenderer.DrawText(
                    e.Graphics,
                    _glyph,
                    UiPalette.FontIcon,
                    new Rectangle(14, 0, 24, Height),
                    foreground,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
            }
            TextRenderer.DrawText(
                e.Graphics,
                Text,
                Font,
                new Rectangle(48, 0, Width - 58, Height),
                foreground,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            Invalidate();
            base.OnTextChanged(e);
        }
    }

    public sealed class ModernProgressBar : Control
    {
        private readonly Timer _timer;
        private int _offset;
        private bool _indeterminate;
        private int _value;

        public ModernProgressBar()
        {
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            Height = 8;
            BackColor = Color.White;
            _timer = new Timer();
            _timer.Interval = 28;
            _timer.Tick += Timer_Tick;
        }

        public bool Indeterminate
        {
            get { return _indeterminate; }
            set
            {
                if (_indeterminate == value)
                {
                    return;
                }
                _indeterminate = value;
                if (value)
                {
                    _timer.Start();
                }
                else
                {
                    _timer.Stop();
                    _offset = 0;
                }
                Invalidate();
            }
        }

        public int Value
        {
            get { return _value; }
            set
            {
                int clamped = Math.Max(0, Math.Min(100, value));
                if (_value != clamped)
                {
                    _value = clamped;
                    Invalidate();
                }
            }
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            int span = Width + Width / 3 + 1;
            _offset += 5;
            if (_offset > span)
            {
                _offset = 0;
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.Clear(BackColor);
            int radius = Math.Max(1, Height / 2);
            using (GraphicsPath trackPath = UiGeometry.RoundedRectangle(new Rectangle(0, 0, Width - 1, Height - 1), radius))
            using (SolidBrush trackBrush = new SolidBrush(Color.FromArgb(232, 239, 247)))
            {
                e.Graphics.FillPath(trackBrush, trackPath);
            }

            if (_indeterminate)
            {
                int segment = Math.Max(24, Width / 3);
                int x = (_offset % (Width + segment)) - segment;
                Rectangle bar = new Rectangle(x, 0, segment, Height);
                Rectangle clip = Rectangle.Intersect(bar, new Rectangle(0, 0, Width, Height));
                if (clip.Width > 0)
                {
                    using (GraphicsPath clipPath = UiGeometry.RoundedRectangle(new Rectangle(0, 0, Width - 1, Height - 1), radius))
                    {
                        Region oldClip = e.Graphics.Clip;
                        e.Graphics.SetClip(clipPath, CombineMode.Intersect);
                        using (GraphicsPath barPath = UiGeometry.RoundedRectangle(clip, radius))
                        using (SolidBrush barBrush = new SolidBrush(UiPalette.Primary))
                        {
                            e.Graphics.FillPath(barBrush, barPath);
                        }
                        e.Graphics.Clip = oldClip;
                    }
                }
                return;
            }

            if (_value > 0)
            {
                int fillWidth = Math.Max(1, (int)Math.Round((Width - 1) * (_value / 100.0)));
                using (GraphicsPath fillPath = UiGeometry.RoundedRectangle(new Rectangle(0, 0, fillWidth, Height - 1), radius))
                using (SolidBrush fillBrush = new SolidBrush(UiPalette.Primary))
                {
                    e.Graphics.FillPath(fillBrush, fillPath);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Stop();
                _timer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
