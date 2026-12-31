using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

internal static class GameWindow
{
    private static nint lastWindow;
    private static uint lastProcess;
    private static bool lastIsGame;

    public static bool KeyDown(Keys key) => (GetAsyncKeyState((int)key) & 0x8000) != 0;

    public static nint Foreground()
    {
        nint window = GetForegroundWindow();
        if (window == 0)
            return 0;
        GetWindowThreadProcessId(window, out uint processId);
        if (window != lastWindow || processId != lastProcess)
        {
            lastWindow = window;
            lastProcess = processId;
            lastIsGame = IsGame(window, processId);
        }

        return lastIsGame ? window : 0;
    }

    private static bool IsGame(nint window, uint processId)
    {
        if (processId == 0)
            return false;
        var name = new StringBuilder(256);
        GetWindowText(window, name, name.Capacity);
        if (!name.ToString().Contains("王者万象棋", StringComparison.Ordinal))
            return false;
        try
        {
            using var process = Process.GetProcessById((int)processId);
            return process.ProcessName.Equals("WXQ", StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    public static Rectangle ClientArea(nint window)
    {
        var origin = new Point();
        if (window == 0 || !GetClientRect(window, out var rect) || !ClientToScreen(window, ref origin))
            return Rectangle.Empty;
        return new Rectangle(origin.X, origin.Y, rect.Right, rect.Bottom);
    }

    public static Bitmap Capture(Rectangle area)
    {
        var bitmap = new Bitmap(area.Width, area.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        try
        {
            using var graphics = Graphics.FromImage(bitmap);
            graphics.CopyFromScreen(area.Location, Point.Empty, area.Size);
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    public static async Task<string?> ClickAsync(nint window, Rectangle expectedArea, Point clientPoint)
    {
        var area = ClientArea(window);
        if (area != expectedArea || !new Rectangle(Point.Empty, area.Size).Contains(clientPoint) ||
            Foreground() != window || window == 0)
            return "游戏窗口已切换或移动，本次操作已取消。";

        var point = new Point(area.X + clientPoint.X, area.Y + clientPoint.Y);
        if (!PointIsInWindow(point, window))
            return "点击位置被其他窗口挡住，本次操作已取消。";

        var desktop = SystemInformation.VirtualScreen;
        if (!desktop.Contains(point))
            return "点击位置超出屏幕，本次操作已取消。";

        if (Foreground() != window)
            return "游戏已离开前台，本次操作已取消。";
        if (!GetCursorPos(out var original) || !desktop.Contains(original))
            return "无法记录当前鼠标位置，本次操作已取消。";

        if ((GetAsyncKeyState(1) & 0x8000) != 0)
            return "检测到左键已按下，本次快捷键点击已取消。";

        var inputs = ClickSequence(desktop, point, original);
        if (!Send(inputs[0]))
            return "Windows 未移动鼠标。请检查工具与游戏的管理员权限。";

        bool pressed = false;
        try
        {
            // Give the game time to process the position and each edge of the click.
            await Task.Delay(15);
            if (!CursorIsAt(point) || Foreground() != window || ClientArea(window) != expectedArea ||
                !PointIsInWindow(point, window) || (GetAsyncKeyState(1) & 0x8000) != 0)
                return "目标窗口或鼠标位置已改变，本次快捷键点击已取消。";

            if (!Send(inputs[1]))
                return "Windows 未按下鼠标左键。";
            pressed = true;

            await Task.Delay(20);
            if (!Send(inputs[2]))
                return "Windows 未松开鼠标左键。";
            pressed = false;

            await Task.Delay(15);
            return null;
        }
        finally
        {
            if (pressed)
                Send(inputs[2]);
            if (Foreground() == window && CursorIsAt(point))
                Send(inputs[3]);
        }
    }

    private static bool PointIsInWindow(Point point, nint window)
    {
        nint atPoint = WindowFromPoint(point);
        return atPoint != 0 && GetAncestor(atPoint, 2) == window;
    }

    private static bool CursorIsAt(Point point) =>
        GetCursorPos(out var actual) && Math.Abs(actual.X - point.X) <= 2 && Math.Abs(actual.Y - point.Y) <= 2;

    private static bool Send(Input input) => SendInput(1, [input], Marshal.SizeOf<Input>()) == 1;

    internal static Input[] ClickSequence(Rectangle desktop, Point target, Point original) =>
    [
        AbsoluteMove(desktop, target),
        new Input(new Mouse(0, 0, 0x0002)),
        new Input(new Mouse(0, 0, 0x0004)),
        AbsoluteMove(desktop, original)
    ];

    private static Input AbsoluteMove(Rectangle desktop, Point point)
    {
        int x = (int)(((long)(point.X - desktop.Left) * 65536 + 32768) / desktop.Width);
        int y = (int)(((long)(point.Y - desktop.Top) * 65536 + 32768) / desktop.Height);
        const uint move = 0x0001, noCoalesce = 0x2000, virtualDesktop = 0x4000, absolute = 0x8000;
        return new Input(new Mouse(x, y, move | noCoalesce | virtualDesktop | absolute));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct Input(Mouse mouse)
    {
        public readonly uint Type = 0;
        public readonly Mouse Data = mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct Mouse(int x, int y, uint flags)
    {
        public readonly int X = x, Y = y;
        public readonly uint MouseData = 0, Flags = flags, Time = 0;
        public readonly nuint ExtraInfo = 0;
    }

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint window, StringBuilder text, int size);
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint window, out Rect rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(nint window, ref Point point);
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, Input[] inputs, int size);
}
