using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

internal static class AppVisuals
{
    public static Label Label(string text, int size = 10, bool bold = false, bool muted = false) => new AppLabel
    {
        Text = text, AutoSize = true, BackColor = Color.Transparent, Muted = muted,
        Font = new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular)
    };

    public static GraphicsPath Rounded(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        int diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        if (diameter < 2)
        {
            path.AddRectangle(bounds);
            return path;
        }
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static Icon CreateIcon()
    {
        using var pixels = new Bitmap(32, 32);
        using var graphics = Graphics.FromImage(pixels);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var square = Rounded(new Rectangle(1, 1, 30, 30), 8);
        using var background = new LinearGradientBrush(new Rectangle(0, 0, 32, 32),
            Color.FromArgb(50, 151, 250), AppTheme.Light.Accent, 75f);
        graphics.FillPath(background, square);
        using var outline = new Pen(Color.White, 1.5f);
        using var key = Rounded(new Rectangle(6, 9, 20, 14), 4);
        graphics.DrawPath(outline, key);
        graphics.DrawLine(outline, 11, 15, 13, 15);
        graphics.DrawLine(outline, 15, 15, 17, 15);
        graphics.DrawLine(outline, 19, 15, 21, 15);
        graphics.DrawLine(outline, 12, 19, 20, 19);
        nint handle = pixels.GetHicon();
        try
        {
            using var icon = Icon.FromHandle(handle);
            return (Icon)icon.Clone();
        }
        finally { DestroyIcon(handle); }
    }

    public static Brush Backdrop(Control child, AppTheme theme)
    {
        Point offset = Point.Empty;
        for (Control? control = child; control?.Parent is { } parent; control = parent)
        {
            offset.Offset(-control.Left, -control.Top);
            if (parent is AppSurface surface) return surface.CreateFill(offset);
        }
        return new SolidBrush(theme.Background);
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint icon);
}

internal sealed class RoundedPath : IDisposable
{
    private Rectangle bounds;
    private int radius;
    private GraphicsPath? shape;

    public GraphicsPath Get(Rectangle rectangle, int cornerRadius)
    {
        if (shape is null || rectangle != bounds || cornerRadius != radius)
        {
            shape?.Dispose();
            bounds = rectangle;
            radius = cornerRadius;
            shape = AppVisuals.Rounded(bounds, radius);
        }
        return shape;
    }

    public void Dispose() => shape?.Dispose();
}

internal sealed class AppSurface : Panel
{
    private readonly int cornerRadius;
    private readonly bool gradient;
    private readonly bool field;
    private readonly RoundedPath outline = new();
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal AppTheme Theme { get; set; } = AppTheme.Light;
    internal Color InteriorColor => gradient ? Color.Transparent : this.field ? Theme.Field : Theme.Surface;

    public AppSurface(int cornerRadius = 23, bool gradient = false, bool field = false)
    {
        this.cornerRadius = cornerRadius;
        this.gradient = gradient;
        this.field = field;
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Color.Transparent;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var backdrop = AppVisuals.Backdrop(this, Theme);
        e.Graphics.FillRectangle(backdrop, e.ClipRectangle);
        if (ClientSize.Width < 2 || ClientSize.Height < 2)
            return;
        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        var shape = outline.Get(bounds, LogicalToDeviceUnits(cornerRadius));
        using var fill = CreateFill(Point.Empty);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.FillPath(fill, shape);
        using var border = new Pen(gradient ? Theme.HeroBorder : Theme.Border);
        e.Graphics.DrawPath(border, shape);
    }

    public Brush CreateFill(Point offset) => gradient && ClientSize.Width > 0 && ClientSize.Height > 0
        ? new LinearGradientBrush(new Rectangle(offset, ClientSize), Theme.HeroStart, Theme.HeroEnd, 12f)
        : new SolidBrush(field ? Theme.Field : Theme.Surface);

