internal sealed class ShortcutPicker : Form
{
    private readonly Keys otherKey;
    private readonly Label feedback = AppVisuals.Label("按一个键。按 Esc 取消。", muted: true);

    public Keys Result { get; private set; }

    public ShortcutPicker(string action, Keys currentKey, Keys otherKey, AppTheme? theme = null)
    {
        this.otherKey = otherKey;
        Text = "更改快捷键";
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        Font = new Font("Microsoft YaHei UI", 10);
        ClientSize = new Size(410, 178);

        var layout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            Padding = new Padding(22), BackColor = Color.Transparent
        };
        var heading = AppVisuals.Label(action, 18, true);
        heading.Margin = new Padding(0, 0, 0, 6);
        var current = AppVisuals.Label($"当前按键  {NameOf(currentKey)}", muted: true);
        current.Margin = new Padding(0, 0, 0, 4);
        feedback.Margin = new Padding(0, 0, 0, 10);
        var cancel = new AppButton("取消") { DialogResult = DialogResult.Cancel };
        CancelButton = cancel;
        layout.Controls.AddRange([heading, current, feedback, cancel]);
        Controls.Add(layout);
        var palette = theme ?? AppTheme.Light;
        palette.Apply(this);
        HandleCreated += (_, _) => palette.ApplyFrame(this);
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        if (keyData == (Keys.Alt | Keys.F4))
            return base.ProcessCmdKey(ref message, keyData);
        CaptureKey(keyData);
        return true;
    }

    internal void CaptureKey(Keys keyData)
    {
        if (keyData == Keys.Escape)
            DialogResult = DialogResult.Cancel;
        else if (!IsAllowed(keyData))
            feedback.Text = "请选择单个按键。F8 用于截图标定。";
        else if (keyData == otherKey)
            feedback.Text = $"{NameOf(keyData)} 已被另一项快捷操作使用。";
        else
        {
            Result = keyData;
            DialogResult = DialogResult.OK;
        }
    }

    public static bool IsAllowed(Keys key) => key is >= Keys.A and <= Keys.Z or
        >= Keys.D0 and <= Keys.D9 or >= Keys.NumPad0 and <= Keys.Divide or
        >= Keys.F1 and < Keys.F8 or > Keys.F8 and <= Keys.F24 or
        Keys.Space or Keys.Return or Keys.Back or Keys.Insert or Keys.Delete or
        >= Keys.Prior and <= Keys.Down or
        Keys.OemSemicolon or Keys.Oemplus or Keys.Oemcomma or Keys.OemMinus or Keys.OemPeriod or
        Keys.OemQuestion or Keys.Oemtilde or Keys.OemOpenBrackets or Keys.OemPipe or
        Keys.OemCloseBrackets or Keys.OemQuotes or Keys.OemBackslash;

    public static string NameOf(Keys key) => key switch
    {
        Keys.Space => "空格", Keys.Return => "Enter", Keys.Back => "Backspace",
        Keys.Prior => "Page Up", Keys.Next => "Page Down",
        Keys.Left => "←", Keys.Right => "→", Keys.Up => "↑", Keys.Down => "↓",
        >= Keys.D0 and <= Keys.D9 => ((int)(key - Keys.D0)).ToString(),
        >= Keys.NumPad0 and <= Keys.NumPad9 => $"小键盘 {(int)(key - Keys.NumPad0)}",
        Keys.Multiply => "小键盘 *", Keys.Add => "小键盘 +", Keys.Separator => "小键盘分隔键",
        Keys.Subtract => "小键盘 -", Keys.Decimal => "小键盘 .", Keys.Divide => "小键盘 /",
        Keys.OemSemicolon => ";", Keys.Oemplus => "=", Keys.Oemcomma => ",", Keys.OemMinus => "-",
        Keys.OemPeriod => ".", Keys.OemQuestion => "/", Keys.Oemtilde => "`",
        Keys.OemOpenBrackets => "[", Keys.OemCloseBrackets => "]", Keys.OemPipe or Keys.OemBackslash => "\\",
        Keys.OemQuotes => "'", _ => key.ToString()
    };
}
