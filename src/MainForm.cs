using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace DshMover
{
    internal sealed class MigrationOutcome
    {
        public bool Success;
        public string Error;
        public string Warning;
    }

    internal sealed class ExtraRowControls
    {
        public string Id;
        public FlatCheckBox Check;
        public Label Title;
        public Label Description;
        public Label Size;
        public Panel Separator;
    }

    internal sealed partial class MainForm : Form
    {
        private const string AppTitle = "DSH 数据搬家";
        private const string AppVersion = "0.3.0";

        private const int SidebarWidth = 236;
        private const int DefaultClientWidth = 1120;
        private const int DefaultClientHeight = 680;
        private const int BottomBarHeight = 48;
        private const int PageWidth = DefaultClientWidth - SidebarWidth;
        private const int PageHeight = DefaultClientHeight - BottomBarHeight;
        private const int ContentLeft = 24;
        private const int ContentWidth = PageWidth - ContentLeft * 2;
        private const int TopCardWidth = 410;
        private const int TopCardGap = 16;
        private const int ExtraRowStart = 38;
        private const int ExtraRowHeight = 52;

        private DshHomeInfo _home;
        private DirectoryStats _sourceStats;
        private string _statsPath;
        private MoverState _state = new MoverState();
        private MoverSettings _settings = new MoverSettings();
        private List<OptionalDataItem> _extras = new List<OptionalDataItem>();
        private List<ExtraMoveRecord> _extraRecords = new List<ExtraMoveRecord>();
        private bool _busy;
        private bool _refreshing;
        private bool _loadingSettings;
        private bool _loadingExtrasUi;
        private int _runningCount;

        private Panel _pageHost;
        private Panel _pageMigration;
        private Panel _pageExtras;
        private Panel _pageSettings;
        private Panel _pageLog;
        private NavItem _navMigration;
        private NavItem _navExtras;
        private NavItem _navSettings;
        private NavItem _navLog;
        private Label _sidebarStatusGlyph;
        private Label _sidebarStatusLabel;
        private Label _sidebarPendingLabel;
        private Label _statusGlyph;
        private Label _statusLabel;
        private ModernProgressBar _progress;

        private RoundedPanel _alertCard;
        private Label _alertGlyph;
        private Label _alertTitle;
        private Label _alertText;
        private ModernButton _alertRestartButton;
        private TextBox _sourceBox;
        private TextBox _destBox;
        private Label _sourceInfoLabel;
        private Label _runningLabel;
        private Label _destInfoLabel;
        private Label _destSpaceLabel;
        private Label _extrasSummaryLabel;
        private Label _migrationHintLabel;
        private ModernButton _btnRefresh;
        private ModernButton _btnBrowse;
        private ModernButton _btnMigrate;
        private ModernButton _btnRestore;
        private ModernButton _btnClean;
        private ModernButton _btnOpen;
        private ModernButton _btnManageExtras;

        private TextBox _extrasBaseBox;
        private ModernButton _btnRefreshExtras;
        private ModernButton _btnBrowseExtras;
        private ModernButton _btnMoveExtras;
        private ModernButton _btnCleanExtras;
        private Label _extrasSpaceLabel;
        private Label _extrasBackupHint;
        private ExtraRowControls _coreRow;
        private Dictionary<string, ExtraRowControls> _extraRows = new Dictionary<string, ExtraRowControls>();

        private FlatCheckBox _chkRequireRestart;
        private Label _restartSettingHint;

        // Workspaces page state
        private List<WorkspaceInfo> _wsItems = new List<WorkspaceInfo>();
        private List<SlimCandidate> _wsCandidates = new List<SlimCandidate>();
        private readonly RelocStateStore _wsStore = new RelocStateStore("workspaces.ini");
        private bool _loadingWorkspaces;
        private int _wsScanVersion;

        // Path audit page state
        private List<PathHit> _auditHits = new List<PathHit>();

        // Workspaces page controls
        private Panel _pageWorkspaces;
        private Panel _pagePathAudit;
        private NavItem _navWorkspaces;
        private NavItem _navPathAudit;
        private ComboBox _wsCombo;
        private Label _wsInfoLabel;
        private TextBox _wsBaseBox;
        private ModernButton _btnWsBrowse;
        private ModernButton _btnWsRefresh;
        private ModernButton _btnWsBrowseBase;
        private ModernButton _btnWsMoveRoot;
        private ModernButton _btnWsRestoreRoot;
        private ModernButton _btnWsCleanBackups;
        private Label _wsBackupLabel;
        private TextBox _wsSlimBox;
        private ModernButton _btnWsBrowseSlim;
        private ModernButton _btnWsAnalyze;
        private ModernButton _btnWsMoveSlim;
        private Label _wsSlimHint;
        private ListView _wsSlimList;

        // Path audit page controls
        private TextBox _auditOldBox;
        private TextBox _auditNewBox;
        private ModernButton _btnAuditScan;
        private ModernButton _btnAuditFix;
        private ListView _auditList;
        private Label _auditSummaryLabel;
        private Label _auditHint;

        private TextBox _logBox;
        private ModernButton _btnClearLog;

        public MainForm()
        {
            BuildUi();
        }

        private void BuildUi()
        {
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = AppTitle + " · DeepSeek Harness 专用";
            ClientSize = new Size(DefaultClientWidth, DefaultClientHeight);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = UiPalette.Background;
            Font = UiPalette.FontBody;
            DoubleBuffered = true;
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

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 2;
            root.RowCount = 1;
            root.Margin = new Padding(0);
            root.Padding = new Padding(0);
            root.BackColor = UiPalette.Background;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, SidebarWidth));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            Controls.Add(root);

            BuildSidebar(root);
            BuildMain(root);
            ShowPage(_pageMigration, _navMigration);
        }

        private void BuildSidebar(TableLayoutPanel root)
        {
            Panel sidebar = new Panel();
            sidebar.Dock = DockStyle.Fill;
            sidebar.Size = new Size(SidebarWidth, DefaultClientHeight);
            sidebar.BackColor = UiPalette.Sidebar;
            sidebar.Margin = new Padding(0);
            root.Controls.Add(sidebar, 0, 0);

            PictureBox brandIcon = new PictureBox();
            brandIcon.Location = new Point(20, 20);
            brandIcon.Size = new Size(36, 36);
            brandIcon.SizeMode = PictureBoxSizeMode.Zoom;
            brandIcon.BackColor = UiPalette.Sidebar;
            try
            {
                Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (icon != null)
                {
                    brandIcon.Image = icon.ToBitmap();
                }
            }
            catch
            {
            }
            sidebar.Controls.Add(brandIcon);

            Label brand = UiGeometry.MakeLabel(AppTitle, UiPalette.FontSidebarBrand, Color.White);
            brand.Location = new Point(64, 17);
            brand.Size = new Size(164, 24);
            sidebar.Controls.Add(brand);

            Label brandSub = UiGeometry.MakeLabel("DeepSeek Harness", UiPalette.FontBodySmall, UiPalette.SidebarText);
            brandSub.Location = new Point(64, 42);
            brandSub.Size = new Size(164, 18);
            sidebar.Controls.Add(brandSub);

            Panel separator = new Panel();
            separator.Location = new Point(20, 82);
            separator.Size = new Size(SidebarWidth - 40, 1);
            separator.BackColor = Color.FromArgb(24, 53, 78);
            sidebar.Controls.Add(separator);

            _navMigration = CreateNavItem("迁移首页", "\uE80F", 96);
            _navExtras = CreateNavItem("附加数据", "\uE838", 146);
            _navWorkspaces = CreateNavItem("工作区", "\uE8B7", 196);
            _navPathAudit = CreateNavItem("路径修复", "\uE90F", 246);
            _navSettings = CreateNavItem("设置", "\uE713", 296);
            _navLog = CreateNavItem("运行记录", "\uE7C3", 346);
            sidebar.Controls.Add(_navMigration);
            sidebar.Controls.Add(_navExtras);
            sidebar.Controls.Add(_navWorkspaces);
            sidebar.Controls.Add(_navPathAudit);
            sidebar.Controls.Add(_navSettings);
            sidebar.Controls.Add(_navLog);
            _navMigration.Click += delegate { ShowPage(_pageMigration, _navMigration); };
            _navExtras.Click += delegate { ShowPage(_pageExtras, _navExtras); };
            _navWorkspaces.Click += delegate { ShowPage(_pageWorkspaces, _navWorkspaces); };
            _navPathAudit.Click += delegate { ShowPage(_pagePathAudit, _navPathAudit); };
            _navSettings.Click += delegate { ShowPage(_pageSettings, _navSettings); };
            _navLog.Click += delegate { ShowPage(_pageLog, _navLog); };

            RoundedPanel statusCard = new RoundedPanel();
            statusCard.Location = new Point(14, DefaultClientHeight - 92 - 42);
            statusCard.Size = new Size(208, 92);
            statusCard.BackColor = UiPalette.SidebarCard;
            statusCard.BorderColor = UiPalette.SidebarBorder;
            statusCard.Radius = 12;
            statusCard.BorderThickness = 1;
            sidebar.Controls.Add(statusCard);

            Label statusTitle = UiGeometry.MakeLabel("DSH 状态", UiPalette.FontBodySmall, UiPalette.SidebarText);
            statusTitle.Location = new Point(14, 9);
            statusTitle.Size = new Size(180, 18);
            statusCard.Controls.Add(statusTitle);

            _sidebarStatusGlyph = UiGeometry.MakeLabel("●", UiPalette.FontBodySmall, UiPalette.SuccessText);
            _sidebarStatusGlyph.Location = new Point(12, 29);
            _sidebarStatusGlyph.Size = new Size(16, 22);
            _sidebarStatusGlyph.TextAlign = ContentAlignment.MiddleCenter;
            statusCard.Controls.Add(_sidebarStatusGlyph);

            _sidebarStatusLabel = UiGeometry.MakeLabel("正在检查...", UiPalette.FontMedium, Color.White);
            _sidebarStatusLabel.Location = new Point(30, 29);
            _sidebarStatusLabel.Size = new Size(162, 22);
            statusCard.Controls.Add(_sidebarStatusLabel);

            _sidebarPendingLabel = UiGeometry.MakeLabel("", UiPalette.FontBodySmall, UiPalette.Warning);
            _sidebarPendingLabel.Location = new Point(14, 58);
            _sidebarPendingLabel.Size = new Size(180, 18);
            _sidebarPendingLabel.Visible = false;
            statusCard.Controls.Add(_sidebarPendingLabel);

            Label version = UiGeometry.MakeLabel("v" + AppVersion + " · 非官方工具", UiPalette.FontBodySmall, UiPalette.SidebarText);
            version.Location = new Point(20, DefaultClientHeight - 28);
            version.Size = new Size(196, 18);
            sidebar.Controls.Add(version);
        }

        private static NavItem CreateNavItem(string text, string glyph, int y)
        {
            NavItem item = new NavItem();
            item.Text = text;
            item.Glyph = glyph;
            item.Location = new Point(12, y);
            item.Size = new Size(SidebarWidth - 24, 44);
            return item;
        }

        private void BuildMain(TableLayoutPanel root)
        {
            TableLayoutPanel main = new TableLayoutPanel();
            main.Dock = DockStyle.Fill;
            main.Size = new Size(PageWidth, DefaultClientHeight);
            main.ColumnCount = 1;
            main.RowCount = 2;
            main.Margin = new Padding(0);
            main.Padding = new Padding(0);
            main.BackColor = UiPalette.Background;
            main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            main.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            main.RowStyles.Add(new RowStyle(SizeType.Absolute, BottomBarHeight));
            root.Controls.Add(main, 1, 0);

            _pageHost = new Panel();
            _pageHost.Dock = DockStyle.Fill;
            _pageHost.Size = new Size(PageWidth, PageHeight);
            _pageHost.BackColor = UiPalette.Background;
            _pageHost.Margin = new Padding(0);
            main.Controls.Add(_pageHost, 0, 0);

            BuildBottomBar(main);
            BuildMigrationPage();
            BuildExtrasPage();
            BuildWorkspacesPage();
            BuildPathAuditPage();
            BuildSettingsPage();
            BuildLogPage();
        }

        private void BuildBottomBar(TableLayoutPanel main)
        {
            Panel bar = new Panel();
            bar.Dock = DockStyle.Fill;
            bar.Size = new Size(PageWidth, BottomBarHeight);
            bar.BackColor = Color.White;
            bar.Margin = new Padding(0);
            main.Controls.Add(bar, 0, 1);

            Panel line = new Panel();
            line.Location = new Point(0, 0);
            line.Size = new Size(PageWidth, 1);
            line.BackColor = UiPalette.Border;
            bar.Controls.Add(line);

            _statusGlyph = UiGeometry.MakeGlyph("●", UiPalette.FontBodySmall, UiPalette.Primary);
            _statusGlyph.Location = new Point(24, 12);
            _statusGlyph.Size = new Size(16, 24);
            bar.Controls.Add(_statusGlyph);

            _statusLabel = UiGeometry.MakeLabel("就绪", UiPalette.FontMedium, UiPalette.TextSecondary);
            _statusLabel.Location = new Point(44, 10);
            _statusLabel.Size = new Size(600, 28);
            _statusLabel.AutoEllipsis = true;
            bar.Controls.Add(_statusLabel);

            _progress = new ModernProgressBar();
            _progress.Location = new Point(PageWidth - 24 - 180, 20);
            _progress.Size = new Size(180, 8);
            _progress.BackColor = Color.White;
            bar.Controls.Add(_progress);
        }

        private void AddPageHeader(Panel page, string title, string subtitle)
        {
            Label titleLabel = UiGeometry.MakeLabel(title, UiPalette.FontTitle, UiPalette.Text);
            titleLabel.AutoSize = true;
            titleLabel.Location = new Point(ContentLeft, 16);
            page.Controls.Add(titleLabel);

            Label subtitleLabel = UiGeometry.MakeLabel(subtitle, UiPalette.FontBodySmall, UiPalette.Muted);
            subtitleLabel.Location = new Point(ContentLeft, 48);
            subtitleLabel.Size = new Size(680, 20);
            page.Controls.Add(subtitleLabel);
        }

        private RoundedPanel AddCard(Control parent, int x, int y, int width, int height)
        {
            RoundedPanel card = new RoundedPanel();
            card.Location = new Point(x, y);
            card.Size = new Size(width, height);
            card.BackColor = UiPalette.Card;
            card.BorderColor = UiPalette.Border;
            card.Radius = 14;
            card.BorderThickness = 1;
            parent.Controls.Add(card);
            return card;
        }

        private static Label AddCardTitle(Control card, string text, int x, int y)
        {
            Label label = UiGeometry.MakeLabel(text, UiPalette.FontSection, UiPalette.Text);
            label.Location = new Point(x, y);
            label.Size = new Size(520, 24);
            card.Controls.Add(label);
            return label;
        }

        private static Label AddLabel(Control parent, string text, Font font, Color color, int x, int y, int width, int height, bool ellipsis)
        {
            Label label = UiGeometry.MakeLabel(text, font, color);
            label.Location = new Point(x, y);
            label.Size = new Size(width, height);
            label.AutoEllipsis = ellipsis;
            parent.Controls.Add(label);
            return label;
        }

        private static ModernButton MakeButton(string text, ModernButtonStyle kind, string glyph, int width, int height)
        {
            ModernButton button = new ModernButton();
            button.Text = text;
            button.Kind = kind;
            button.Glyph = glyph;
            button.Size = new Size(width, height);
            return button;
        }

        private Panel CreatePage(bool autoScroll)
        {
            Panel page = new Panel();
            page.Dock = DockStyle.Fill;
            page.Size = new Size(PageWidth, PageHeight);
            page.BackColor = UiPalette.Background;
            page.AutoScroll = autoScroll;
            page.Margin = new Padding(0);
            page.Visible = false;
            _pageHost.Controls.Add(page);
            return page;
        }

        private void BuildMigrationPage()
        {
            _pageMigration = CreatePage(true);
            AddPageHeader(_pageMigration, "迁移首页", "把 DeepSeek Harness 数据安全搬到新的磁盘");

            _btnRefresh = MakeButton("刷新", ModernButtonStyle.Secondary, "\uE72C", 96, 32);
            _btnRefresh.Location = new Point(PageWidth - ContentLeft - 96, 20);
            _btnRefresh.Click += BtnRefresh_Click;
            _pageMigration.Controls.Add(_btnRefresh);

            _alertCard = AddCard(_pageMigration, ContentLeft, 82, ContentWidth, 58);
            _alertCard.Radius = 12;
            _alertGlyph = UiGeometry.MakeGlyph("\uE946", UiPalette.FontIconLarge, UiPalette.Primary);
            _alertGlyph.Location = new Point(16, 15);
            _alertGlyph.Size = new Size(28, 28);
            _alertCard.Controls.Add(_alertGlyph);
            _alertTitle = AddLabel(_alertCard, "准备就绪", UiPalette.FontBold, UiPalette.Text, 50, 7, 400, 22, true);
            _alertText = AddLabel(_alertCard, "迁移前请确认 DeepSeek Harness 已完全退出。", UiPalette.FontBodySmall, UiPalette.Muted, 50, 29, ContentWidth - 50 - 16 - 132, 22, true);
            _alertRestartButton = MakeButton("立即重启", ModernButtonStyle.Primary, "\uE777", 104, 32);
            _alertRestartButton.Location = new Point(ContentWidth - 16 - 104, 13);
            _alertRestartButton.Visible = false;
            _alertRestartButton.Click += AlertRestart_Click;
            _alertCard.Controls.Add(_alertRestartButton);

            RoundedPanel sourceCard = AddCard(_pageMigration, ContentLeft, 154, TopCardWidth, 162);
            AddCardTitle(sourceCard, "当前 DSH 数据", 14, 10);
            AddLabel(sourceCard, "当前数据目录", UiPalette.FontBodySmall, UiPalette.Muted, 14, 38, 382, 18, false);
            _sourceBox = new TextBox();
            _sourceBox.Location = new Point(14, 58);
            _sourceBox.Size = new Size(382, 28);
            _sourceBox.ReadOnly = true;
            _sourceBox.TabStop = false;
            _sourceBox.BorderStyle = BorderStyle.FixedSingle;
            _sourceBox.BackColor = Color.FromArgb(248, 250, 253);
            _sourceBox.ForeColor = UiPalette.Text;
            _sourceBox.Font = UiPalette.FontMedium;
            sourceCard.Controls.Add(_sourceBox);
            _sourceInfoLabel = AddLabel(sourceCard, "来源：正在检测...", UiPalette.FontBodySmall, UiPalette.Muted, 14, 94, 382, 20, true);
            _runningLabel = AddLabel(sourceCard, "● 正在检查 DSH 是否运行...", UiPalette.FontBodySmall, UiPalette.Muted, 14, 120, 382, 20, true);

            int rightX = ContentLeft + TopCardWidth + TopCardGap;
            RoundedPanel destCard = AddCard(_pageMigration, rightX, 154, TopCardWidth, 162);
            AddCardTitle(destCard, "新的位置", 14, 10);
            AddLabel(destCard, "迁移到", UiPalette.FontBodySmall, UiPalette.Muted, 14, 38, 64, 18, false);
            _destBox = new TextBox();
            _destBox.Location = new Point(14, 58);
            _destBox.Size = new Size(302, 28);
            _destBox.BorderStyle = BorderStyle.FixedSingle;
            _destBox.BackColor = Color.White;
            _destBox.ForeColor = UiPalette.Text;
            _destBox.Font = UiPalette.FontMedium;
            _destBox.TextChanged += DestBox_TextChanged;
            destCard.Controls.Add(_destBox);
            _btnBrowse = MakeButton("浏览", ModernButtonStyle.Secondary, null, 72, 30);
            _btnBrowse.Location = new Point(324, 54);
            _btnBrowse.Font = UiPalette.FontMedium;
            _btnBrowse.Click += BtnBrowse_Click;
            destCard.Controls.Add(_btnBrowse);
            _destInfoLabel = AddLabel(destCard, "请选择一个空目录或尚不存在的目录。", UiPalette.FontBodySmall, UiPalette.Muted, 14, 94, 382, 20, true);
            _destSpaceLabel = AddLabel(destCard, "", UiPalette.FontBodySmall, UiPalette.Muted, 14, 120, 382, 20, true);

            RoundedPanel extrasCard = AddCard(_pageMigration, ContentLeft, 330, ContentWidth, 88);
            AddCardTitle(extrasCard, "附加数据", 16, 10);
            _extrasSummaryLabel = AddLabel(extrasCard, "正在检查附加数据...", UiPalette.FontMedium, UiPalette.Text, 16, 34, 610, 22, true);
            AddLabel(extrasCard, "插件、插件数据与配置已包含在 DSH_HOME 中；附加数据请在“附加数据”页单独移动。", UiPalette.FontBodySmall, UiPalette.Muted, 16, 58, 610, 18, true);
            _btnManageExtras = MakeButton("管理附加数据", ModernButtonStyle.Secondary, "\uE838", 136, 32);
            _btnManageExtras.Location = new Point(ContentWidth - 16 - 136, 28);
            _btnManageExtras.Font = UiPalette.FontMedium;
            _btnManageExtras.Click += BtnManageExtras_Click;
            extrasCard.Controls.Add(_btnManageExtras);

            RoundedPanel actionCard = AddCard(_pageMigration, ContentLeft, 432, ContentWidth, 128);
            AddCardTitle(actionCard, "开始迁移", 16, 10);
            _btnMigrate = MakeButton("开始迁移主数据", ModernButtonStyle.Primary, null, 132, 36);
            _btnMigrate.Location = new Point(16, 36);
            _btnMigrate.Click += BtnMigrate_Click;
            actionCard.Controls.Add(_btnMigrate);
            _btnRestore = MakeButton("恢复上次", ModernButtonStyle.Secondary, null, 112, 36);
            _btnRestore.Location = new Point(158, 36);
            _btnRestore.Font = UiPalette.FontMedium;
            _btnRestore.Click += BtnRestore_Click;
            actionCard.Controls.Add(_btnRestore);
            _btnClean = MakeButton("清理旧目录", ModernButtonStyle.Secondary, null, 120, 36);
            _btnClean.Location = new Point(280, 36);
            _btnClean.Font = UiPalette.FontMedium;
            _btnClean.Click += BtnClean_Click;
            actionCard.Controls.Add(_btnClean);
            _btnOpen = MakeButton("打开目录", ModernButtonStyle.Secondary, "\uE838", 112, 36);
            _btnOpen.Location = new Point(410, 36);
            _btnOpen.Font = UiPalette.FontMedium;
            _btnOpen.Click += BtnOpen_Click;
            actionCard.Controls.Add(_btnOpen);
            _migrationHintLabel = AddLabel(actionCard, "", UiPalette.FontBodySmall, UiPalette.Muted, 16, 86, ContentWidth - 32, 20, true);

            AddLabel(_pageMigration, "所有数据只在本机处理 · 插件与配置随 DSH_HOME 一起迁移 · 本工具不是 DeepSeek 官方产品", UiPalette.FontBodySmall, UiPalette.Muted, ContentLeft, 574, ContentWidth, 18, true);
        }

        private void BuildExtrasPage()
        {
            _pageExtras = CreatePage(true);
            AddPageHeader(_pageExtras, "附加数据", "移动不在 DSH_HOME 内的可选数据，原位置会保留目录联接");

            _btnRefreshExtras = MakeButton("重新检测", ModernButtonStyle.Secondary, "\uE72C", 108, 32);
            _btnRefreshExtras.Location = new Point(PageWidth - ContentLeft - 108, 20);
            _btnRefreshExtras.Click += BtnRefreshExtras_Click;
            _pageExtras.Controls.Add(_btnRefreshExtras);

            AddLabel(_pageExtras, "这些数据不在 DSH_HOME 内，默认不会被主迁移带走。\n选中后，工具会复制到新的根目录并在原位置创建目录联接，DeepSeek Harness 仍可按原路径访问。", UiPalette.FontBodySmall, UiPalette.Muted, ContentLeft, 80, ContentWidth, 36, false);

            RoundedPanel baseCard = AddCard(_pageExtras, ContentLeft, 116, ContentWidth, 84);
            AddCardTitle(baseCard, "附加数据根目录", 16, 10);
            AddLabel(baseCard, "存放位置", UiPalette.FontBodySmall, UiPalette.Muted, 16, 39, 64, 20, false);
            _extrasBaseBox = new TextBox();
            _extrasBaseBox.Location = new Point(86, 34);
            _extrasBaseBox.Size = new Size(662, 28);
            _extrasBaseBox.BorderStyle = BorderStyle.FixedSingle;
            _extrasBaseBox.BackColor = Color.White;
            _extrasBaseBox.ForeColor = UiPalette.Text;
            _extrasBaseBox.Font = UiPalette.FontMedium;
            _extrasBaseBox.TextChanged += ExtrasBaseBox_TextChanged;
            baseCard.Controls.Add(_extrasBaseBox);
            _btnBrowseExtras = MakeButton("浏览", ModernButtonStyle.Secondary, null, 64, 30);
            _btnBrowseExtras.Location = new Point(ContentWidth - 16 - 64, 33);
            _btnBrowseExtras.Font = UiPalette.FontMedium;
            _btnBrowseExtras.Click += BtnBrowseExtras_Click;
            baseCard.Controls.Add(_btnBrowseExtras);
            _extrasSpaceLabel = AddLabel(baseCard, "", UiPalette.FontBodySmall, UiPalette.Muted, 16, 60, ContentWidth - 32, 18, true);

            RoundedPanel itemsCard = AddCard(_pageExtras, ContentLeft, 212, ContentWidth, 316);
            AddCardTitle(itemsCard, "选择要移动的数据", 16, 10);
            Label legend = AddLabel(itemsCard, "核心数据必须迁移 · 附加数据可多选", UiPalette.FontBodySmall, UiPalette.Muted, 560, 13, 260, 18, true);
            legend.TextAlign = ContentAlignment.MiddleRight;

            _coreRow = BuildExtraRow(itemsCard, "core", "DSH_HOME 主数据（含插件、插件数据、配置、会话、运行时）", "核心数据，必须迁移；会整体复制到新位置。", 0, true);
            BuildOptionalExtraRow(itemsCard, "workspace", 1);
            BuildOptionalExtraRow(itemsCard, "electron", 2);
            BuildOptionalExtraRow(itemsCard, "updater", 3);
            BuildOptionalExtraRow(itemsCard, "agents", 4);

            RoundedPanel actionCard = AddCard(_pageExtras, ContentLeft, 540, ContentWidth, 74);
            _btnMoveExtras = MakeButton("移动选中的附加数据", ModernButtonStyle.Primary, null, 190, 36);
            _btnMoveExtras.Location = new Point(16, 19);
            _btnMoveExtras.Click += BtnMoveExtras_Click;
            actionCard.Controls.Add(_btnMoveExtras);
            _btnCleanExtras = MakeButton("清理旧备份", ModernButtonStyle.Secondary, null, 132, 36);
            _btnCleanExtras.Location = new Point(218, 19);
            _btnCleanExtras.Font = UiPalette.FontMedium;
            _btnCleanExtras.Click += BtnCleanExtras_Click;
            actionCard.Controls.Add(_btnCleanExtras);
            _extrasBackupHint = AddLabel(actionCard, "旧备份：0 项", UiPalette.FontBodySmall, UiPalette.Muted, 366, 22, ContentWidth - 382, 30, true);
        }

        private ExtraRowControls BuildExtraRow(Control card, string id, string title, string description, int rowIndex, bool isCore)
        {
            int rowY = ExtraRowStart + rowIndex * ExtraRowHeight;
            ExtraRowControls row = new ExtraRowControls();
            row.Id = id;
            row.Check = new FlatCheckBox();
            row.Check.Location = new Point(16, rowY + 15);
            row.Check.Tag = isCore ? null : id;
            if (isCore)
            {
                row.Check.Checked = true;
                row.Check.Enabled = false;
            }
            else
            {
                row.Check.CheckedChanged += ExtraCheckChanged;
            }
            card.Controls.Add(row.Check);

            row.Title = AddLabel(card, title, UiPalette.FontMedium, UiPalette.Text, 48, rowY + 5, ContentWidth - 48 - 184, 22, true);
            row.Description = AddLabel(card, description, UiPalette.FontBodySmall, UiPalette.Muted, 48, rowY + 26, ContentWidth - 48 - 184, 18, true);
            row.Size = AddLabel(card, "—", UiPalette.FontBodySmall, UiPalette.Muted, ContentWidth - 180, rowY + 15, 164, 22, true);
            row.Size.TextAlign = ContentAlignment.MiddleRight;
            if (!isCore)
            {
                row.Title.Cursor = Cursors.Hand;
                row.Description.Cursor = Cursors.Hand;
                row.Title.Click += ExtraRowLabel_Click;
                row.Description.Click += ExtraRowLabel_Click;
                row.Title.Tag = id;
                row.Description.Tag = id;
            }
            if (rowIndex < 4)
            {
                row.Separator = new Panel();
                row.Separator.Location = new Point(48, rowY + ExtraRowHeight - 1);
                row.Separator.Size = new Size(ContentWidth - 64, 1);
                row.Separator.BackColor = Color.FromArgb(238, 243, 248);
                card.Controls.Add(row.Separator);
            }
            return row;
        }

        private void BuildOptionalExtraRow(Control card, string id, int rowIndex)
        {
            ExtraRowControls row = BuildExtraRow(card, id, ExtraName(id), "正在检测...", rowIndex, false);
            row.Check.Enabled = false;
            _extraRows[id] = row;
        }

        private static string ExtraName(string id)
        {
            if (id == "workspace") return "默认工作区";
            if (id == "electron") return "桌面端用户数据（Electron）";
            if (id == "updater") return "更新缓存";
            if (id == "agents") return "共享 Agent 配置（~/.agents 或 DSH_AGENTS_HOME）";
            return id;
        }

        private void BuildSettingsPage()
        {
            _pageSettings = CreatePage(true);
            AddPageHeader(_pageSettings, "设置", "重启策略与安全规则");

            RoundedPanel restartCard = AddCard(_pageSettings, ContentLeft, 84, ContentWidth, 112);
            AddCardTitle(restartCard, "重启要求", 16, 10);
            _chkRequireRestart = new FlatCheckBox();
            _chkRequireRestart.Location = new Point(16, 42);
            _chkRequireRestart.Checked = true;
            _chkRequireRestart.CheckedChanged += RestartSetting_CheckedChanged;
            restartCard.Controls.Add(_chkRequireRestart);
            AddLabel(restartCard, "迁移完成后必须重启电脑", UiPalette.FontMedium, UiPalette.Text, 48, 34, 500, 24, true);
            _restartSettingHint = AddLabel(restartCard, "开启后，迁移成功会锁定迁移、恢复和清理操作，并持续提示重启，直到检测到电脑已经重启。", UiPalette.FontBodySmall, UiPalette.Muted, 48, 60, ContentWidth - 80, 40, false);

            RoundedPanel securityCard = AddCard(_pageSettings, ContentLeft, 208, ContentWidth, 190);
            AddCardTitle(securityCard, "安全机制", 16, 10);
            AddLabel(securityCard, "• 仅在 DeepSeek Harness 完全退出时执行", UiPalette.FontBodySmall, UiPalette.TextSecondary, 16, 40, ContentWidth - 32, 20, true);
            AddLabel(securityCard, "• 复制后执行只读校验，通过后才修改 DSH_HOME", UiPalette.FontBodySmall, UiPalette.TextSecondary, 16, 64, ContentWidth - 32, 20, true);
            AddLabel(securityCard, "• 旧目录清理前检测新目录写入，并需要二次确认", UiPalette.FontBodySmall, UiPalette.TextSecondary, 16, 88, ContentWidth - 32, 20, true);
            AddLabel(securityCard, "• 附加数据通过目录联接移动，原数据保留为 *.dsh-mover-old 备份", UiPalette.FontBodySmall, UiPalette.TextSecondary, 16, 112, ContentWidth - 32, 20, true);
            AddLabel(securityCard, "• DSH_HOME 主迁移不会创建目录联接，也不会修改程序安装目录", UiPalette.FontBodySmall, UiPalette.TextSecondary, 16, 136, ContentWidth - 32, 20, true);
            AddLabel(securityCard, "• 插件配置中的旧 DSH_HOME 路径可在“路径修复”页扫描后确认修复", UiPalette.FontBodySmall, UiPalette.TextSecondary, 16, 160, ContentWidth - 32, 20, true);

            RoundedPanel aboutCard = AddCard(_pageSettings, ContentLeft, 410, ContentWidth, 120);
            AddCardTitle(aboutCard, "关于", 16, 10);
            AddLabel(aboutCard, AppTitle + "  " + AppVersion, UiPalette.FontMedium, UiPalette.Text, 16, 42, 400, 22, true);
            AddLabel(aboutCard, "DeepSeek Harness 专用的数据目录迁移工具。", UiPalette.FontBodySmall, UiPalette.Muted, 16, 66, ContentWidth - 32, 20, true);
            AddLabel(aboutCard, "本工具不是 DeepSeek 官方产品；使用前请先保存工作并阅读运行记录。", UiPalette.FontBodySmall, UiPalette.Muted, 16, 90, ContentWidth - 32, 20, true);
        }

        private void BuildLogPage()
        {
            _pageLog = CreatePage(false);
            AddPageHeader(_pageLog, "运行记录", "查看迁移、校验、附加数据移动与清理的详细记录");

            _btnClearLog = MakeButton("清空", ModernButtonStyle.Secondary, "\uE74D", 80, 32);
            _btnClearLog.Location = new Point(PageWidth - ContentLeft - 80, 20);
            _btnClearLog.Font = UiPalette.FontMedium;
            _btnClearLog.Click += BtnClearLog_Click;
            _pageLog.Controls.Add(_btnClearLog);

            RoundedPanel logCard = new RoundedPanel();
            logCard.Location = new Point(ContentLeft, 84);
            logCard.Size = new Size(ContentWidth, PageHeight - 84 - 18);
            logCard.BackColor = UiPalette.LogBackground;
            logCard.BorderColor = Color.FromArgb(23, 57, 88);
            logCard.Radius = 14;
            logCard.BorderThickness = 1;
            _pageLog.Controls.Add(logCard);

            _logBox = new TextBox();
            _logBox.Location = new Point(16, 16);
            _logBox.Size = new Size(ContentWidth - 32, PageHeight - 84 - 18 - 32);
            _logBox.Multiline = true;
            _logBox.ReadOnly = true;
            _logBox.ScrollBars = ScrollBars.Vertical;
            _logBox.BorderStyle = BorderStyle.None;
            _logBox.BackColor = UiPalette.LogBackground;
            _logBox.ForeColor = UiPalette.LogText;
            _logBox.Font = UiPalette.FontMono;
            _logBox.WordWrap = true;
            _logBox.TabStop = false;
            logCard.Controls.Add(_logBox);
        }

        private void ShowPage(Panel page, NavItem nav)
        {
            if (page == null || _pageHost == null)
            {
                return;
            }
            foreach (Control control in _pageHost.Controls)
            {
                control.Visible = control == page;
            }
            _navMigration.Selected = nav == _navMigration;
            _navExtras.Selected = nav == _navExtras;
            _navWorkspaces.Selected = nav == _navWorkspaces;
            _navPathAudit.Selected = nav == _navPathAudit;
            _navSettings.Selected = nav == _navSettings;
            _navLog.Selected = nav == _navLog;
            page.Visible = true;
            page.BringToFront();
        }
    }
}
