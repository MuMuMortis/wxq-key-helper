using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.Win32;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args.Length is 2 or 3 && args[0] == "--self-test")
            return SelfTest.Run(args[1], args.Length == 3 ? args[2] : null);

        bool fromGame = args.Length == 1 && args[0] == "--game-started";
        if (fromGame && !GameLauncher.IsRunning())
            return 0;

        using var showWindow = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\WXQHelper.ShowWindow");
        using var instance = new Mutex(true, @"Local\WXQHelper.MainWindow", out bool firstInstance);
        if (!firstInstance)
        {
            if (!fromGame)
                showWindow.Set();
            return 0;
        }

        using var form = new MainForm(fromGame);
        using var gameLifetime = new GameLifetime(GameLauncher.ProcessName, form.ExitAsync);
        form.GameBecameForeground += gameLifetime.WatchStartedGame;
        form.Shown += (_, _) =>
        {
            var ui = SynchronizationContext.Current!;
            var listener = ThreadPool.RegisterWaitForSingleObject(showWindow,
                (_, _) => ui.Post(_ => { if (!form.IsDisposed) form.OpenWindow(); }, null),
                null, Timeout.Infinite, executeOnlyOnce: false);
            form.FormClosed += (_, _) => listener.Unregister(null);
            gameLifetime.Start(ui, gameAlreadyStarted: fromGame);
        };
        Application.Run(form);
        return 0;
    }
}

internal sealed record Setup(int Width, int Height, int SpaceX, int SpaceY,
    int NamesX, int NamesY, int NamesWidth, int NamesHeight, int AvatarX, int AvatarOffset)
{
    public Rectangle NamesArea => new(NamesX, NamesY, NamesWidth, NamesHeight);
    public Point SpacePoint => new(SpaceX, SpaceY);

    public Setup Fit(Size size)
    {
        if (size == new Size(Width, Height))
            return this;

        double scale = size.Height / (double)Height;
        int Scale(int value) => (int)Math.Round(value * scale, MidpointRounding.AwayFromZero);
        int left = Scale(NamesX);
        int top = Scale(NamesY);

        // The game places its roster at the top left and its battle action at the bottom right.
        return new Setup(size.Width, size.Height, size.Width - Scale(Width - SpaceX),
            size.Height - Scale(Height - SpaceY), left, top, Scale(NamesX + NamesWidth) - left,
            Scale(NamesY + NamesHeight) - top, Scale(AvatarX), Scale(AvatarOffset));
    }

    public Point AvatarFor(Rectangle localName) =>
        new(AvatarX, NamesY + localName.Y + localName.Height / 2 + AvatarOffset);

    public bool Valid =>
        Width > 0 && Height > 0 && new Rectangle(0, 0, Width, Height).Contains(SpacePoint) &&
        NamesWidth >= 16 && NamesHeight >= 16 &&
        new Rectangle(0, 0, Width, Height).Contains(NamesArea) &&
        AvatarX >= 0 && AvatarX < Width && AvatarOffset > -Height && AvatarOffset < Height;
}

internal sealed record CalibrationProfile(string Name, Setup Layout)
{
    public override string ToString() => $"{Name}  ({Layout.Width} × {Layout.Height})";
}

internal sealed class Preferences
{
    private static readonly string ConfigPath = Path.Combine(AppContext.BaseDirectory, "设置.json");
    public string Launcher { get; set; } = "";
    public string Target { get; set; } = "";
    public string Own { get; set; } = "";
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Setup? Calibration { get; set; }
    public List<CalibrationProfile> Profiles { get; set; } = [];
    public string SelectedProfile { get; set; } = "";
    public bool ScaleLayout { get; set; }
    public bool DarkMode { get; set; }
    public Keys ClickKey { get; set; } = Keys.Space;
    public Keys BoardKey { get; set; } = Keys.X;

    internal void NormalizeKeys()
    {
        if (!ShortcutPicker.IsAllowed(ClickKey)) ClickKey = Keys.Space;
        if (!ShortcutPicker.IsAllowed(BoardKey)) BoardKey = Keys.X;
        if (ClickKey == BoardKey)
            (ClickKey, BoardKey) = (Keys.Space, Keys.X);
    }

    public CalibrationProfile? FindProfile(Size size)
    {
        var selected = Profiles.Find(profile => profile.Name == SelectedProfile);
        if (selected?.Layout is { } active && active.Width == size.Width && active.Height == size.Height)
            return selected;

        var candidates = Profiles.Where(profile => profile.Layout.Width == size.Width &&
            profile.Layout.Height == size.Height).Take(2).ToArray();
        return candidates.Length switch
        {
            1 => candidates[0],
            0 when ScaleLayout => selected,
            _ => null
        };
    }

    public static Preferences Load(out string? warning)
    {
        warning = null;
        try
        {
            if (!File.Exists(ConfigPath))
                return new Preferences();
            var settings = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(ConfigPath)) ?? new();
            settings.Target ??= "";
            settings.Own ??= "";
            settings.Launcher ??= "";
            settings.NormalizeKeys();
            settings.Profiles = (settings.Profiles ?? [])
                .Where(profile => profile?.Layout is { Valid: true } && !string.IsNullOrWhiteSpace(profile.Name))
                .DistinctBy(profile => profile.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (settings.Profiles.Count == 0 && settings.Calibration is { Valid: true } legacy)
                settings.Profiles.Add(new CalibrationProfile("原有标定", legacy));
            settings.Calibration = null;
            return settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            warning = "读取设置失败：" + ex.Message;
            return new Preferences();
        }
    }

    public void Save()
    {
        string temporary = ConfigPath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, ConfigPath, overwrite: true);
    }
}

internal static class GameLauncher
{
    internal const string ProcessName = "WXQ";
    private const string ShortcutName = "王者万象棋.lnk";

    public static string Discover()
    {
        var common = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string shortcut = Path.Combine(common, "WXQLauncher", ShortcutName);
        if (File.Exists(shortcut))
            return shortcut;

        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var registry = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            foreach (string keyName in registry?.GetSubKeyNames() ?? [])
            {
                using var entry = registry?.OpenSubKey(keyName);
                if (entry?.GetValue("DisplayName") as string != "王者万象棋" ||
                    entry.GetValue("InstallLocation") is not string folder)
                    continue;
                var locations = new[] {
                    Path.Combine(Directory.GetParent(folder)?.FullName ?? folder, ShortcutName),
                    Path.Combine(folder, "王者万象棋.exe")
                };
                foreach (string candidate in locations)
                {
                    if (File.Exists(candidate))
                        return candidate;
                }
            }
        }

        return "";
    }

    public static bool IsRunning()
    {
        var processes = Process.GetProcessesByName(ProcessName);
        try
        {
            using var current = Process.GetCurrentProcess();
            return processes.Any(process => InSession(process, current.SessionId));
        }
        finally
        {
            foreach (var process in processes)
                process.Dispose();
        }
    }

    internal static bool InSession(Process process, int sessionId)
    {
        try { return process.SessionId == sessionId; }
        catch (InvalidOperationException) { return false; }
        catch (Win32Exception) { return false; }
    }

    public static string Start(string path)
    {
        if (IsRunning())
            return "游戏已在运行。";
        if (!File.Exists(path))
            return "请选择游戏的官方启动器或快捷方式。";
        try
        {
            using var launcher = Process.Start(new ProcessStartInfo(path)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(path) ?? ""
            });
            return "已打开游戏启动器。进入对局后即可标定。";
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return "启动失败：" + ex.Message;
        }
    }
}

