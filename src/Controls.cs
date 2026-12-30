using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Globalization;
using System.IO;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

enum ButtonGlyph
{
    None,
    Settings,
    Queue,
    Guide,
    Clean,
    TestPage,
    CancelJobs,
    DefaultCheck,
    SpoolerCycle,
    Refresh,
    DownloadApp,
    CloseCircle,
    Wrench,
    Moon,
    Sun
}

class PrinterInfo
{
    public string Name;
    public string PortName;
    public string DriverName;
    public string StatusText;
    public bool IsOffline;
    public bool IsDefault;
    public bool IsIncompleteDriver;
    public int? JobCount;
    public int WmiStatusCode;
    public int WmiStateCode;
    public uint SpoolStatusCode;
    public bool? UsbActive;

    public override string ToString()
    {
        return Name;
    }
}

class UsbPrinterDevice
{
    public string Name;
    public string DeviceId;
    public string Status;
}

class LatestReleaseInfo
{
    public string VersionText;
    public string UpdateUrl;
    public string UpdateSha256;
}

class ModernButton : Button
{
    public bool IsPrimary;
    public bool IsDanger;
    public bool IsTab;
    public Color NormalFill;
    public Color HoverFill;
    public Color PressFill;
    public Color BorderColor;
    public int CornerRadius = 8;
    public ButtonGlyph Glyph = ButtonGlyph.None;
    public bool SuppressHoverSpotlight;

    private bool _hovered;
    private bool _pressed;
    private Point _mousePos = new Point(-200, -200);
    private long _lastSpotlightUpdate;
    private Timer _glyphTransitionTimer;
    private long _glyphTransitionStartedAt;
    private bool _glyphTransitionActive;
    private ButtonGlyph _transitionFromGlyph;

    private const int GlyphTransitionDurationMs = 400;

