using System.Diagnostics;
using System.Runtime.InteropServices;
using System.ComponentModel;

internal sealed class MainForm : Form
{
    private readonly Preferences preferences;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 15 };
    private readonly TextBox launcher = new() { Dock = DockStyle.Fill, ReadOnly = true };
    private readonly TextBox target = new() { Dock = DockStyle.Fill, MaxLength = 64 };
    private readonly TextBox own = new() { Dock = DockStyle.Fill, MaxLength = 64 };
    private readonly AppCheckBox enabled = new(toggle: true) { Text = "启用快捷键", Checked = true };
    private readonly AppCheckBox themeSwitch = new(toggle: true) { AccessibleName = "月之暗面" };
    private readonly Label foregroundLabel = AppVisuals.Label("等待游戏进入前台", muted: true);
    private readonly Label progression = AppVisuals.Label("", 9, muted: true);
    private readonly AppComboBox profiles = new() { Dock = DockStyle.Fill };
    private readonly AppCheckBox allowScale = new() { Text = "未保存的分辨率按比例换算坐标" };
    private bool updatingProfiles;
    private readonly Label setupLabel = AppVisuals.Label("", 9, muted: true);
    private readonly Label status = AppVisuals.Label("", 9, muted: true);
    private readonly AppButton capture = new("截图标定");
    private readonly AppButton clickKey = new("");
    private readonly AppButton boardKey = new("");
    private readonly Icon appIcon;
    private readonly NotifyIcon tray;
    private readonly ContextMenuStrip trayMenu;
    private readonly ToolStripMenuItem trayEnabled;
    private bool exitRequested;
    private bool closing;
    private bool pickingShortcut;
    private AppTheme Theme => preferences.DarkMode ? AppTheme.Dark : AppTheme.Light;

    private nint previousGame;
    private long nextForegroundRefresh;
    private bool previousSpace;
    private bool previousX;
    private bool previousF8;
    private bool captureArmed;
    private bool captureOpen;
    private bool reading;
    private bool clicking;
    private bool returnNext;
    private int interactionVersion;

    public event Action? GameBecameForeground;

    public MainForm(bool fromGame = false)
    {
        Text = "万象棋按键助手";
        Font = new Font("Microsoft YaHei UI", 10);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(870, 710);
        MinimumSize = new Size(720, 590);
        appIcon = AppVisuals.CreateIcon();
        Icon = appIcon;
        if (fromGame)
        {
            ShowInTaskbar = false;
            Opacity = 0;
        }
        preferences = Preferences.Load(out var warning);

        if (string.IsNullOrWhiteSpace(preferences.Launcher))
            preferences.Launcher = GameLauncher.Discover();
        launcher.Text = preferences.Launcher;
        target.Text = preferences.Target;
        own.Text = preferences.Own;

        trayMenu = new ContextMenuStrip { ShowImageMargin = false };
        var open = trayMenu.Items.Add("打开助手", null, (_, _) => OpenWindow());
        open.Font = new Font(trayMenu.Font, FontStyle.Bold);
        trayEnabled = (ToolStripMenuItem)trayMenu.Items.Add("启用快捷键", null,
            (_, _) => enabled.Checked = !enabled.Checked);
        trayEnabled.Checked = enabled.Checked;
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("退出助手", null, async (_, _) => await ExitAsync());
        tray = new NotifyIcon { Icon = appIcon, Text = Text, ContextMenuStrip = trayMenu };
        tray.MouseDoubleClick += (_, e) => { if (e.Button == MouseButtons.Left) OpenWindow(); };

        BuildInterface();
        themeSwitch.Checked = preferences.DarkMode;
        ApplyTheme();
        HandleCreated += (_, _) => Theme.ApplyFrame(this);
        themeSwitch.CheckedChanged += (_, _) =>
        {
            preferences.DarkMode = themeSwitch.Checked;
            ApplyTheme();
            Save($"已切换到{Theme.Name}。");
        };
        UpdateKeyButtons();

        RefreshProfiles();
        allowScale.Checked = preferences.ScaleLayout;
        allowScale.CheckedChanged += (_, _) =>
        {
            interactionVersion++;
            preferences.ScaleLayout = allowScale.Checked;
            Save("已保存坐标换算设置。");
        };
        profiles.SelectedIndexChanged += (_, _) =>
        {
            if (updatingProfiles || profiles.SelectedItem is not CalibrationProfile profile)
                return;
            interactionVersion++;
            preferences.SelectedProfile = profile.Name;
            UpdateSetupLabel();
            Save($"已选用「{profile.Name}」。");
        };

        enabled.CheckedChanged += (_, _) =>
        {
            interactionVersion++;
            trayEnabled.Checked = enabled.Checked;
            status.Text = enabled.Checked ? "快捷键已启用。" : "快捷键已暂停。";
        };
        timer.Tick += (_, _) => Poll();
        Shown += (_, _) =>
        {
            tray.Visible = true;
            if (fromGame)
                HideToTray("已随游戏启动。");
            else
                StartGame();
            if (warning is not null)
                status.Text = warning;
            timer.Start();
        };

        UpdateSetupLabel();
        UpdateProgression();
    }

    private void BuildInterface()
    {
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        var layout = Stack();
        layout.Padding = new Padding(24, 22, 24, 0);
        scroll.Controls.Add(layout);
        Controls.Add(scroll);

        var hero = Stack(2);
        hero.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        hero.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var title = AppVisuals.Label(Text, 25, true);
        title.Margin = new Padding(0, 0, 12, 7);
        hero.Controls.Add(title, 0, 0);
        themeSwitch.Margin = enabled.Margin = Padding.Empty;
        var heroActions = Actions(themeSwitch, enabled);
        heroActions.FlowDirection = FlowDirection.TopDown;
        heroActions.Margin = new Padding(12, 0, 0, 0);
        heroActions.Dock = DockStyle.None;
        heroActions.Anchor = AnchorStyles.Right;
        heroActions.WrapContents = false;
        hero.Controls.Add(heroActions, 1, 0);
        hero.SetRowSpan(heroActions, 2);
        hero.Controls.Add(foregroundLabel, 0, 1);
        hero.SizeChanged += (_, _) => foregroundLabel.MaximumSize = new Size(Math.Max(150, hero.Width - heroActions.Width - LogicalToDeviceUnits(22)), 0);
        layout.Controls.Add(Surface(hero, gradient: true), 0, 0);

        var columns = Stack(2);
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        layout.Controls.Add(columns, 0, 1);

        var shortcuts = Section("对局快捷键");
        clickKey.Click += (_, _) => ChangeKey(fixedClick: true);
        boardKey.Click += (_, _) => ChangeKey(fixedClick: false);
        shortcuts.Controls.Add(FieldRow("点击标定位置", clickKey));
        shortcuts.Controls.Add(FieldRow("切换棋盘", boardKey));
        shortcuts.Controls.Add(Actions(ActionButton("恢复默认", ResetKeys)));
        AddCard(columns, shortcuts, 0, 0);

        var players = Section("玩家昵称");
        players.Controls.Add(FieldRow("目标玩家", TextField(target, "目标玩家")));
        players.Controls.Add(FieldRow("我的名字", TextField(own, "我的名字")));
        players.Controls.Add(Actions(ActionButton("保存名字", SaveNames, primary: true),
            ActionButton("重置切换顺序", ResetSequence)));
        players.Controls.Add(progression);
        WrapLabel(players, progression);
        AddCard(columns, players, 0, 1);

        var calibration = Section("画面标定");
        profiles.AccessibleName = "标定方案";
        calibration.Controls.Add(FieldRow("标定方案", profiles));
        capture.Click += (_, _) => ArmCapture();
        calibration.Controls.Add(Actions(capture, ActionButton("删除方案", DeleteProfile)));
        allowScale.Margin = new Padding(0, 7, 0, 3);
        calibration.Controls.Add(allowScale);
        calibration.Controls.Add(setupLabel);
        WrapLabel(calibration, setupLabel);
        AddCard(columns, calibration, 1, 0);

        var startup = Section("启动与托盘");
        var launcherLabel = AppVisuals.Label("游戏启动器", 9, muted: true);
        startup.Controls.Add(launcherLabel);
        startup.Controls.Add(FieldRow(TextField(launcher, "游戏启动器"), ActionButton("更换", ChooseLauncher)));
        startup.Controls.Add(Actions(ActionButton("开启随游戏启动", () => _ = SetGameStartupAsync(true)),
            ActionButton("关闭随游戏启动", () => _ = SetGameStartupAsync(false))));
        var trayNote = AppVisuals.Label("关闭窗口后，助手会留在系统托盘。", 9, muted: true);
        startup.Controls.Add(trayNote);
        WrapLabel(startup, trayNote);
        AddCard(columns, startup, 1, 1);

        var footer = Stack(2);
        footer.Dock = DockStyle.Bottom;
        footer.Padding = new Padding(24, 0, 24, 16);
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var credit = AppVisuals.Label("© 2026 MuMu_Mortis · GitHub", 9, muted: true);
        credit.UseMnemonic = false;
        credit.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        status.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        status.Margin = credit.Margin = new Padding(10, 2, 10, 4);
        footer.Controls.Add(status, 0, 0);
        footer.Controls.Add(credit, 1, 0);
        footer.SizeChanged += (_, _) => WrapStatus();
        credit.SizeChanged += (_, _) => WrapStatus();
        Controls.Add(footer);
        WrapStatus();

        void WrapStatus()
        {
            int width = footer.ClientSize.Width - footer.Padding.Horizontal - status.Margin.Horizontal
                - credit.Width - credit.Margin.Horizontal;
            status.MaximumSize = new Size(Math.Max(1, width), 0);
        }
    }

    private void ApplyTheme()
    {
        themeSwitch.Text = Theme.Name;
        Theme.Apply(this);
        Theme.ApplyTrayMenu(trayMenu);
    }

    private static TableLayoutPanel Stack(int columns = 1) => new()
    {
        ColumnCount = columns, Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        BackColor = Color.Transparent, Margin = Padding.Empty
    };

    private static TableLayoutPanel Section(string title)
    {
        var section = Stack();
        var heading = AppVisuals.Label(title, 15, true);
        heading.Margin = new Padding(0, 0, 0, 10);
        section.Controls.Add(heading);
        return section;
    }

    private static AppSurface Surface(Control content, bool gradient = false)
    {
        var surface = new AppSurface(gradient ? 27 : 23, gradient)
        {
            Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = gradient ? new Padding(25, 21, 25, 21) : new Padding(20, 16, 20, 16),
            Margin = new Padding(0, 0, 0, 15)
        };
        surface.Controls.Add(content);
        return surface;
    }

    private static void AddCard(TableLayoutPanel columns, Control content, int column, int row)
    {
        var card = Surface(content);
        card.Dock = DockStyle.Fill;
        card.Margin = column == 0 ? new Padding(0, 0, 8, 15) : new Padding(8, 0, 0, 15);
        columns.Controls.Add(card, column, row);
    }

    private static AppButton ActionButton(string label, Action action, bool primary = false)
    {
        var button = new AppButton(label, primary);
        button.Click += (_, _) => action();
        return button;
    }

    private static FlowLayoutPanel Actions(params Control[] controls)
    {
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Color.Transparent, Margin = new Padding(0, 4, 0, 4)
        };
        panel.Controls.AddRange(controls);
        return panel;
    }

    private static Control FieldRow(string label, Control field) => FieldRow(AppVisuals.Label(label), field);

    private static Control FieldRow(Control leading, Control trailing)
    {
        var row = Stack(2);
        bool actionAtEnd = trailing is AppButton;
        row.ColumnStyles.Add(new ColumnStyle(actionAtEnd ? SizeType.Percent : SizeType.AutoSize, 100));
        row.ColumnStyles.Add(new ColumnStyle(actionAtEnd ? SizeType.AutoSize : SizeType.Percent, 100));
        leading.Anchor = leading is AppSurface ? AnchorStyles.Left | AnchorStyles.Right : AnchorStyles.Left;
        trailing.Anchor = actionAtEnd ? AnchorStyles.Right : AnchorStyles.Left | AnchorStyles.Right;
        row.Controls.Add(leading, 0, 0);
        row.Controls.Add(trailing, 1, 0);
        return row;
    }

    private static Control TextField(TextBox field, string name)
    {
        field.AccessibleName = name;
        field.BorderStyle = BorderStyle.None;
        field.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        field.Margin = Padding.Empty;
        var background = new AppSurface(9, field: true)
        {
            Height = 31, Padding = new Padding(9, 0, 9, 0), Margin = new Padding(6, 3, 6, 3)
        };
        var inner = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 1, BackColor = Color.Transparent };
        inner.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        inner.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        inner.Controls.Add(field, 0, 0);
        background.Controls.Add(inner);
        return background;
    }

    private static void WrapLabel(Control container, Label label) => container.SizeChanged += (_, _) =>
        label.MaximumSize = new Size(Math.Max(100, container.ClientSize.Width - container.Padding.Horizontal - label.Margin.Horizontal), 0);

    public void OpenWindow()
    {
        if (closing) return;
        ShowInTaskbar = true;
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        nextForegroundRefresh = 0;
    }

    private void HideToTray(string message)
    {
        Hide();
        status.Text = message;
        Opacity = 1;
    }

    internal async Task ExitAsync()
    {
        if (closing) return;
        closing = true;
        interactionVersion++;
        timer.Stop();
        while (clicking)
            await Task.Delay(15);
        exitRequested = true;
        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!e.Cancel && !exitRequested && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            HideToTray("助手正在托盘运行。");
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            timer.Dispose();
            tray.Dispose();
            trayMenu.Dispose();
            Icon = null;
            appIcon.Dispose();
        }
        base.Dispose(disposing);
    }

    private void ChangeKey(bool fixedClick)
    {
        var current = fixedClick ? preferences.ClickKey : preferences.BoardKey;
        var other = fixedClick ? preferences.BoardKey : preferences.ClickKey;
        using var picker = new ShortcutPicker(fixedClick ? "点击标定位置" : "切换棋盘", current, other, Theme);
        pickingShortcut = true;
        interactionVersion++;
        try
        {
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            if (fixedClick) preferences.ClickKey = picker.Result;
            else preferences.BoardKey = picker.Result;
            UpdateKeyButtons();
            Save("已保存快捷键。");
        }
        finally { pickingShortcut = false; }
    }

    private void ResetKeys()
    {
        (preferences.ClickKey, preferences.BoardKey) = (Keys.Space, Keys.X);
        interactionVersion++;
        UpdateKeyButtons();
        Save("已恢复默认快捷键。");
    }

    private void UpdateKeyButtons()
    {
        clickKey.Text = ShortcutPicker.NameOf(preferences.ClickKey);
        clickKey.AccessibleName = $"更改点击按键（{clickKey.Text}）";
        boardKey.Text = ShortcutPicker.NameOf(preferences.BoardKey);
        boardKey.AccessibleName = $"更改棋盘切换按键（{boardKey.Text}）";
        previousSpace = GameWindow.KeyDown(preferences.ClickKey);
        previousX = GameWindow.KeyDown(preferences.BoardKey);
        UpdateProgression();
    }

    private void StartGame() => status.Text = GameLauncher.Start(preferences.Launcher);

    private bool updatingStartup;

    private async Task SetGameStartupAsync(bool enabled)
    {
        if (updatingStartup || Environment.ProcessPath is not { } executable)
            return;

        string script = Path.Combine(AppContext.BaseDirectory, "源码", "游戏联动.ps1");
        if (!File.Exists(script))
        {
            status.Text = "找不到游戏联动设置文件。请把工具和源码目录放在一起。";
            return;
        }

        updatingStartup = true;
        status.Text = enabled ? "正在注册游戏启动事件…" : "正在移除游戏启动事件…";
        try
        {
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,
                @"WindowsPowerShell\v1.0\powershell.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                StandardErrorEncoding = System.Text.Encoding.UTF8
            };
            foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-File", script,
                "-Action", enabled ? "Install" : "Remove", "-ToolPath", executable })
                start.ArgumentList.Add(argument);

            using var process = Process.Start(start) ?? throw new InvalidOperationException("无法打开联动设置。");
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            var message = (await output).Trim();
            var error = (await errors).Trim();
            status.Text = message.Length > 0 ? message : error.Length > 0 ? error : "联动设置未返回状态。";
        }
        catch (Exception ex) when (ex is IOException or Win32Exception or InvalidOperationException)
        {
            status.Text = "游戏联动设置失败：" + ex.Message;
        }
        finally
        {
            updatingStartup = false;
        }
    }

    private void ChooseLauncher()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "选择王者万象棋快捷方式或官方启动器",
            Filter = "游戏启动器或快捷方式|*.exe;*.lnk;*.url",
            DereferenceLinks = false,
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        preferences.Launcher = dialog.FileName;
        launcher.Text = preferences.Launcher;
        Save("已保存启动入口。");
    }

    private void SaveNames()
    {
        if (target.Text.Trim().Length == 0 || own.Text.Trim().Length == 0)
        {
            status.Text = "请同时填入目标玩家和自己的游戏昵称。";
            return;
        }

        if (PlayerOcr.Normalize(target.Text) == PlayerOcr.Normalize(own.Text))
        {
            status.Text = "目标玩家和自己的昵称需要不同。";
            return;
        }

        preferences.Target = target.Text.Trim();
        preferences.Own = own.Text.Trim();
        returnNext = false;
        interactionVersion++;
        UpdateProgression();
        Save("已保存两个昵称。");
    }

    private void Save(string message)
    {
        try
        {
            preferences.Save();
            status.Text = message;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            status.Text = "设置当前可用，写入文件失败：" + ex.Message;
        }
    }

    private void ArmCapture()
    {
        interactionVersion++;
        captureArmed = !captureArmed;
        capture.Text = captureArmed ? "取消截图" : "截图标定";
        status.Text = captureArmed
            ? "切回对局，按 F8 截图。截图后切回本工具完成标定。"
            : "已取消截图。";
    }

    private void ResetSequence()
    {
        interactionVersion++;
        returnNext = false;
        UpdateProgression();
    }

    private void UpdateSetupLabel()
    {
        setupLabel.Text = profiles.SelectedItem is CalibrationProfile profile
            ? $"当前方案为「{profile.Name}」。调整游戏 UI 后可另存一套方案。"
            : "首次使用请截图标定。";
    }

    private void RefreshProfiles()
    {
        updatingProfiles = true;
        profiles.Items.Clear();
        profiles.Items.AddRange(preferences.Profiles.Cast<object>().ToArray());
        profiles.SelectedItem = preferences.Profiles.Find(profile => profile.Name == preferences.SelectedProfile)
            ?? preferences.Profiles.FirstOrDefault();
        preferences.SelectedProfile = (profiles.SelectedItem as CalibrationProfile)?.Name ?? "";
        updatingProfiles = false;
        UpdateSetupLabel();
    }

    private void DeleteProfile()
    {
        if (profiles.SelectedItem is not CalibrationProfile profile ||
            MessageBox.Show(this, $"删除标定方案「{profile.Name}」？", Text, MessageBoxButtons.YesNo) != DialogResult.Yes)
            return;
        interactionVersion++;
        preferences.Profiles.Remove(profile);
        RefreshProfiles();
        Save("标定方案已删除。");
    }

    private void UpdateProgression()
    {
        string key = ShortcutPicker.NameOf(preferences.BoardKey);
        progression.Text = returnNext
            ? $"下次按 {key} 回到 {preferences.Own} 的棋盘"
            : preferences.Target.Length > 0
                ? $"下次按 {key} 访问 {preferences.Target} 的棋盘"
                : "保存两个昵称后即可切换棋盘。";
    }

    private void Poll()
    {
        nint window = GameWindow.Foreground();
        if (window != previousGame)
        {
            interactionVersion++;
            previousGame = window;
            nextForegroundRefresh = 0;
            if (window != 0)
            {
                GameBecameForeground?.Invoke();
                previousSpace = GameWindow.KeyDown(preferences.ClickKey);
                previousX = GameWindow.KeyDown(preferences.BoardKey);
                previousF8 = GameWindow.KeyDown(Keys.F8);
            }
        }

        if (Visible && WindowState != FormWindowState.Minimized)
        {
            long now = Environment.TickCount64;
            if (now >= nextForegroundRefresh)
            {
                RefreshForegroundLabel(window);
                nextForegroundRefresh = now + 250;
            }
        }
        if (window == 0 || captureOpen || pickingShortcut)
            return;

        bool f8 = captureArmed && GameWindow.KeyDown(Keys.F8);
        bool space = GameWindow.KeyDown(preferences.ClickKey);
        bool x = GameWindow.KeyDown(preferences.BoardKey);
        bool takeCapture = f8 && !previousF8;
        bool clickSpace = space && !previousSpace;
        bool clickX = x && !previousX;
        previousF8 = f8;
        previousSpace = space;
        previousX = x;

        if (takeCapture)
        {
            CaptureSetup(window);
            return;
        }

        if (captureArmed || clicking || !enabled.Checked || (!clickSpace && !clickX) ||
            GameWindow.KeyDown(Keys.ControlKey) || GameWindow.KeyDown(Keys.Menu) ||
            GameWindow.KeyDown(Keys.ShiftKey) || GameWindow.KeyDown(Keys.LWin) || GameWindow.KeyDown(Keys.RWin))
            return;

        var area = GameWindow.ClientArea(window);
        var active = preferences.FindProfile(area.Size);
        if (active is null || area.Width < 200 || area.Height < 200)
        {
            status.Text = "请先为当前游戏画面截图标定。";
            return;
        }

        Setup setup = active.Layout.Fit(area.Size);
        if (!setup.Valid)
        {
            status.Text = "换算后的范围过小，请为当前游戏画面截图标定。";
            return;
        }

        if (clickSpace)
        {
            interactionVersion++;
            _ = ClickSpaceAsync(window, area, setup.SpacePoint);
            return;
        }

        if (clickX && !reading)
            _ = SwitchBoardAsync(window, area, setup);
    }

    private void RefreshForegroundLabel(nint window)
    {
        const string waiting = "等待游戏进入前台";
        if (window == 0)
        {
            if (foregroundLabel.Text != waiting)
                foregroundLabel.Text = waiting;
            return;
        }

        var area = GameWindow.ClientArea(window);
        var active = preferences.FindProfile(area.Size);
        string activity = active is null ? $"游戏在前台 · {area.Width} × {area.Height}"
            : $"游戏在前台 · {area.Width} × {area.Height} · {active.Name}";
        if (foregroundLabel.Text != activity)
            foregroundLabel.Text = activity;
    }

    private async Task ClickSpaceAsync(nint window, Rectangle area, Point point)
    {
        var error = await ClickAsync(window, area, point);
        if (!IsDisposed)
            status.Text = error ?? "已点击标定位置。";
    }

    private async Task<string?> ClickAsync(nint window, Rectangle area, Point point)
    {
        clicking = true;
        try { return await GameWindow.ClickAsync(window, area, point); }
        finally { clicking = false; }
    }

    private void CaptureSetup(nint window)
    {
        captureArmed = false;
        captureOpen = true;
        capture.Text = "截图标定";
        try
        {
            var area = GameWindow.ClientArea(window);
            if (area.Width < 200 || area.Height < 200)
            {
                status.Text = "游戏画面过小，请恢复游戏窗口再试。";
                return;
            }

            using var screenshot = GameWindow.Capture(area);
            if (GameWindow.Foreground() != window || GameWindow.ClientArea(window) != area)
            {
                status.Text = "截图时游戏窗口发生变化，请重新截图。";
                return;
            }

            status.Text = "已截图，请切回工具完成标定。";
            OpenWindow();
            var previous = preferences.Profiles.Find(p => p.Name == preferences.SelectedProfile
                && p.Layout.Width == area.Width && p.Layout.Height == area.Height);
            string defaultName = previous?.Name ?? $"{area.Width}×{area.Height}";
            using var editor = new CalibrationForm(screenshot, previous?.Layout, defaultName, Theme);
            if (editor.ShowDialog(this) == DialogResult.OK && editor.Result is { } setup)
            {
                string name = editor.ProfileName;
                int existing = preferences.Profiles.FindIndex(p =>
                    string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
                var profile = new CalibrationProfile(name, setup);
                if (existing >= 0)
                    preferences.Profiles[existing] = profile;
                else
                    preferences.Profiles.Add(profile);
                preferences.SelectedProfile = name;
                RefreshProfiles();
                Save($"「{name}」已保存。切回游戏后可用快捷键。");
                return;
            }

            status.Text = "已取消本次标定。";
        }
        catch (Exception ex) when (ex is Win32Exception or ArgumentException or ExternalException)
        {
            status.Text = "截图失败：" + ex.Message;
        }
        finally
        {
            captureOpen = false;
        }
    }

    private async Task SwitchBoardAsync(nint window, Rectangle area, Setup setup)
    {
        string name = returnNext ? preferences.Own : preferences.Target;
        if (name.Length == 0 || preferences.Own.Length == 0)
        {
            status.Text = "请先填好并保存两个昵称。";
            return;
        }

        reading = true;
        int version = interactionVersion;
        try
        {
            var names = setup.NamesArea;
            var screenArea = new Rectangle(area.X + names.X, area.Y + names.Y, names.Width, names.Height);
            using var screenshot = GameWindow.Capture(screenArea);
            if (GameWindow.Foreground() != window || GameWindow.ClientArea(window) != area)
                return;

            status.Text = $"正在识别「{name}」…";
            var match = await PlayerOcr.FindAsync(screenshot, name);
            if (IsDisposed)
                return;
            if (version != interactionVersion || GameWindow.Foreground() != window || GameWindow.ClientArea(window) != area)
            {
                if (status.Text == $"正在识别「{name}」…")
                    status.Text = "识别期间游戏窗口或设置发生变化，本次操作已取消。";
                return;
            }

            if (match.Bounds is not { } bounds)
            {
                status.Text = match.Feedback;
                return;
            }

            var point = setup.AvatarFor(bounds);
            var error = await ClickAsync(window, area, point);
            if (IsDisposed)
                return;
            if (error is not null)
            {
                status.Text = error;
                return;
            }

            returnNext = !returnNext;
            status.Text = $"已点击「{name}」所在行的头像位置。";
            UpdateProgression();
        }
        catch (Exception ex) when (ex is Win32Exception or ArgumentException or ExternalException or InvalidOperationException)
        {
            if (!IsDisposed)
                status.Text = "识别失败：" + ex.Message;
        }
        finally
        {
            reading = false;
        }
    }
}