    protected override void Dispose(bool disposing)
    {
        if (disposing) outline.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class AppButton : Button
{
    private readonly bool primary;
    private static readonly HashSet<AppButton> animating = [];
    private static readonly System.Windows.Forms.Timer animationTimer = CreateAnimationTimer();
    private readonly RoundedPath outline = new();
    private long motionStart;
    private float hover, origin, destination;
    private bool pressed;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal AppTheme Theme { get; set; } = AppTheme.Light;

    public AppButton(string label, bool primary = false)
    {
        this.primary = primary;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Text = label;
        AutoSize = true;
        Padding = new Padding(12, 4, 12, 4);
        MinimumSize = new Size(58, 34);
        Margin = new Padding(0, 3, 8, 3);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Color.White;
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Animate(1); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Animate(0); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); pressed = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; base.OnMouseUp(e); Invalidate(); }
    protected override void OnMouseCaptureChanged(EventArgs e) { pressed = false; base.OnMouseCaptureChanged(e); Invalidate(); }

    private void Animate(float end)
    {
        origin = hover;
        destination = end;
        if (SystemInformation.IsMenuAnimationEnabled && hover != end)
        {
            motionStart = Stopwatch.GetTimestamp();
            animating.Add(this);
            animationTimer.Start();
        }
        else
        {
            animating.Remove(this);
            hover = end;
            Invalidate();
        }
    }

    private static System.Windows.Forms.Timer CreateAnimationTimer()
    {
        var timer = new System.Windows.Forms.Timer { Interval = 15 };
        timer.Tick += (_, _) =>
        {
            long now = Stopwatch.GetTimestamp();
            animating.RemoveWhere(button => button.Advance(now));
            if (animating.Count == 0) timer.Stop();
        };
        return timer;
    }

    private bool Advance(long now)
    {
        if (!Visible)
        {
            hover = destination;
            return true;
        }

        float time = (float)Math.Min(Stopwatch.GetElapsedTime(motionStart, now).TotalMilliseconds / 130, 1);
        hover = origin + (destination - origin) * (1 - (1 - time) * (1 - time));
        Invalidate();
        return time >= 1;
    }

    protected override void OnPaintBackground(PaintEventArgs pevent) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = Rectangle.Inflate(ClientRectangle, -1, -1);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        using var background = AppVisuals.Backdrop(this, Theme);
        e.Graphics.FillRectangle(background, e.ClipRectangle);
        var shape = outline.Get(bounds, bounds.Height / 2);
        var fill = primary
            ? Mix(Theme.AccentFill, Theme.AccentPressed, pressed ? 1 : hover * .76f)
            : Mix(Theme.Button, Theme.ButtonHover, pressed ? 1 : hover);
        using var brush = new SolidBrush(Enabled ? fill : Theme.Field);
        e.Graphics.FillPath(brush, shape);
        if (Focused && ShowFocusCues)
        {
            using var focus = new Pen(Theme.Accent, 1.7f);
            e.Graphics.DrawPath(focus, shape);
        }
        var textColor = Enabled ? (primary ? Color.White : Theme.Accent) : Theme.Muted;
        TextRenderer.DrawText(e.Graphics, Text, Font, bounds, textColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    private static Color Mix(Color from, Color to, float amount) => Color.FromArgb(
        (int)(from.R + (to.R - from.R) * amount), (int)(from.G + (to.G - from.G) * amount),
        (int)(from.B + (to.B - from.B) * amount));

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            animating.Remove(this);
            if (animating.Count == 0) animationTimer.Stop();
            outline.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal sealed class AppCheckBox : CheckBox
{
    private readonly bool toggle;
    private readonly RoundedPath outline = new();
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal AppTheme Theme { get; set; } = AppTheme.Light;

    public AppCheckBox(bool toggle = false)
    {
        this.toggle = toggle;
        AutoSize = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        if (toggle) Cursor = Cursors.Hand;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var text = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding);
        return new Size(text.Width + LogicalToDeviceUnits(toggle ? 57 : 26),
            Math.Max(text.Height + LogicalToDeviceUnits(4), LogicalToDeviceUnits(toggle ? 34 : 23)));
    }

    protected override void OnPaintBackground(PaintEventArgs pevent) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var background = AppVisuals.Backdrop(this, Theme);
        e.Graphics.FillRectangle(background, e.ClipRectangle);
        int size = LogicalToDeviceUnits(16);
        var indicator = new Rectangle(1, (Height - size) / 2, toggle ? LogicalToDeviceUnits(36) : size, size);
        var shape = outline.Get(indicator, toggle ? size / 2 : LogicalToDeviceUnits(4));
        using var fill = new SolidBrush(Checked ? Theme.AccentFill : toggle ? Theme.ButtonHover : Theme.Field);
        e.Graphics.FillPath(fill, shape);
        using var border = new Pen(Checked ? Theme.AccentFill : toggle ? Theme.HeroBorder : Theme.Muted);
        e.Graphics.DrawPath(border, shape);
        if (toggle)
        {
            int inset = LogicalToDeviceUnits(3);
            int knobSize = size - inset * 2;
            int left = Checked ? indicator.Right - inset - knobSize : indicator.Left + inset;
            e.Graphics.FillEllipse(Brushes.White, left, indicator.Top + inset, knobSize, knobSize);
        }
        else if (Checked)
        {
            using var tick = new Pen(Color.White, LogicalToDeviceUnits(2)) { LineJoin = LineJoin.Round };
            e.Graphics.TranslateTransform(indicator.Left, indicator.Top);
            e.Graphics.DrawLines(tick, [new PointF(size * .24f, size * .51f), new PointF(size * .43f, size * .7f),
                new PointF(size * .77f, size * .32f)]);
            e.Graphics.TranslateTransform(-indicator.Left, -indicator.Top);
        }
        int label = indicator.Right + LogicalToDeviceUnits(7);
        var textArea = new Rectangle(label, 0, Math.Max(0, Width - label), Height);
        TextRenderer.DrawText(e.Graphics, Text, Font, textArea, Enabled ? Theme.Ink : Theme.Muted,
            TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(indicator, 1, 2), Theme.Accent, Theme.Background);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) outline.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class AppComboBox : ComboBox
{
    private AppTheme theme = AppTheme.Light;
    private readonly RoundedPath outline = new();

    public AppComboBox()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        FlatStyle = FlatStyle.Flat;
        DropDownStyle = ComboBoxStyle.DropDownList;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal AppTheme Theme
    {
        set
        {
            theme = value;
            BackColor = value.Field;
            ForeColor = value.Ink;
        }
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        ItemHeight = Font.Height + LogicalToDeviceUnits(6);
    }

    protected override void OnSelectedIndexChanged(EventArgs e)
    {
        base.OnSelectedIndexChanged(e);
        Invalidate();
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        bool selected = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
        using var fill = new SolidBrush(selected ? theme.ButtonHover : theme.Field);
        e.Graphics.FillRectangle(fill, e.Bounds);
        if (e.Index >= 0 && e.Index < Items.Count) DrawLabel(e.Graphics, GetItemText(Items[e.Index]), e.Bounds);
        if ((e.State & DrawItemState.Focus) != 0) e.DrawFocusRectangle();
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var frame = Rectangle.Inflate(ClientRectangle, -1, -1);
        if (frame.Width < 1 || frame.Height < 1) return;
        using var backdrop = AppVisuals.Backdrop(this, theme);
        var shape = outline.Get(frame, LogicalToDeviceUnits(7));
        using var fill = new SolidBrush(theme.Field);
        using var border = new Pen(Focused && ShowFocusCues ? theme.Accent : theme.Border);
        using var arrow = new Pen(theme.Muted, 1.5f) { LineJoin = LineJoin.Round };
        e.Graphics.FillRectangle(backdrop, e.ClipRectangle);
        e.Graphics.FillPath(fill, shape);
        e.Graphics.DrawPath(border, shape);
        int center = frame.Right - LogicalToDeviceUnits(13);
        int middle = frame.Top + frame.Height / 2;
        int half = LogicalToDeviceUnits(4);
        int dip = LogicalToDeviceUnits(2);
        e.Graphics.DrawLines(arrow, [new Point(center - half, middle - dip), new Point(center, middle + dip),
            new Point(center + half, middle - dip)]);
        frame.Width -= LogicalToDeviceUnits(24);
        if (SelectedItem is { } item && frame.Width > 0) DrawLabel(e.Graphics, GetItemText(item), frame);
    }

    private void DrawLabel(Graphics graphics, string? text, Rectangle bounds) =>
        TextRenderer.DrawText(graphics, text ?? "", Font, Rectangle.Inflate(bounds, -LogicalToDeviceUnits(5), 0), theme.Ink,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

    protected override void Dispose(bool disposing)
    {
        if (disposing) outline.Dispose();
        base.Dispose(disposing);
    }
}
