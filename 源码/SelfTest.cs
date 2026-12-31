using System.Diagnostics;
using System.Drawing.Text;
using System.Text.Json;

internal static class SelfTest
{
    public static int Run(string logPath, string? screenshotPath)
    {
        using var host = new Form { ShowInTaskbar = false, Opacity = 0, Size = new Size(1, 1) };
        int exit = 1;
        host.Shown += async (_, _) =>
        {
            try
            {
                var log = await VerifyAsync(screenshotPath, Path.GetDirectoryName(Path.GetFullPath(logPath))!);
                File.WriteAllLines(logPath, log);
                exit = 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(logPath, ex.ToString());
            }
            finally
            {
                host.Close();
            }
        };
        Application.Run(host);
        return exit;
    }

    private static async Task<IReadOnlyList<string>> VerifyAsync(string? screenshotPath, string testDirectory)
    {
        const string target = "测试玩家甲";
        const string own = "测试玩家乙";
        using var sample = new Bitmap(240, 240);
        using (var graphics = Graphics.FromImage(sample))
        using (var font = new Font("Microsoft YaHei UI", 19))
        {
            graphics.Clear(Color.FromArgb(26, 31, 49));
            graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            graphics.DrawString(target, font, Brushes.White, 7, 16);
            graphics.DrawString("测试玩家丙", font, Brushes.White, 7, 78);
            graphics.DrawString(own, font, Brushes.White, 7, 140);
            graphics.DrawString("Player88", font, Brushes.White, 7, 195);
        }

        var watch = Stopwatch.StartNew();
        var names = await PlayerOcr.ReadPreviewAsync(sample);
        var log = new List<string> { $"Windows OCR: {watch.ElapsedMilliseconds} ms" };
        log.AddRange(names.Select(name => $"{name.Text} {name.Bounds}"));
        var targetResult = await PlayerOcr.FindAsync(sample, target);
        var ownResult = await PlayerOcr.FindAsync(sample, own);
        var englishResult = await PlayerOcr.FindAsync(sample, "Player88");
        Require(targetResult.Bounds is { Y: >= 15 and < 55 }, "Target nickname matched its row");
        Require(ownResult.Bounds is { Y: >= 140 and < 173 }, "Own nickname matched its row");
        Require(englishResult.Bounds is { Y: >= 190 and < 225 }, "English nickname matched its row");
        Require((await PlayerOcr.FindAsync(sample, "测试玩家")).Bounds is null, "Partial names do not match");
        Require(PlayerOcr.Match([names[0], names[0]], target) is { Bounds: null }, "Ambiguous names do not match");
        Require(PlayerOcr.Normalize(" Ａ B 了 ") == "AB了", "Spacing and character width normalize");
        Require(GameLauncher.Discover().Length > 0, "Official game shortcut was found");
        var inputs = GameWindow.ClickSequence(new Rectangle(-1920, 0, 5360, 1440),
            new Point(2500, 900), new Point(-700, 690));
        Require(inputs.Length == 4 && inputs[1].Data.Flags == 2 && inputs[2].Data.Flags == 4,
            "Input is ordered as move, press, release, restore");
        Require(inputs[0].Data.Flags == 0xE001 && inputs[3].Data.Flags == 0xE001 &&
            inputs[3].Data.X == (1220L * 65536 + 32768) / 5360 &&
            inputs[3].Data.Y == (690L * 65536 + 32768) / 1440,
            "Cursor restoration uses its original virtual-desktop coordinates");
        var wide = new Setup(3440, 1440, 3280, 1160, 180, 100, 200, 160, 100, 5);
        var hd = wide.Fit(new Size(1920, 1080));
        Require(hd.Valid && hd.SpacePoint == new Point(1800, 870) && hd.AvatarX == 75,
            "Window aspect ratio changes honor the nearest game corner");
        var presets = new Preferences
        {
            Profiles = [new("大 UI", wide), new("小 UI", wide with { AvatarX = 100 }), new("1080p", hd)],
            SelectedProfile = "小 UI"
        };
        Require(presets.FindProfile(new Size(3440, 1440))?.Layout.AvatarX == 100, "Same-size presets are selectable");
        Require(presets.FindProfile(new Size(1920, 1080))?.Name == "1080p", "Saved resolution is matched");
        Require(presets.FindProfile(new Size(1600, 900)) is null, "Unguided scaling stays off by default");
        presets.ScaleLayout = true;
        Require(presets.FindProfile(new Size(1600, 900))?.Name == "小 UI", "Scaling uses requested preset");

        using (var picker = new ShortcutPicker("点击标定位置", Keys.Space, Keys.X))
        {
            picker.CaptureKey(Keys.X);
            Require(picker.DialogResult == DialogResult.None, "A shortcut already in use cannot be assigned");
            picker.CaptureKey(Keys.F8);
            Require(picker.DialogResult == DialogResult.None, "The screenshot key stays reserved");
            picker.CaptureKey(Keys.G);
            Require(picker.DialogResult == DialogResult.OK && picker.Result == Keys.G, "Key capture accepts a replacement shortcut");
        }
        var legacyKeys = JsonSerializer.Deserialize<Preferences>("{}");
        Require(legacyKeys is { ClickKey: Keys.Space, BoardKey: Keys.X, DarkMode: false },
            "Old settings keep default shortcuts and the light theme");
        var configuredKeys = JsonSerializer.Deserialize<Preferences>(JsonSerializer.Serialize(
            new Preferences { ClickKey = Keys.G, BoardKey = Keys.F9, DarkMode = true }))!;
        configuredKeys.NormalizeKeys();
        Require(configuredKeys is { ClickKey: Keys.G, BoardKey: Keys.F9, DarkMode: true },
            "Custom shortcuts and the selected theme survive a settings round trip");
        configuredKeys.BoardKey = Keys.G;
        configuredKeys.NormalizeKeys();
        Require(configuredKeys is { ClickKey: Keys.Space, BoardKey: Keys.X }, "Malformed duplicate shortcuts recover to defaults");

        using (var appearance = new Form())
        {
            var card = new AppSurface();
            var field = new TextBox();
            var note = AppVisuals.Label("状态", muted: true);
            card.Controls.AddRange([field, note]);
            appearance.Controls.Add(card);
            AppTheme.Dark.Apply(appearance);
            Require(appearance.BackColor == AppTheme.Dark.Background && card.Theme == AppTheme.Dark &&
                field.BackColor == AppTheme.Dark.Field && note.ForeColor == AppTheme.Dark.Muted,
                "Dark theme reaches nested surfaces, fields and labels");
            AppTheme.Light.Apply(appearance);
            Require(appearance.BackColor == AppTheme.Light.Background && card.Theme == AppTheme.Light &&
                field.BackColor == AppTheme.Light.Field && note.ForeColor == AppTheme.Light.Muted,
                "Light theme restores nested surfaces, fields and labels");
        }

        using (var window = new MainForm(fromGame: true))
        {
            var started = new TaskCompletionSource();
            window.Shown += (_, _) => started.SetResult();
            window.Show();
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Require(!window.Visible && !window.IsDisposed, "Game startup keeps the assistant in the notification area");
            window.OpenWindow();
            Require(window.Visible && window.ShowInTaskbar && window.WindowState == FormWindowState.Normal,
                "The tray restores the main window");
            VerifyMainLayout(window);
            window.Close();
            Require(!window.Visible && !window.IsDisposed, "Closing the window hides it without stopping the assistant");
            window.OpenWindow();
            Require(window.Visible, "The hidden assistant can be reopened");
            window.Close();
            await window.ExitAsync();
            Require(window.IsDisposed, "Explicit exit closes the assistant from the tray");
        }
        log.Add("Shortcut capture, settings and tray lifecycle: PASS");
        await VerifyGameExitAsync(testDirectory);
        log.Add("The last game process exiting closes the assistant: PASS");
        if (screenshotPath is not null)
        {
            using var screenshot = new Bitmap(screenshotPath);
            Require(screenshot.Size == new Size(wide.Width, wide.Height), "Screenshot matches the sample layout");
            using var calibration = new CalibrationForm(screenshot, wide, "测试方案");
            using var crop = screenshot.Clone(wide.NamesArea, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            foreach (var size in new[] { screenshot.Size, new Size(1920, 1080), new Size(1600, 900) })
            {
                var layout = wide.Fit(size);
                using var scaled = new Bitmap(crop, layout.NamesArea.Size);
                var recognized = await PlayerOcr.ReadPreviewAsync(scaled);
                Require(recognized.Count > 0, $"Game screenshot at {size.Width} x {size.Height}: OCR returned no text");
                log.Add($"Game screenshot at {size.Width} x {size.Height}: {recognized.Count} text lines recognized");
            }
        }
        log.Add("PASS");
        return log;
    }

    private static async Task VerifyGameExitAsync(string directory)
    {
        string probeName = "WXQHelper.ExitProbe-" + Guid.NewGuid().ToString("N");
        string executable = Path.Combine(directory, probeName + ".exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), executable);
        try
        {
            using var first = StartProbe();
            using var second = StartProbe();
            using var assistant = new MainForm(fromGame: true);
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            assistant.FormClosed += (_, _) => closed.SetResult();
            var shown = new TaskCompletionSource();
            assistant.Shown += (_, _) => shown.SetResult();
            assistant.Show();
            await shown.Task.WaitAsync(TimeSpan.FromSeconds(5));

            using var lifetime = new GameLifetime(probeName, assistant.ExitAsync);
            lifetime.Start(SynchronizationContext.Current!, gameAlreadyStarted: true);
            first.Kill();
            await first.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            await Task.Delay(200);
            Require(!closed.Task.IsCompleted && !second.HasExited, "One remaining game process keeps the assistant open");

            second.Kill();
            await second.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Require(assistant.IsDisposed, "The helper and tray are disposed after the final game process exits");
        }
        finally
        {
            File.Delete(executable);
        }

        Process StartProbe() => Process.Start(new ProcessStartInfo(executable, "-n 7 127.0.0.1")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true
        })!;
    }

    private static void VerifyMainLayout(MainForm window)
    {
        var controls = Descendants(window).ToArray();
        var credit = controls.OfType<AppLabel>().Single(label => label.Text == "© 2026 MuMu_Mortis · GitHub");
        var status = credit.Parent!.Controls.OfType<AppLabel>().Single(label => label != credit);
        var shortcuts = controls.OfType<AppCheckBox>().Single(check => check.Text == "启用快捷键");
        var theme = controls.OfType<AppCheckBox>().Single(check => check.AccessibleName == "月之暗面");
        Require(shortcuts.Parent == theme.Parent && shortcuts.Left == theme.Left && shortcuts.Top > theme.Top,
            "Theme and shortcut switches are stacked and aligned");
        Require(controls.All(control => control.Text != "启动游戏"), "There is no launch button in the main window");

        window.Size = window.MinimumSize;
        status.Text = string.Concat(Enumerable.Repeat("长系统提示，用于验证窄窗口中署名和状态的布局。", 4));
        foreach (var palette in new[] { AppTheme.Light, AppTheme.Dark })
        {
            palette.Apply(window);
            window.PerformLayout();
            Require(credit.Top == status.Top && credit.Left > status.Right && credit.Right <= credit.Parent.ClientSize.Width &&
                credit.Parent.Bottom == window.ClientSize.Height && credit.ForeColor == status.ForeColor && credit.Font.Equals(status.Font),
                "Footer remains aligned and legible with a long message in both themes at minimum size");
        }

        static IEnumerable<Control> Descendants(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                yield return child;
                foreach (var descendant in Descendants(child))
                    yield return descendant;
            }
        }
    }

    private static void Require(bool condition, string check)
    {
        if (!condition)
            throw new InvalidOperationException(check);
    }
}