    public ModernButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        ApplyTheme();
    }

    public void ApplyPrimaryStyle()
    {
        IsPrimary = true;
        IsDanger = false;
        ApplyTheme();
    }

    public void ApplyNormalStyle()
    {
        IsPrimary = false;
        IsDanger = false;
        ApplyTheme();
    }

    public void ApplySoftDangerStyle()
    {
        IsPrimary = false;
        IsDanger = true;
        ApplyTheme();
    }

    public void ApplyTheme()
    {
        ThemePalette palette = ThemeManager.Palette;
        if (IsPrimary)
        {
            NormalFill = palette.Primary;
            HoverFill = palette.PrimaryHover;
            PressFill = palette.PrimaryHover;
            BorderColor = palette.Primary;
            ForeColor = palette.PrimaryText;
        }
        else if (IsDanger)
        {
            NormalFill = palette.DangerButtonFill;
            HoverFill = palette.DangerHover;
            PressFill = palette.DangerHover;
            BorderColor = palette.DangerButtonFill;
            ForeColor = palette.DangerText;
        }
        else
        {
            NormalFill = palette.Button;
            HoverFill = palette.ButtonHover;
            PressFill = palette.ButtonPressed;
            BorderColor = palette.ButtonBorder;
            ForeColor = IsTab ? palette.TabText : palette.Text;
        }
        Invalidate();
    }

    public void TransitionGlyphTo(ButtonGlyph glyph)
    {
        if (Glyph == glyph) return;

        _transitionFromGlyph = Glyph;
        Glyph = glyph;
        _glyphTransitionStartedAt = Stopwatch.GetTimestamp();
        _glyphTransitionActive = true;
        if (_glyphTransitionTimer == null)
        {
            _glyphTransitionTimer = new Timer { Interval = 15 };
            _glyphTransitionTimer.Tick += (s, e) =>
            {
                long elapsed = (Stopwatch.GetTimestamp() - _glyphTransitionStartedAt) * 1000L / Stopwatch.Frequency;
                if (elapsed >= GlyphTransitionDurationMs)
                {
                    _glyphTransitionActive = false;
                    _glyphTransitionTimer.Stop();
                }
                Invalidate();
            };
        }
        _glyphTransitionTimer.Start();
        Invalidate();
    }

    public void SetGlyphImmediately(ButtonGlyph glyph)
    {
        if (_glyphTransitionTimer != null) _glyphTransitionTimer.Stop();
        _glyphTransitionActive = false;
        Glyph = glyph;
        Invalidate();
    }

    private void UpdateSpotlight(Point location)
    {
        _mousePos = location;
        long now = Stopwatch.GetTimestamp();
        if (_lastSpotlightUpdate == 0 || now - _lastSpotlightUpdate >= Stopwatch.Frequency / 60)
        {
            _lastSpotlightUpdate = now;
            Invalidate();
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hovered = true;
        UpdateSpotlight(PointToClient(Cursor.Position));
        base.OnMouseEnter(e);
    }

    protected override void OnMouseMove(MouseEventArgs mevent)
    {
        if (_hovered) UpdateSpotlight(mevent.Location);
        base.OnMouseMove(mevent);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hovered = false;
        _pressed = false;
        _mousePos = new Point(-200, -200);
        _lastSpotlightUpdate = 0;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        if (mevent.Button == MouseButtons.Left)
        {
            _pressed = true;
            UpdateSpotlight(mevent.Location);
        }
        base.OnMouseDown(mevent);
    }

    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(mevent);
    }

    private void DrawSparkle(Graphics g, Pen pen, float cx, float cy, float r)
    {
        PointF[] pts = new PointF[]
        {
            new PointF(cx, cy - r),
            new PointF(cx + r * 0.32f, cy - r * 0.32f),
            new PointF(cx + r, cy),
            new PointF(cx + r * 0.32f, cy + r * 0.32f),
            new PointF(cx, cy + r),
            new PointF(cx - r * 0.32f, cy + r * 0.32f),
            new PointF(cx - r, cy),
            new PointF(cx - r * 0.32f, cy - r * 0.32f)
        };
        g.DrawPolygon(pen, pts);
    }

    private void DrawGlyph(Graphics g, ButtonGlyph glyph, Color c, Rectangle r)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (Pen pen = new Pen(c, 1.45f))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;

            float cx = r.X + r.Width / 2f;
            float cy = r.Y + r.Height / 2f;

            switch (glyph)
            {
                case ButtonGlyph.Wrench:
                    g.DrawArc(pen, cx, cy - 7f, 7f, 7f, 180f, 270f);
                    g.DrawLine(pen, cx + 1f, cy - 1f, cx - 6f, cy + 6f);
                    break;
                case ButtonGlyph.Settings:
                {
                    float outerR = 6.2f;
                    float innerR = 4.4f;
                    List<PointF> gearPts = new List<PointF>();
                    int teeth = 8;
                    for (int i = 0; i < teeth * 2; i++)
                    {
                        double ang = i * Math.PI / teeth;
                        float rad = (i % 2 == 0) ? outerR : innerR;
                        gearPts.Add(new PointF(cx + (float)(Math.Cos(ang) * rad), cy + (float)(Math.Sin(ang) * rad)));
                    }
                    g.DrawPolygon(pen, gearPts.ToArray());
                    g.DrawEllipse(pen, cx - 2.0f, cy - 2.0f, 4.0f, 4.0f);
                    break;
                }
                case ButtonGlyph.Queue:
                {
                    g.DrawRectangle(pen, r.X + 4, r.Y + 2, 8, 3);
                    g.DrawRectangle(pen, r.X + 2, r.Y + 5, 12, 6);
                    g.DrawRectangle(pen, r.X + 4, r.Y + 11, 8, 3);
                    break;
                }
                case ButtonGlyph.Guide:
                {
                    DrawSparkle(g, pen, cx, cy, 6.2f);
                    break;
                }
                case ButtonGlyph.Clean:
                {
                    g.DrawLine(pen, r.X + 2.5f, r.Bottom - 2.5f, r.X + 10.5f, r.Y + 5.5f);
                    DrawSparkle(g, pen, r.Right - 3.5f, r.Y + 3.5f, 2.8f);
                    break;
                }
                case ButtonGlyph.TestPage:
                {
                    g.DrawRectangle(pen, r.X + 3, r.Y + 2, 10, 12);
                    g.DrawLine(pen, r.X + 5.5f, r.Y + 5.5f, r.Right - 5.5f, r.Y + 5.5f);
                    g.DrawLine(pen, r.X + 5.5f, r.Y + 8.5f, r.Right - 5.5f, r.Y + 8.5f);
                    g.DrawLine(pen, r.X + 5.5f, r.Y + 11.2f, r.X + 10.0f, r.Y + 11.2f);
                    break;
                }
                case ButtonGlyph.CancelJobs:
                case ButtonGlyph.CloseCircle:
                {
                    g.DrawEllipse(pen, r.X + 2, r.Y + 2, 12, 12);
                    g.DrawLine(pen, r.X + 5.5f, r.Y + 5.5f, r.Right - 5.5f, r.Bottom - 5.5f);
                    g.DrawLine(pen, r.Right - 5.5f, r.Y + 5.5f, r.X + 5.5f, r.Bottom - 5.5f);
                    break;
                }
                case ButtonGlyph.DefaultCheck:
                {
                    g.DrawEllipse(pen, r.X + 2, r.Y + 2, 12, 12);
                    g.DrawLines(pen, new PointF[]
                    {
                        new PointF(r.X + 5.0f, r.Y + 8.2f),
                        new PointF(r.X + 7.4f, r.Y + 10.6f),
                        new PointF(r.X + 11.6f, r.Y + 5.8f)
                    });
                    break;
                }
                case ButtonGlyph.SpoolerCycle:
                {
                    g.DrawArc(pen, r.X + 2.5f, r.Y + 2.5f, 11, 11, 200, 140);
                    g.DrawLine(pen, r.X + 12.2f, r.Y + 4.8f, r.X + 13.8f, r.Y + 5.3f);
                    g.DrawLine(pen, r.X + 13.3f, r.Y + 3.2f, r.X + 13.8f, r.Y + 5.3f);

                    g.DrawArc(pen, r.X + 2.5f, r.Y + 2.5f, 11, 11, 20, 140);
                    g.DrawLine(pen, r.X + 3.8f, r.Y + 11.2f, r.X + 2.2f, r.Y + 10.7f);
                    g.DrawLine(pen, r.X + 2.7f, r.Y + 12.8f, r.X + 2.2f, r.Y + 10.7f);
                    break;
                }
                case ButtonGlyph.Refresh:
                {
                    g.DrawArc(pen, r.X + 2.5f, r.Y + 2.5f, 11, 11, 35, 290);
                    g.DrawLines(pen, new PointF[]
                    {
                        new PointF(r.X + 11.2f, r.Y + 2.5f),
                        new PointF(r.X + 13.6f, r.Y + 3.5f),
                        new PointF(r.X + 12.4f, r.Y + 5.9f)
                    });
                    break;
                }
                case ButtonGlyph.DownloadApp:
                {
                    g.DrawLine(pen, cx, r.Y + 2.5f, cx, r.Y + 10.2f);
                    g.DrawLines(pen, new PointF[]
                    {
                        new PointF(cx - 3.0f, r.Y + 7.4f),
                        new PointF(cx, r.Y + 10.4f),
                        new PointF(cx + 3.0f, r.Y + 7.4f)
                    });
                    g.DrawLine(pen, r.X + 3.0f, r.Y + 13.2f, r.Right - 3.0f, r.Y + 13.2f);
                    break;
                }
                case ButtonGlyph.Moon:
                {
                    using (GraphicsPath moon = new GraphicsPath())
                    {
                        moon.AddBezier(cx + 2f, cy - 6f, cx - 7f, cy - 4f, cx - 7f, cy + 4f, cx + 2f, cy + 6f);
                        moon.AddBezier(cx + 2f, cy + 6f, cx - 1f, cy + 3f, cx - 1f, cy - 3f, cx + 2f, cy - 6f);
                        g.DrawPath(pen, moon);
                    }
                    break;
                }
                case ButtonGlyph.Sun:
                {
                    g.DrawEllipse(pen, cx - 3f, cy - 3f, 6f, 6f);
                    for (int i = 0; i < 8; i++)
                    {
                        double angle = i * Math.PI / 4;
                        float inner = 5f, outer = 7.5f;
                        g.DrawLine(pen,
                            cx + (float)Math.Cos(angle) * inner,
                            cy + (float)Math.Sin(angle) * inner,
                            cx + (float)Math.Cos(angle) * outer,
                            cy + (float)Math.Sin(angle) * outer);
                    }
                    break;
                }
            }
        }
    }

    private void DrawAnimatedGlyph(Graphics g, Color color, Rectangle bounds)
    {
        long elapsed = (Stopwatch.GetTimestamp() - _glyphTransitionStartedAt) * 1000L / Stopwatch.Frequency;
        float progress = Math.Min(1f, Math.Max(0f, elapsed / (float)GlyphTransitionDurationMs));
        float eased = progress * progress * (3f - 2f * progress);
        bool incomingSun = Glyph == ButtonGlyph.Sun;
        float incomingStartRotation = incomingSun ? -45f : -35f;
        float outgoingRotation = incomingSun ? 25f : -25f;

        DrawTransformedGlyph(g, _transitionFromGlyph, color, bounds,
            1f - eased, outgoingRotation * eased, 1f - eased * 0.18f);
        DrawTransformedGlyph(g, Glyph, color, bounds,
            eased, incomingStartRotation * (1f - eased), 0.78f + eased * 0.22f);
    }

    private void DrawTransformedGlyph(Graphics g, ButtonGlyph glyph, Color color, Rectangle bounds,
        float opacity, float rotation, float scale)
    {
        if (opacity <= 0f) return;
        int alpha = Math.Min(255, Math.Max(0, (int)Math.Round(color.A * opacity)));
        float centerX = bounds.X + bounds.Width / 2f;
        float centerY = bounds.Y + bounds.Height / 2f;
        GraphicsState state = g.Save();
        try
        {
            g.TranslateTransform(centerX, centerY);
            g.RotateTransform(rotation);
            g.ScaleTransform(scale, scale);
            g.TranslateTransform(-centerX, -centerY);
            DrawGlyph(g, glyph, Color.FromArgb(alpha, color), bounds);
        }
        finally
        {
            g.Restore(state);
        }
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        Graphics g = pevent.Graphics;
        ThemePalette palette = ThemeManager.Palette;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent != null ? Parent.BackColor : palette.Window);

        int offsetY = (_hovered && Enabled && !_pressed && !IsDanger) ? -1 : 0;
        Rectangle rect = offsetY == 0
            ? new Rectangle(0, 1, Width - 1, Height - 2)
            : new Rectangle(0, 0, Width - 1, Height - 2);

        Color fill = !Enabled
            ? palette.DisabledFill
            : (_pressed ? PressFill : (_hovered ? HoverFill : NormalFill));
        Color border = !Enabled
            ? palette.DisabledBorder
            : BorderColor;
        Color text = !Enabled ? palette.DisabledText : ForeColor;

        using (GraphicsPath path = Program.CreateRoundedPath(rect, CornerRadius))
        using (SolidBrush brush = new SolidBrush(fill))
        using (Pen pen = new Pen(border, 1f))
        {
            g.FillPath(brush, path);
            if (_hovered && Enabled && !SuppressHoverSpotlight)
            {
                Color spotlight = IsPrimary
                    ? Color.FromArgb(_pressed ? 52 : 36, palette.PrimaryText)
                    : IsDanger
                        ? Color.FromArgb(_pressed ? 52 : 34, palette.DangerIndicator)
                        : Color.FromArgb(_pressed ? 42 : 26, palette.Spotlight);
                SpotlightRenderer.DrawFill(g, path, rect, _mousePos, spotlight);
            }
            if (!IsDanger) g.DrawPath(pen, path);
            if (_hovered && Enabled && !IsDanger && !SuppressHoverSpotlight)
            {
                Color borderSpotlight = IsPrimary
                    ? Color.FromArgb(175, palette.PrimaryText)
                    : IsDanger
                        ? Color.FromArgb(185, palette.DangerIndicator)
                        : Color.FromArgb(165, palette.Spotlight);
                SpotlightRenderer.DrawBorder(g, path, rect, _mousePos, borderSpotlight, CornerRadius);
            }
        }

        Rectangle textRect = new Rectangle(0, rect.Y, Width, rect.Height);
        if (Glyph != ButtonGlyph.None && (Width >= 150 || string.IsNullOrEmpty(Text)))
        {
            Rectangle glyphRect;
            if (Width >= 150)
            {
                glyphRect = new Rectangle(12, rect.Y + (rect.Height - 16) / 2, 16, 16);
                textRect = new Rectangle(28, rect.Y, Width - 34, rect.Height);
            }
            else
            {
                glyphRect = new Rectangle((Width - 16) / 2, rect.Y + (rect.Height - 16) / 2, 16, 16);
            }
            if (_glyphTransitionActive && (Glyph == ButtonGlyph.Sun || Glyph == ButtonGlyph.Moon))
                DrawAnimatedGlyph(g, text, glyphRect);
            else
                DrawGlyph(g, Glyph, text, glyphRect);
        }

        TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        if (Text.StartsWith("\u200F")) flags |= TextFormatFlags.RightToLeft;
        TextRenderer.DrawText(g, Text, Font, textRect, text, flags);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _glyphTransitionTimer != null)
        {
            _glyphTransitionTimer.Stop();
            _glyphTransitionTimer.Dispose();
            _glyphTransitionTimer = null;
        }
        base.Dispose(disposing);
    }
}

