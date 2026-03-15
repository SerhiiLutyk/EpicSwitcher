using System.Drawing;
using System.Windows.Forms;

namespace Switcher;

partial class MainForm
{
    private System.ComponentModel.IContainer components = null;

    // Custom title bar
    private Panel titleBar;
    private Label lblTitle;
    private Button btnMinimize;
    private Button btnClose;

    // Layout containers
    private TableLayoutPanel rootLayout;
    private Panel topPanel;
    private Panel middlePanel;
    private Panel bottomPanel;
    private Panel actionsPanel;

    // Top section
    private Label lblEpicFolder;
    private PictureBox picPathIcon;
    private ModernTextBox txtEpicFolder;
    private ModernButton btnBrowseEpicFolder;

    // Middle section
    private Label lblAccounts;
    private AccountListBox lstAccounts;
    private Label lblActiveAccount;

    // Bottom / actions
    private Label lblAccountName;
    private ModernTextBox txtAccountName;
    private ModernButton btnSaveCurrentAsAccount;
    private ModernButton btnSwitchAccount;
    private ModernButton btnRenameAccount;
    private ModernButton btnDeleteAccount;
    private ModernButton btnLogout;

    // Status / loading
    private Label lblStatus;
    private ProgressBar progressSwitch;
    private System.Windows.Forms.Timer fadeInTimer;
    private System.Windows.Forms.Timer hoverAnimationTimer;

