using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal sealed class CalibrationForm : Form
{
    private readonly Bitmap image;
    private readonly CalibrationCanvas canvas;
    private readonly Label instructions = AppVisuals.Label("", muted: true);
    private readonly TextBox preview = new() { ReadOnly = true, Dock = DockStyle.Fill };
    private readonly AppButton save = new("保存标定", primary: true);
    private readonly AppButton read = new("预览识别结果");

    private readonly TextBox profileName = new() { Width = 175, MaxLength = 45 };
    public Setup? Result { get; private set; }
    public string ProfileName => profileName.Text.Trim();

    public CalibrationForm(Bitmap screenshot, Setup? previous, string defaultName, AppTheme? theme = null)
    {
        image = screenshot;
        profileName.Text = defaultName;
        profileName.TextChanged += (_, _) => UpdateControls();
        canvas = new CalibrationCanvas(image, previous) { Dock = DockStyle.Fill };
        Text = "截图标定";
        Font = new Font("Microsoft YaHei UI", 10);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(620, 430);

        var layout = new TableLayoutPanel
        {
            ColumnCount = 1, RowCount = 4, Padding = new Padding(12), Dock = DockStyle.Fill
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);

        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        AddTool(bar, "快捷键点击点", CalibrationTool.Space);
        AddTool(bar, "名字范围", CalibrationTool.Names);
        AddTool(bar, "头像中心", CalibrationTool.Avatar);
        AddTool(bar, "同一行的名字中心", CalibrationTool.Anchor);
        bar.Controls.Add(read);
        bar.Controls.Add(save);
        var cancel = new AppButton("取消") { DialogResult = DialogResult.Cancel };
        bar.Controls.Add(cancel);
        CancelButton = cancel;
        layout.Controls.Add(bar, 0, 0);
        layout.Controls.Add(canvas, 0, 1);
        var details = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        var nameLabel = AppVisuals.Label("方案名");
        nameLabel.Margin = new Padding(3, 7, 3, 3);
        details.Controls.Add(nameLabel);
        details.Controls.Add(profileName);
        instructions.Margin = new Padding(10, 7, 3, 3);
        details.Controls.Add(instructions);
        layout.Controls.Add(details, 0, 2);
        layout.Controls.Add(preview, 0, 3);

        canvas.Changed += (_, _) =>
        {
            preview.Clear();
            UpdateControls();
        };
        read.Click += async (_, _) => await ReadAsync();
        save.Click += (_, _) =>
        {
            Result = canvas.CreateSetup();
            if (Result is not null)
                DialogResult = DialogResult.OK;
        };
        UpdateControls();
        var palette = theme ?? AppTheme.Light;
        palette.Apply(this);
        HandleCreated += (_, _) => palette.ApplyFrame(this);
    }

    private void AddTool(FlowLayoutPanel bar, string name, CalibrationTool tool)
    {
        var button = new AppButton(name);
        button.Click += (_, _) =>
        {
            canvas.Tool = tool;
            canvas.Invalidate();
            UpdateControls();
        };
        bar.Controls.Add(button);
    }

    private void UpdateControls()
    {
        instructions.Text = canvas.Tool switch
        {
            CalibrationTool.Space => "在截图上点右下角「开战」，或选择快捷键要点击的其他位置。",
            CalibrationTool.Names => "拖出一个框，覆盖左侧所有玩家的完整名字。尽量避开头像和数字。",
            CalibrationTool.Avatar => "点任意一行玩家的头像中心。",
            _ => "点刚才那个头像所对应的名字中心。"
        };
        if (canvas.CreateSetup() is not null)
            instructions.Text += " 可以预览识别结果，或直接保存。";
        save.Enabled = canvas.CreateSetup() is not null && ProfileName.Length > 0;
        read.Enabled = canvas.Names is { Width: >= 16, Height: >= 16 };
    }

    private async Task ReadAsync()
    {
        if (canvas.Names is not { Width: >= 16, Height: >= 16 } area)
            return;
        read.Enabled = false;
        preview.Text = "正在识别…";
        try
        {
            using var cropped = image.Clone(area, PixelFormat.Format32bppRgb);
            var names = await PlayerOcr.ReadPreviewAsync(cropped);
            if (IsDisposed || canvas.Names != area)
                return;

            canvas.Preview = names;
            canvas.Invalidate();
            preview.Text = names.Count == 0 ? "预览没有读到文字。请重新框选名字范围。"
                : string.Join("  |  ", names.Select(name => name.Text));
        }
        catch (Exception ex) when (ex is ArgumentException or ExternalException or InvalidOperationException)
        {
            if (!IsDisposed)
                preview.Text = "预览失败：" + ex.Message;
        }
        finally
        {
            if (!IsDisposed)
                UpdateControls();
        }
    }
}