class ThemeTransitionOverlay : Control
{
    private const int DurationMs = 400;
    private readonly Bitmap _source;
    private readonly Point _origin;
    private readonly Timer _timer;
    private long _startedAt;
    private Region _clipRegion;

    public event EventHandler Completed;
    public event Action<Exception> Failed;

    public ThemeTransitionOverlay(Bitmap source, Point origin)
    {
        _source = source;
        _origin = origin;
        TabStop = false;
        Margin = Padding.Empty;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        _timer = new Timer { Interval = 15 };
        _timer.Tick += (s, e) =>
        {
            long elapsed = (Stopwatch.GetTimestamp() - _startedAt) * 1000L / Stopwatch.Frequency;
            if (elapsed >= DurationMs)
            {
                _timer.Stop();
                EventHandler completed = Completed;
                if (completed != null) completed(this, EventArgs.Empty);
            }
            else
            {
                try
                {
                    UpdateClip();
                    Invalidate();
                }
                catch (ArgumentException ex) { RaiseFailure(ex); }
                catch (ExternalException ex) { RaiseFailure(ex); }
                catch (InvalidOperationException ex) { RaiseFailure(ex); }
                catch (OutOfMemoryException ex) { RaiseFailure(ex); }
            }
        };
    }

    public void Start()
    {
        _startedAt = Stopwatch.GetTimestamp();
        UpdateClip();
        _timer.Start();
        Invalidate();
    }

