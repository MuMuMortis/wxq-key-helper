using System.ComponentModel;
using System.Runtime.InteropServices;

internal sealed class AppTheme
{
    public static readonly AppTheme Light = new(false);
    public static readonly AppTheme Dark = new(true);

    public bool IsDark { get; }
    public string Name => IsDark ? "月之暗面" : "月之亮面";
    public Color Background { get; }
    public Color Surface { get; }
    public Color Border { get; }
    public Color Field { get; }
    public Color Ink { get; }
    public Color Muted { get; }
    public Color Accent { get; }
    public Color AccentFill { get; }
    public Color AccentPressed { get; }
    public Color Button { get; }
    public Color ButtonHover { get; }
    public Color HeroStart { get; }
    public Color HeroEnd { get; }
    public Color HeroBorder { get; }

    private AppTheme(bool dark)
    {
        IsDark = dark;
        Background = Pick(0xF5F5F7, 0x111217);
        Surface = Pick(0xFFFFFF, 0x1C1E26);
        Border = Pick(0xE6E6EB, 0x333743);
        Field = Pick(0xF2F3F7, 0x262934);
        Ink = Pick(0x1D1D1F, 0xF4F5FA);
        Muted = Pick(0x50545D, 0xB2B8C8);
        Accent = Pick(0x0067D3, 0xA4CAFF);
        AccentFill = Pick(0x0067D3, 0x2268C9);
        AccentPressed = Pick(0x004DA7, 0x1952A8);
        Button = Pick(0xEEF4FC, 0x2A384F);
        ButtonHover = Pick(0xD2E5FC, 0x354C6B);
        HeroStart = Pick(0xFFFFFF, 0x222433);
        HeroEnd = Pick(0xD9EAFF, 0x172D46);
        HeroBorder = Pick(0xD7E4F6, 0x35445D);

        Color Pick(int light, int night) => Color.FromArgb(unchecked((int)0xff000000) | (dark ? night : light));
    }

    public void Apply(Form window)
    {
        window.BackColor = Background;
        window.ForeColor = Ink;
        ApplyControls(window, Background);
        if (window.IsHandleCreated) ApplyFrame(window);
        window.Invalidate(invalidateChildren: true);
    }

    private void ApplyControls(Control parent, Color backdrop)
    {
        foreach (Control child in parent.Controls)
        {
            Color childBackdrop = backdrop;
            switch (child)
            {
                case AppSurface surface:
                    surface.Theme = this;
                    childBackdrop = surface.InteriorColor;
                    break;
                case AppButton button:
                    button.Theme = this;
                    button.BackColor = Surface;
                    break;
                case AppCheckBox check:
                    check.Theme = this;
                    check.BackColor = Surface;
                    break;
                case AppComboBox combo: combo.Theme = this; break;
                case AppLabel label:
                    label.Theme = this;
                    label.BackColor = backdrop;
                    label.ForeColor = label.Muted ? Muted : Ink;
                    break;
                case Label label: label.ForeColor = Ink; break;
                case Panel panel: panel.BackColor = backdrop; break;
                case TextBox text:
                    text.BackColor = Field;
                    text.ForeColor = Ink;
                    break;
            }
            if (child.HasChildren)
                ApplyControls(child, childBackdrop);
        }
    }

    public void ApplyFrame(Form window)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return;

        const int immersiveDarkMode = 20, captionColor = 35, textColor = 36;
        int dark = IsDark ? 1 : 0;
        int caption = IsDark ? ColorTranslator.ToWin32(Surface) : -1;
        int text = IsDark ? ColorTranslator.ToWin32(Ink) : -1;
        DwmSetWindowAttribute(window.Handle, immersiveDarkMode, ref dark, sizeof(int));
        DwmSetWindowAttribute(window.Handle, captionColor, ref caption, sizeof(int));
        DwmSetWindowAttribute(window.Handle, textColor, ref text, sizeof(int));
    }

    public void ApplyTrayMenu(ContextMenuStrip menu)
    {
        menu.BackColor = Surface;
        menu.ForeColor = Ink;
        menu.Renderer = new ToolStripProfessionalRenderer(new TrayColors(this)) { RoundedEdges = false };
        foreach (ToolStripItem item in menu.Items) item.ForeColor = Ink;
    }

    private sealed class TrayColors(AppTheme theme) : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => theme.Surface;
        public override Color MenuBorder => theme.Border;
        public override Color MenuItemBorder => theme.ButtonHover;
        public override Color MenuItemSelected => theme.ButtonHover;
        public override Color SeparatorDark => theme.Border;
        public override Color SeparatorLight => theme.Border;
        public override Color CheckBackground => theme.Button;
        public override Color CheckSelectedBackground => theme.ButtonHover;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
}

internal sealed class AppLabel : Label
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool Muted { get; init; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal AppTheme Theme { get; set; } = AppTheme.Light;

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (BackColor != Color.Transparent)
        {
            base.OnPaintBackground(e);
            return;
        }

        using var backdrop = AppVisuals.Backdrop(this, Theme);
        e.Graphics.FillRectangle(backdrop, e.ClipRectangle);
    }
}