internal enum CalibrationTool { Space, Names, Avatar, Anchor }

internal sealed class CalibrationCanvas : Control
{
    private readonly Bitmap screenshot;
    private Bitmap? scaledScreenshot;
    private Point? spacePoint;
    private Point? avatarPoint;
    private Point? nameAnchor;
    private Point? dragStart;
    private Rectangle? dragArea;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal CalibrationTool Tool { get; set; }
    public Rectangle? Names { get; private set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal IReadOnlyList<RecognizedName>? Preview { get; set; }
    public event EventHandler? Changed;

    public CalibrationCanvas(Bitmap image, Setup? previous)
    {
        screenshot = image;
        BackColor = Color.FromArgb(27, 31, 36);
        Cursor = Cursors.Cross;
        DoubleBuffered = true;
        ResizeRedraw = true;
        if (previous is { Valid: true } && image.Size == new Size(previous.Width, previous.Height))
        {
            spacePoint = previous.SpacePoint;
            Names = previous.NamesArea;
            int center = Math.Clamp(Names.Value.Y + Names.Value.Height / 2,
                Math.Max(0, -previous.AvatarOffset), Math.Min(image.Height - 1, image.Height - 1 - previous.AvatarOffset));
            nameAnchor = new Point(Names.Value.X + Names.Value.Width / 2, center);
            avatarPoint = new Point(previous.AvatarX, center + previous.AvatarOffset);
        }
    }

    public Setup? CreateSetup()
    {
        if (spacePoint is not { } space || Names is not { Width: >= 16, Height: >= 16 } names ||
            avatarPoint is not { } avatar || nameAnchor is not { } anchor)
            return null;

        return new Setup(screenshot.Width, screenshot.Height, space.X, space.Y, names.X, names.Y,
            names.Width, names.Height, avatar.X, avatar.Y - anchor.Y);
    }

    private Rectangle ImageArea()
    {
        double scale = Math.Min(ClientSize.Width / (double)screenshot.Width,
            ClientSize.Height / (double)screenshot.Height);
        int width = (int)(screenshot.Width * scale);
        int height = (int)(screenshot.Height * scale);
        return new Rectangle((ClientSize.Width - width) / 2, (ClientSize.Height - height) / 2, width, height);
    }

    private Point ImagePoint(Point point, Rectangle area) => new(
        Math.Clamp((int)((point.X - area.X) * (long)screenshot.Width / area.Width), 0, screenshot.Width - 1),
        Math.Clamp((int)((point.Y - area.Y) * (long)screenshot.Height / area.Height), 0, screenshot.Height - 1));

    private PointF DisplayPoint(Point point, Rectangle area) => new(
        area.X + point.X * (float)area.Width / screenshot.Width,
        area.Y + point.Y * (float)area.Height / screenshot.Height);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var area = ImageArea();
        if (area.Width <= 0 || area.Height <= 0)
            return;

        if (scaledScreenshot?.Size != area.Size)
        {
            scaledScreenshot?.Dispose();
            scaledScreenshot = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppPArgb);
            using var graphics = Graphics.FromImage(scaledScreenshot);
            graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.DrawImage(screenshot, new Rectangle(Point.Empty, area.Size));
        }