    protected override void Dispose(bool disposing)
    {
        if (disposing && (components != null))
        {
            components.Dispose();
        }
        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        components = new System.ComponentModel.Container();
        rootLayout = new TableLayoutPanel();
        topPanel = new Panel();
        middlePanel = new Panel();
        bottomPanel = new Panel();
        actionsPanel = new Panel();

        lblEpicFolder = new Label();
        picPathIcon = new PictureBox();
        txtEpicFolder = new ModernTextBox();
        btnBrowseEpicFolder = new ModernButton();

        lblAccounts = new Label();
        lstAccounts = new AccountListBox();
        lblActiveAccount = new Label();

        lblAccountName = new Label();
        txtAccountName = new ModernTextBox();
        btnSaveCurrentAsAccount = new ModernButton();
        btnSwitchAccount = new ModernButton();
        btnRenameAccount = new ModernButton();
        btnDeleteAccount = new ModernButton();
        btnLogout = new ModernButton();

        lblStatus = new Label();
        progressSwitch = new ProgressBar();
        fadeInTimer = new System.Windows.Forms.Timer(components);
        hoverAnimationTimer = new System.Windows.Forms.Timer(components);

        SuspendLayout();

        // Form
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        BackColor = Color.FromArgb(40, 40, 40); // 1px fake border color
        ForeColor = ColorTranslator.FromHtml("#E6E6F0");
        ClientSize = new Size(640, 448); // +28px для кастомного title bar
        MinimumSize = new Size(640, 448);
        Name = "MainForm";
        StartPosition = FormStartPosition.CenterScreen;
        Text = "Epic Games Account Switcher";
        DoubleBuffered = true;
        FormBorderStyle = FormBorderStyle.None; // БЕЗ стандартного title bar
        Padding = new Padding(1); // 1px fake border
        Opacity = 0;
        Shown += MainForm_Shown;

        // Timers
        fadeInTimer.Interval = 15;
        fadeInTimer.Tick += FadeInTimer_Tick;

        hoverAnimationTimer.Interval = 33;
        hoverAnimationTimer.Tick += HoverAnimationTimer_Tick;
        hoverAnimationTimer.Start();

        // Custom Title Bar
        titleBar = new Panel();
        lblTitle = new Label();
        btnMinimize = new Button();
        btnClose = new Button();

        titleBar.Dock = DockStyle.Top;
        titleBar.Height = 28;
        titleBar.BackColor = ColorTranslator.FromHtml("#202225");
        titleBar.MouseDown += TitleBar_MouseDown;
        titleBar.MouseMove += TitleBar_MouseMove;
        titleBar.MouseUp += TitleBar_MouseUp;

        lblTitle.AutoSize = false;
        lblTitle.Dock = DockStyle.Fill;
        lblTitle.Text = "Epic Games Account Switcher";
        lblTitle.TextAlign = ContentAlignment.MiddleCenter;
        lblTitle.ForeColor = Color.White;
        lblTitle.Font = new Font("Segoe UI", 9F, FontStyle.Regular);
        lblTitle.MouseDown += TitleBar_MouseDown;
        lblTitle.MouseMove += TitleBar_MouseMove;
        lblTitle.MouseUp += TitleBar_MouseUp;

        // btnClose at the very edge (Right: 0)
        btnClose.FlatStyle = FlatStyle.Flat;
        btnClose.FlatAppearance.BorderSize = 0;
        btnClose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnClose.Location = new Point(titleBar.Width - 46, 0);
        btnClose.Width = 46;
        btnClose.Height = 28;
        btnClose.Text = "×";
        btnClose.ForeColor = ColorTranslator.FromHtml("#b9bbbe");
        btnClose.BackColor = ColorTranslator.FromHtml("#202225");
        btnClose.Font = new Font("Segoe UI", 14F, FontStyle.Regular);
        btnClose.Cursor = Cursors.Hand;
        btnClose.Click += (s, e) => Close();
        btnClose.MouseEnter += (s, e) => btnClose.BackColor = ColorTranslator.FromHtml("#ed4245"); // Red on hover
        btnClose.MouseLeave += (s, e) => btnClose.BackColor = ColorTranslator.FromHtml("#202225");

        // btnMinimize to the left of btnClose
        btnMinimize.FlatStyle = FlatStyle.Flat;
        btnMinimize.FlatAppearance.BorderSize = 0;
        btnMinimize.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnMinimize.Location = new Point(titleBar.Width - 92, 0);
        btnMinimize.Width = 46;
        btnMinimize.Height = 28;
        btnMinimize.Text = "_";
        btnMinimize.ForeColor = ColorTranslator.FromHtml("#b9bbbe");
        btnMinimize.BackColor = ColorTranslator.FromHtml("#202225");
        btnMinimize.Font = new Font("Segoe UI", 12F, FontStyle.Bold);
        btnMinimize.Cursor = Cursors.Hand;
        btnMinimize.Click += (s, e) => WindowState = FormWindowState.Minimized;
        btnMinimize.MouseEnter += (s, e) => btnMinimize.BackColor = ColorTranslator.FromHtml("#2f3136"); // Light gray on hover
        btnMinimize.MouseLeave += (s, e) => btnMinimize.BackColor = ColorTranslator.FromHtml("#202225");

        titleBar.Resize += (s, e) =>
        {
            btnClose.Location = new Point(titleBar.Width - 46, 0);
            btnMinimize.Location = new Point(titleBar.Width - 92, 0);
        };

        titleBar.Controls.Add(lblTitle);
        // Add buttons in correct order: Close (rightmost), then Minimize
        titleBar.Controls.Add(btnClose);
        titleBar.Controls.Add(btnMinimize);
        Controls.Add(titleBar);

        // Root layout
        rootLayout.ColumnCount = 1;
        rootLayout.RowCount = 4;
        rootLayout.Dock = DockStyle.Fill;
        rootLayout.BackColor = Color.Transparent;
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72F));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 120F));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
        rootLayout.Margin = new Padding(0); // Без відступів, title bar вже є
        rootLayout.Padding = new Padding(16);
        Controls.Add(rootLayout);

        // Top panel
        topPanel.Dock = DockStyle.Fill;
        topPanel.BackColor = ColorTranslator.FromHtml("#2f3136"); // Discord panel color
        topPanel.Padding = new Padding(12);
        topPanel.Paint += PanelShadow_Paint;

        lblEpicFolder.AutoSize = true;
        lblEpicFolder.Text = "Папка конфігів Epic";
        lblEpicFolder.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        lblEpicFolder.ForeColor = ColorTranslator.FromHtml("#E6E6F0");
        lblEpicFolder.Location = new Point(8, 8);

        picPathIcon.Size = new Size(20, 20);
        picPathIcon.Location = new Point(8, 30);
        picPathIcon.SizeMode = PictureBoxSizeMode.StretchImage;
        picPathIcon.Image = ModernIcons.FolderIcon(ColorTranslator.FromHtml("#7C5CFF"));

        txtEpicFolder.Location = new Point(36, 28);
        txtEpicFolder.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        txtEpicFolder.Width = 480;
        txtEpicFolder.ReadOnly = true;
        txtEpicFolder.PlaceholderText = "Шлях до конфігів Epic Games Launcher";

        btnBrowseEpicFolder.Text = "ОБРАТИ";
        btnBrowseEpicFolder.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnBrowseEpicFolder.Size = new Size(90, 28);
        btnBrowseEpicFolder.Location = new Point(TopPanelBrowseButtonX(), 26);
        btnBrowseEpicFolder.Primary = true;
        btnBrowseEpicFolder.Click += btnBrowseEpicFolder_Click;

        topPanel.Controls.Add(lblEpicFolder);
        topPanel.Controls.Add(picPathIcon);
        topPanel.Controls.Add(txtEpicFolder);
        topPanel.Controls.Add(btnBrowseEpicFolder);

        // Middle panel
        middlePanel.Dock = DockStyle.Fill;
        middlePanel.BackColor = ColorTranslator.FromHtml("#2f3136"); // Discord panel color
        middlePanel.Padding = new Padding(12, 12, 12, 8);
        middlePanel.Paint += PanelShadow_Paint;

        lblAccounts.AutoSize = true;
        lblAccounts.Text = "Збережені акаунти";
        lblAccounts.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        lblAccounts.ForeColor = ColorTranslator.FromHtml("#E6E6F0");
        lblAccounts.Location = new Point(8, 8);

        lblActiveAccount.AutoSize = true;
        lblActiveAccount.Text = "Активний акаунт: немає";
        lblActiveAccount.Font = new Font("Segoe UI", 8F, FontStyle.Regular);
        lblActiveAccount.ForeColor = ColorTranslator.FromHtml("#A0A0C0");
        lblActiveAccount.Location = new Point(8, 26);

        lstAccounts.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        lstAccounts.Location = new Point(8, 46);
        lstAccounts.Size = new Size(middlePanel.Width - 16, middlePanel.Height - 54);
        lstAccounts.BorderStyle = BorderStyle.None; // Seamless with panel
        lstAccounts.BackColor = ColorTranslator.FromHtml("#2f3136"); // Discord panel color
        lstAccounts.ForeColor = Color.White;
        lstAccounts.SelectedIndexChanged += lstAccounts_SelectedIndexChanged;
        lstAccounts.SelectionChangedVisual += LstAccounts_SelectionChangedVisual;

        middlePanel.Controls.Add(lblAccounts);
        middlePanel.Controls.Add(lblActiveAccount);
        middlePanel.Controls.Add(lstAccounts);

        middlePanel.Resize += (s, e) =>
        {
            lstAccounts.Size = new Size(middlePanel.Width - 16, middlePanel.Height - 54);
        };

        // Bottom panel
        bottomPanel.Dock = DockStyle.Fill;
        bottomPanel.BackColor = ColorTranslator.FromHtml("#2f3136"); // Discord panel color
        bottomPanel.Padding = new Padding(12, 12, 12, 12);
        bottomPanel.Paint += PanelShadow_Paint;

        lblAccountName.AutoSize = true;
        lblAccountName.Text = "Назва акаунта";
        lblAccountName.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        lblAccountName.ForeColor = ColorTranslator.FromHtml("#E6E6F0");
        lblAccountName.Location = new Point(8, 8);

        txtAccountName.Location = new Point(8, 28);
        txtAccountName.Width = 260;
        txtAccountName.PlaceholderText = "Наприклад: Основний, Smurf, Шоп";

        // btnSaveCurrentAsAccount - clearly separated above action buttons
        btnSaveCurrentAsAccount.Text = "ЗБЕРЕГТИ ПОТОЧНИЙ";
        btnSaveCurrentAsAccount.Size = new Size(170, 32);
        btnSaveCurrentAsAccount.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnSaveCurrentAsAccount.Location = new Point(bottomPanel.Width - 182, 26);
        btnSaveCurrentAsAccount.Primary = true;
        btnSaveCurrentAsAccount.Click += btnSaveCurrentAsAccount_Click;

        // Actions panel - Use FlowLayoutPanel with Padding(10, 0, 10, 0)
        actionsPanel.Dock = DockStyle.Bottom;
        actionsPanel.Height = 56;
        actionsPanel.BackColor = Color.Transparent;
        actionsPanel.Padding = new Padding(10, 12, 10, 12);

        var actionsFlowPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            AutoSize = false,
            Padding = new Padding(0)
        };

        btnSwitchAccount.Text = "ПЕРЕМКНУТИ";
        btnSwitchAccount.Size = new Size(140, 32);
        btnSwitchAccount.Margin = new Padding(0, 0, 10, 0); // Equal margins
        btnSwitchAccount.Primary = true;
        btnSwitchAccount.Click += btnSwitchAccount_Click;

        btnRenameAccount.Text = "ПЕРЕЙМЕНУВАТИ";
        btnRenameAccount.Size = new Size(140, 32);
        btnRenameAccount.Margin = new Padding(0, 0, 10, 0); // Equal margins
        btnRenameAccount.Click += btnRenameAccount_Click;

        btnDeleteAccount.Text = "ВИДАЛИТИ";
        btnDeleteAccount.Size = new Size(110, 32);
        btnDeleteAccount.Margin = new Padding(0, 0, 10, 0); // Equal margins
        btnDeleteAccount.Danger = true;
        btnDeleteAccount.Click += btnDeleteAccount_Click;

        // btnLogout strictly anchored Bottom | Right, separate from flow panel
        btnLogout.Text = "ВИЙТИ З АКАУНТА";
        btnLogout.Size = new Size(160, 32);
        btnLogout.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        btnLogout.Location = new Point(actionsPanel.Width - 170, 12);
        btnLogout.Click += btnLogout_Click;

        actionsFlowPanel.Controls.Add(btnSwitchAccount);
        actionsFlowPanel.Controls.Add(btnRenameAccount);
        actionsFlowPanel.Controls.Add(btnDeleteAccount);

        actionsPanel.Controls.Add(actionsFlowPanel);
        actionsPanel.Controls.Add(btnLogout);

        actionsPanel.Resize += (s, e) =>
        {
            btnLogout.Location = new Point(actionsPanel.Width - 170, 12);
        };

        bottomPanel.Controls.Add(lblAccountName);
        bottomPanel.Controls.Add(txtAccountName);
        bottomPanel.Controls.Add(btnSaveCurrentAsAccount);
        bottomPanel.Controls.Add(actionsPanel);

        bottomPanel.Resize += (s, e) =>
        {
            btnSaveCurrentAsAccount.Location = new Point(bottomPanel.Width - 182, 26);
        };

        // Status bar
        var statusPanel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            Padding = new Padding(4, 4, 4, 0)
        };

        lblStatus.AutoSize = false;
        lblStatus.Dock = DockStyle.Fill;
        lblStatus.TextAlign = ContentAlignment.MiddleLeft;
        lblStatus.Font = new Font("Segoe UI", 8F, FontStyle.Regular);
        lblStatus.ForeColor = ColorTranslator.FromHtml("#A0A0C0");
        lblStatus.Text = "Готово";

        progressSwitch.Style = ProgressBarStyle.Marquee;
        progressSwitch.MarqueeAnimationSpeed = 40;
        progressSwitch.Dock = DockStyle.Right;
        progressSwitch.Width = 120;
        progressSwitch.Visible = false;
        progressSwitch.ForeColor = ColorTranslator.FromHtml("#7C5CFF");

        statusPanel.Controls.Add(lblStatus);
        statusPanel.Controls.Add(progressSwitch);

        // Add panels to root layout
        rootLayout.Controls.Add(topPanel, 0, 0);
        rootLayout.Controls.Add(middlePanel, 0, 1);
        rootLayout.Controls.Add(bottomPanel, 0, 2);
        rootLayout.Controls.Add(statusPanel, 0, 3);

        ResumeLayout(false);
    }

    private int TopPanelBrowseButtonX()
    {
        return ClientSize.Width - 16 - 12 - 90;
    }
}