    private void UpdateClip()
    {
        Rectangle bounds = ClientRectangle;
        if (bounds.Width <= 0 || bounds.Height <= 0) return;

        double elapsed = (Stopwatch.GetTimestamp() - _startedAt) * 1000d / Stopwatch.Frequency;
        double progress = Math.Min(1d, Math.Max(0d, elapsed / DurationMs));
        double eased = progress < 0.5d
            ? 2d * progress * progress
            : 1d - Math.Pow(-2d * progress + 2d, 2d) / 2d;
        double farX = Math.Max(_origin.X, bounds.Width - _origin.X);
        double farY = Math.Max(_origin.Y, bounds.Height - _origin.Y);
        float radius = (float)(Math.Sqrt(farX * farX + farY * farY) + 1d) * (float)eased;

        Region clip = new Region(bounds);
        bool assigned = false;
        try
        {
            using (GraphicsPath reveal = new GraphicsPath())
            {
                reveal.AddEllipse(_origin.X - radius, _origin.Y - radius, radius * 2f, radius * 2f);
                clip.Exclude(reveal);
            }
            Region previous = _clipRegion;
            Region = clip;
            _clipRegion = clip;
            assigned = true;
            if (previous != null) previous.Dispose();
        }
        finally
        {
            if (!assigned) clip.Dispose();
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Rectangle bounds = ClientRectangle;
        if (bounds.Width <= 0 || bounds.Height <= 0) return;

        try { e.Graphics.DrawImageUnscaled(_source, 0, 0); }
        catch (ArgumentException ex)
        {
            RaiseFailure(ex);
        }
        catch (ExternalException ex)
        {
            RaiseFailure(ex);
        }
        catch (InvalidOperationException ex)
        {
            RaiseFailure(ex);
        }
        catch (OutOfMemoryException ex)
        {
            RaiseFailure(ex);
        }
    }

    private void RaiseFailure(Exception exception)
    {
        _timer.Stop();
        Action<Exception> failed = Failed;
        if (failed != null) failed(exception);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0084)
        {
            m.Result = new IntPtr(-1);
            return;
        }
        base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Stop();
            _timer.Dispose();
            _source.Dispose();
            if (_clipRegion != null)
            {
                _clipRegion.Dispose();
                _clipRegion = null;
            }
        }
        base.Dispose(disposing);
    }
}

