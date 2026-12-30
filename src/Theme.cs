using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

enum AppTheme
{
    Light,
    Dark
}

sealed class ThemePalette
{
    public Color Window;
    public Color Surface;
    public Color Border;
    public Color Button;
    public Color ButtonBorder;
    public Color ButtonHover;
    public Color ButtonPressed;
    public Color Text;
    public Color Title;
    public Color Muted;
    public Color TabText;
    public Color Spotlight;
    public Color DisabledFill;
    public Color DisabledBorder;
    public Color DisabledText;
    public Color Primary;
    public Color PrimaryHover;
    public Color PrimaryText;
    public Color DangerFill;
    public Color OfflineFill;
    public Color DangerBorder;
    public Color DangerButtonBorder;
    public Color DangerHover;
    public Color DangerText;
    public Color DangerIndicator;
    public Color WarningFill;
    public Color WarningText;
    public Color WarningIndicator;
    public Color SuccessFill;
    public Color SuccessText;
    public Color SuccessIndicator;
    public Color Selection;
    public Color ScrollTrack;
    public Color ScrollThumb;
    public Color ScrollThumbHover;
}

static class ThemeManager
{
    private static readonly ThemePalette Light = new ThemePalette
    {
        Window = ColorTranslator.FromHtml("#EEF1F5"),
        Surface = ColorTranslator.FromHtml("#FFFFFF"),
        Border = ColorTranslator.FromHtml("#CBD5E1"),
        Button = ColorTranslator.FromHtml("#FFFFFF"),
        ButtonBorder = ColorTranslator.FromHtml("#CBD5E1"),
        ButtonHover = ColorTranslator.FromHtml("#F8FAFC"),
        ButtonPressed = ColorTranslator.FromHtml("#E2E8F0"),
        Text = ColorTranslator.FromHtml("#0F172A"),
        Title = ColorTranslator.FromHtml("#0F172A"),
        Muted = ColorTranslator.FromHtml("#475569"),
        TabText = ColorTranslator.FromHtml("#334155"),
        Spotlight = ColorTranslator.FromHtml("#2563EB"),
        DisabledFill = ColorTranslator.FromHtml("#E2E8F0"),
        DisabledBorder = ColorTranslator.FromHtml("#E2E8F0"),
        DisabledText = ColorTranslator.FromHtml("#94A3B8"),
        Primary = ColorTranslator.FromHtml("#2563EB"),
        PrimaryHover = ColorTranslator.FromHtml("#1D4ED8"),
        PrimaryText = Color.White,
        DangerFill = ColorTranslator.FromHtml("#FEF2F2"),
        OfflineFill = ColorTranslator.FromHtml("#FEE2E2"),
        DangerBorder = ColorTranslator.FromHtml("#FCA5A5"),
        DangerButtonBorder = ColorTranslator.FromHtml("#991B1B"),
        DangerHover = ColorTranslator.FromHtml("#FEE2E2"),
        DangerText = ColorTranslator.FromHtml("#B91C1C"),
        DangerIndicator = ColorTranslator.FromHtml("#DC2626"),
        WarningFill = ColorTranslator.FromHtml("#FFFBEB"),
        WarningText = ColorTranslator.FromHtml("#92400E"),
        WarningIndicator = ColorTranslator.FromHtml("#D97706"),
        SuccessFill = ColorTranslator.FromHtml("#ECFDF5"),
        SuccessText = ColorTranslator.FromHtml("#065F46"),
        SuccessIndicator = ColorTranslator.FromHtml("#059669"),
        Selection = ColorTranslator.FromHtml("#DBEAFE"),
        ScrollTrack = ColorTranslator.FromHtml("#F3F4F6"),
        ScrollThumb = ColorTranslator.FromHtml("#9CA3AF"),
        ScrollThumbHover = ColorTranslator.FromHtml("#6B7280")
    };