        e.Graphics.DrawImageUnscaled(scaledScreenshot, area.Location);
        using var green = new Pen(Color.SpringGreen, 2);
        using var cyan = new Pen(Color.Cyan, 2);
        using var yellow = new Pen(Color.Gold, 2);
        using var violet = new Pen(Color.Magenta, 2);
        if (spacePoint is { } space)
            DrawMarker(e.Graphics, DisplayPoint(space, area), green);
        if ((dragArea ?? Names) is { } names)
            DrawBounds(e.Graphics, names, area, cyan);
        if (avatarPoint is { } avatar)
            DrawMarker(e.Graphics, DisplayPoint(avatar, area), yellow);
        if (nameAnchor is { } anchor)
            DrawMarker(e.Graphics, DisplayPoint(anchor, area), violet);
        if (Preview is not null && Names is { } nameArea)
        {
            using var recognized = new Pen(Color.Orange, 1);
            foreach (var line in Preview)
            {
                var box = line.Bounds;
                box.Offset(nameArea.Location);
                DrawBounds(e.Graphics, box, area, recognized);
            }
        }
    }

    private void DrawBounds(Graphics graphics, Rectangle bounds, Rectangle imageArea, Pen pen)
    {
        var topLeft = DisplayPoint(bounds.Location, imageArea);
        var bottomRight = DisplayPoint(new Point(bounds.Right, bounds.Bottom), imageArea);
        graphics.DrawRectangle(pen, topLeft.X, topLeft.Y, bottomRight.X - topLeft.X, bottomRight.Y - topLeft.Y);
    }

    private static void DrawMarker(Graphics graphics, PointF point, Pen pen)
    {
        graphics.DrawEllipse(pen, point.X - 8, point.Y - 8, 16, 16);
        graphics.DrawLine(pen, point.X - 4, point.Y, point.X + 4, point.Y);
        graphics.DrawLine(pen, point.X, point.Y - 4, point.X, point.Y + 4);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var area = ImageArea();
        if (e.Button != MouseButtons.Left || !area.Contains(e.Location))
            return;

        var point = ImagePoint(e.Location, area);
        switch (Tool)
        {
            case CalibrationTool.Space:
                spacePoint = point;
                Tool = CalibrationTool.Names;
                break;
            case CalibrationTool.Names:
                dragStart = point;
                Capture = true;
                return;
            case CalibrationTool.Avatar:
                avatarPoint = point;
                Tool = CalibrationTool.Anchor;
                break;
            case CalibrationTool.Anchor:
                if (Names?.Contains(point) != true)
                    return;
                nameAnchor = point;
                break;
        }

        Invalidate();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragStart is { } start && ImageArea() is { Width: > 0, Height: > 0 } area)
        {
            var nextArea = DragBounds(start, ImagePoint(e.Location, area));
            if (dragArea == nextArea)
                return;

            var bounds = nextArea;
            if ((dragArea ?? Names) is { } previous)
                bounds = Rectangle.Union(previous, bounds);
            dragArea = nextArea;
            var topLeft = DisplayPoint(bounds.Location, area);
            var bottomRight = DisplayPoint(new Point(bounds.Right, bounds.Bottom), area);
            var dirty = Rectangle.Ceiling(RectangleF.FromLTRB(topLeft.X, topLeft.Y, bottomRight.X, bottomRight.Y));
            Invalidate(Rectangle.Inflate(dirty, 3, 3));
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || dragStart is not { } start)
            return;
        var area = ImageArea();
        if (area.Width > 0 && area.Height > 0)
        {
            var chosen = DragBounds(start, ImagePoint(e.Location, area));
            if (chosen.Width >= 16 && chosen.Height >= 16)
            {
                Names = chosen;
                if (nameAnchor is { } anchor && !chosen.Contains(anchor))
                    nameAnchor = null;
                Preview = null;
                Tool = CalibrationTool.Avatar;
            }
        }

        dragStart = null;
        dragArea = null;
        Capture = false;
        Invalidate();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static Rectangle DragBounds(Point start, Point end) => Rectangle.FromLTRB(
        Math.Min(start.X, end.X), Math.Min(start.Y, end.Y), Math.Max(start.X, end.X) + 1, Math.Max(start.Y, end.Y) + 1);

    protected override void Dispose(bool disposing)
    {
        if (disposing) scaledScreenshot?.Dispose();
        base.Dispose(disposing);
    }
}