static class SpotlightRenderer
{
    public static void DrawFill(Graphics graphics, GraphicsPath clipPath, Rectangle bounds, Point location, Color color)
    {
        int radius = Math.Max(bounds.Width, bounds.Height) / 2 + 18;
        Rectangle glowBounds = new Rectangle(location.X - radius, location.Y - radius, radius * 2, radius * 2);
        GraphicsState state = graphics.Save();
        try
        {
            graphics.SetClip(clipPath, CombineMode.Intersect);
            using (GraphicsPath glowPath = new GraphicsPath())
            {
                glowPath.AddEllipse(glowBounds);
                using (PathGradientBrush brush = new PathGradientBrush(glowPath))
                {
                    brush.CenterColor = color;
                    brush.SurroundColors = new[] { Color.FromArgb(0, color) };
                    graphics.FillPath(brush, glowPath);
                }
            }
        }
        finally
        {
            graphics.Restore(state);
        }
    }

    public static void DrawBorder(Graphics graphics, GraphicsPath clipPath, Rectangle bounds, Point location, Color color, int cornerRadius)
    {
        Rectangle innerBounds = Rectangle.Inflate(bounds, -2, -2);
        if (innerBounds.Width <= 0 || innerBounds.Height <= 0) return;

        int radius = Math.Max(bounds.Width, bounds.Height) / 2 + 18;
        Rectangle glowBounds = new Rectangle(location.X - radius, location.Y - radius, radius * 2, radius * 2);
        GraphicsState state = graphics.Save();
        try
        {
            graphics.SetClip(clipPath, CombineMode.Intersect);
            using (GraphicsPath innerPath = Program.CreateRoundedPath(innerBounds, Math.Max(1, cornerRadius - 2)))
            {
                graphics.SetClip(innerPath, CombineMode.Exclude);
                using (GraphicsPath glowPath = new GraphicsPath())
                {
                    glowPath.AddEllipse(glowBounds);
                    using (PathGradientBrush brush = new PathGradientBrush(glowPath))
                    {
                        brush.CenterColor = color;
                        brush.SurroundColors = new[] { Color.FromArgb(0, color) };
                        graphics.FillPath(brush, glowPath);
                    }
                }
            }
        }
        finally
        {
            graphics.Restore(state);
        }
    }
}

