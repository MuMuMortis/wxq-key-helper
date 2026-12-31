using System.ComponentModel;
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;

internal sealed class GameLifetime(string processName, Func<Task> exitAssistant) : IDisposable
{
    private static readonly int sessionId = GetSessionId();
    private SynchronizationContext? ui;
    private ManagementEventWatcher? startup;
    private Process? game;
    private bool disposed;

    private static int GetSessionId()
    {
        using var current = Process.GetCurrentProcess();
        return current.SessionId;
    }

    public void Start(SynchronizationContext context, bool gameAlreadyStarted)
    {
        ui = context;
        if (WatchRunningGame())
            return;
        if (gameAlreadyStarted)
        {
            Post(CheckGameExit);
            return;
        }

        startup = new ManagementEventWatcher(@"root\cimv2",
            $"SELECT * FROM Win32_ProcessStartTrace WHERE ProcessName = '{processName}.exe' AND SessionID = {sessionId}");
        startup.EventArrived += (_, _) => Post(WatchStartedGame);
        try { startup.Start(); }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or COMException)
        {
            StopWatchingStartup();
        }

        // A process can start between the first lookup and registration of the startup event.
        WatchStartedGame();
    }

    private void Post(Action action) => ui!.Post(_ =>
    {
        if (!disposed)
            action();
    }, null);

    internal void WatchStartedGame()
    {
        if (!disposed && game is null && WatchRunningGame())
            StopWatchingStartup();
    }

    private bool WatchRunningGame()
    {
        var processes = Process.GetProcessesByName(processName);
        try
        {
            foreach (var process in processes)
            {
                if (!GameLauncher.InSession(process, sessionId))
                    continue;

                try
                {
                    process.Exited += (_, _) => Post(CheckGameExit);
                    process.EnableRaisingEvents = true;
                    game = process;
                    return true;
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
                {
                    // A candidate can exit during enumeration. Continue with any other instances.
                }
            }
            return false;
        }
        finally
        {
            foreach (var process in processes)
            {
                if (process != game)
                    process.Dispose();
            }
        }
    }

    private async void CheckGameExit()
    {
        if (game is { HasExited: false })
            return;

        game?.Dispose();
        game = null;
        if (!WatchRunningGame())
        {
            Dispose();
            await exitAssistant();
        }
    }

    private void StopWatchingStartup()
    {
        startup?.Dispose();
        startup = null;
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        StopWatchingStartup();
        game?.Dispose();
        game = null;
    }
}