    private static readonly ThemePalette Dark = new ThemePalette
    {
        Window = ColorTranslator.FromHtml("#181A1F"),
        Surface = ColorTranslator.FromHtml("#20232A"),
        Border = ColorTranslator.FromHtml("#2E333D"),
        Button = ColorTranslator.FromHtml("#262A33"),
        ButtonBorder = ColorTranslator.FromHtml("#374151"),
        ButtonHover = ColorTranslator.FromHtml("#303540"),
        ButtonPressed = ColorTranslator.FromHtml("#383E4A"),
        Text = ColorTranslator.FromHtml("#E5E7EB"),
        Title = ColorTranslator.FromHtml("#F3F4F6"),
        Muted = ColorTranslator.FromHtml("#9CA3AF"),
        TabText = ColorTranslator.FromHtml("#E5E7EB"),
        Spotlight = ColorTranslator.FromHtml("#60A5FA"),
        DisabledFill = ColorTranslator.FromHtml("#1E2128"),
        DisabledBorder = ColorTranslator.FromHtml("#2A2E37"),
        DisabledText = ColorTranslator.FromHtml("#6B7280"),
        Primary = ColorTranslator.FromHtml("#3B82F6"),
        PrimaryHover = ColorTranslator.FromHtml("#2563EB"),
        PrimaryText = Color.White,
        DangerFill = ColorTranslator.FromHtml("#3A1D22"),
        OfflineFill = ColorTranslator.FromHtml("#451A1A"),
        DangerBorder = ColorTranslator.FromHtml("#7F1D1D"),
        DangerButtonBorder = ColorTranslator.FromHtml("#7F1D1D"),
        DangerHover = ColorTranslator.FromHtml("#4A2229"),
        DangerText = ColorTranslator.FromHtml("#FCA5A5"),
        DangerIndicator = ColorTranslator.FromHtml("#F87171"),
        WarningFill = ColorTranslator.FromHtml("#382D1C"),
        WarningText = ColorTranslator.FromHtml("#FCD34D"),
        WarningIndicator = ColorTranslator.FromHtml("#FBBF24"),
        SuccessFill = ColorTranslator.FromHtml("#1C332B"),
        SuccessText = ColorTranslator.FromHtml("#86EFAC"),
        SuccessIndicator = ColorTranslator.FromHtml("#4ADE80"),
        Selection = ColorTranslator.FromHtml("#28384E"),
        ScrollTrack = ColorTranslator.FromHtml("#1E2128"),
        ScrollThumb = ColorTranslator.FromHtml("#4B5563"),
        ScrollThumbHover = ColorTranslator.FromHtml("#9CA3AF")
    };

    public static AppTheme Current { get; set; }
    public static ThemePalette Palette { get { return Current == AppTheme.Dark ? Dark : Light; } }

    public static void ApplyForm(Form form)
    {
        ThemePalette palette = Palette;
        form.BackColor = palette.Window;
        form.ForeColor = palette.Text;
        ApplyControls(form);
    }

    public static void ApplyControls(Control parent)
    {
        ThemePalette palette = Palette;
        foreach (Control control in parent.Controls)
            ApplyControl(control, palette);
    }

    private static void ApplyControl(Control control, ThemePalette palette)
    {
        ModernButton button = control as ModernButton;
        if (button != null)
        {
            button.ApplyTheme();
        }
        else if (control is ThemeSurfacePanel)
        {
            control.BackColor = palette.Surface;
            control.ForeColor = palette.Text;
        }
        else if (control is PrinterList || control is SlimScrollBar)
        {
            control.BackColor = palette.Surface;
            control.ForeColor = palette.Text;
        }
        else if (control is Label)
        {
            control.ForeColor = palette.Text;
        }
        else if (control is Panel || control is TableLayoutPanel)
        {
            control.BackColor = palette.Window;
            control.ForeColor = palette.Text;
        }
        else
        {
            control.ForeColor = palette.Text;
        }

        foreach (Control child in control.Controls)
            ApplyControl(child, palette);
    }
}

class ThemeSurfacePanel : Panel
{
    public bool BottomBorderOnly;
    public bool Elevated;

    public ThemeSurfacePanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Width <= 0 || Height <= 0) return;

        if (Elevated && ThemeManager.Current == AppTheme.Light && Height >= 4)
        {
            Rectangle shadowBounds = new Rectangle(1, Height - 4, Math.Max(1, Width - 2), 3);
            using (LinearGradientBrush shadow = new LinearGradientBrush(shadowBounds,
                Color.FromArgb(0, 15, 23, 42), Color.FromArgb(18, 15, 23, 42), LinearGradientMode.Vertical))
                e.Graphics.FillRectangle(shadow, shadowBounds);
        }

        using (Pen pen = new Pen(ThemeManager.Palette.Border))
        {
            if (BottomBorderOnly)
                e.Graphics.DrawLine(pen, 0, Height - 1, Width, Height - 1);
            else
            {
                using (GraphicsPath path = Program.CreateRoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), 8))
                    e.Graphics.DrawPath(pen, path);
            }
        }
    }
}

class ThemeTableLayoutPanel : TableLayoutPanel
{
    public bool DrawBorder;
    public Color BorderColor;

    public ThemeTableLayoutPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!DrawBorder || Width <= 0 || Height <= 0) return;
        Color color = BorderColor.IsEmpty ? ThemeManager.Palette.Border : BorderColor;
        using (Pen pen = new Pen(color))
            e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }
}

partial class Program
{
    static AppTheme LoadThemePreference()
    {
        try
        {
            return string.Equals(File.ReadAllText(DataFile("theme.txt")).Trim(), "dark",
                StringComparison.OrdinalIgnoreCase) ? AppTheme.Dark : AppTheme.Light;
        }
        catch (FileNotFoundException) { return AppTheme.Light; }
        catch (DirectoryNotFoundException) { return AppTheme.Light; }
        catch (Exception ex)
        {
            Log("Could not load theme preference: " + ex.Message);
            return AppTheme.Light;
        }
    }

    static void SaveThemePreference(AppTheme theme)
    {
        try
        {
            string path = DataFile("theme.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, theme == AppTheme.Dark ? "dark" : "light");
        }
        catch (Exception ex) { Log("Could not save theme preference: " + ex.Message); }
    }
}