// ListBox that reports every scroll, so a custom scrollbar can follow it.
class PrinterList : ListBox
{
    public event EventHandler Scrolled;
    private int _hoveredIndex = -1;
    private int _lastReportedTopIndex;

    public PrinterList()
    {
        DoubleBuffered = true;
        _lastReportedTopIndex = TopIndex;
    }

    public int HoveredIndex { get { return _hoveredIndex; } }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int index = IndexFromPoint(e.Location);
        bool hoveredItemChanged = index != _hoveredIndex;
        if (hoveredItemChanged)
        {
            InvalidateHoveredItem(_hoveredIndex);
            _hoveredIndex = index;
            InvalidateHoveredItem(_hoveredIndex);
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        InvalidateHoveredItem(_hoveredIndex);
        _hoveredIndex = -1;
    }

    private void InvalidateHoveredItem(int index)
    {
        if (index >= 0 && index < Items.Count)
            Invalidate(GetItemRectangle(index));
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        // WM_KEYDOWN, WM_VSCROLL, WM_MOUSEWHEEL, WM_MOUSEMOVE (drag-scrolling)
        if (Scrolled == null) return;

        bool scrollMessage = m.Msg == 0x0100 || m.Msg == 0x0115 || m.Msg == 0x020A;
        if (scrollMessage)
        {
            _lastReportedTopIndex = TopIndex;
            Scrolled(this, EventArgs.Empty);
            return;
        }

        if (m.Msg == 0x0200)
        {
            int topIndex = TopIndex;
            if (topIndex != _lastReportedTopIndex)
            {
                _lastReportedTopIndex = topIndex;
                Scrolled(this, EventArgs.Empty);
            }
        }
    }
}

// Thin rounded scrollbar in the application colours.
class SlimScrollBar : Control
{
    private readonly ListBox _list;
    private bool _hover, _dragging;
    private int _grabOffset;

    public SlimScrollBar(ListBox list)
    {
        _list = list;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = ThemeManager.Palette.Surface;
        Cursor = Cursors.Hand;
    }

    private int VisibleRows { get { return Math.Max(1, _list.ClientSize.Height / _list.ItemHeight); } }
    private int MaxTop { get { return Math.Max(0, _list.Items.Count - VisibleRows); } }

    private Rectangle Thumb()
    {
        int height = Math.Max(Width * 3, Height * VisibleRows / Math.Max(1, _list.Items.Count));
        height = Math.Min(height, Height);
        int top = MaxTop == 0 ? 0 : (Height - height) * Math.Min(_list.TopIndex, MaxTop) / MaxTop;
        return new Rectangle(0, top, Width, height);
    }

    private void ScrollToThumb(int thumbTop)
    {
        int free = Height - Thumb().Height;
        if (free <= 0) return;
        int top = (int)Math.Round((double)Math.Max(0, Math.Min(free, thumbTop)) * MaxTop / free);
        if (top != _list.TopIndex) _list.TopIndex = top;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        ThemePalette palette = ThemeManager.Palette;
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath track = Program.CreateRoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), Width / 2))
        using (SolidBrush brush = new SolidBrush(palette.ScrollTrack))
            g.FillPath(brush, track);

        Rectangle thumb = Thumb();
        thumb.Width -= 1;
        thumb.Height -= 1;
        Color color = _dragging ? palette.Primary
            : _hover ? palette.ScrollThumbHover : palette.ScrollThumb;
        using (GraphicsPath path = Program.CreateRoundedPath(thumb, Width / 2))
        using (SolidBrush brush = new SolidBrush(color))
            g.FillPath(brush, path);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Rectangle thumb = Thumb();
        _dragging = true;
        // Clicking the track centres the thumb on the pointer.
        _grabOffset = thumb.Contains(e.Location) ? e.Y - thumb.Y : thumb.Height / 2;
        ScrollToThumb(e.Y - _grabOffset);
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging) ScrollToThumb(e.Y - _grabOffset);
    }

    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _dragging = false; Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
}

class DeviceForm : Form
{
    public event EventHandler DeviceChanged;
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == 0x0219 && DeviceChanged != null) DeviceChanged(this, EventArgs.Empty);
    }
}

