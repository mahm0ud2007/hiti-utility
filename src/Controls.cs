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
    Wrench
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
    public Color NormalFill;
    public Color HoverFill;
    public Color PressFill;
    public Color BorderColor;
    public int CornerRadius = 8;
    public ButtonGlyph Glyph = ButtonGlyph.None;

    private bool _hovered;
    private bool _pressed;
    private Point _mousePos = new Point(-200, -200);

    public ModernButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;

        NormalFill = Color.FromArgb(255, 255, 255);
        HoverFill = Color.FromArgb(241, 245, 249);
        PressFill = Color.FromArgb(226, 232, 240);
        BorderColor = Color.FromArgb(30, 41, 59);
        ForeColor = Color.FromArgb(15, 23, 42);
    }

    public void ApplyPrimaryStyle()
    {
        IsPrimary = true;
        IsDanger = false;
        NormalFill = Color.FromArgb(15, 23, 42);
        HoverFill = Color.FromArgb(30, 41, 59);
        PressFill = Color.FromArgb(13, 148, 136);
        BorderColor = Color.FromArgb(15, 23, 42);
        ForeColor = Color.White;
        Invalidate();
    }

    public void ApplyNormalStyle()
    {
        IsPrimary = false;
        IsDanger = false;
        NormalFill = Color.White;
        HoverFill = Color.FromArgb(241, 245, 249);
        PressFill = Color.FromArgb(226, 232, 240);
        BorderColor = Color.FromArgb(30, 41, 59);
        ForeColor = Color.FromArgb(15, 23, 42);
        Invalidate();
    }

    public void ApplySoftDangerStyle()
    {
        IsPrimary = false;
        IsDanger = true;
        NormalFill = Color.FromArgb(255, 255, 255);
        HoverFill = Color.FromArgb(254, 226, 226);
        PressFill = Color.FromArgb(254, 202, 202);
        BorderColor = Color.FromArgb(185, 28, 28);
        ForeColor = Color.FromArgb(153, 27, 27);
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hovered = true;
        _mousePos = PointToClient(Cursor.Position);
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseMove(MouseEventArgs mevent)
    {
        _mousePos = mevent.Location;
        if (_hovered) Invalidate();
        base.OnMouseMove(mevent);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hovered = false;
        _pressed = false;
        _mousePos = new Point(-200, -200);
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        if (mevent.Button == MouseButtons.Left)
        {
            _pressed = true;
            _mousePos = mevent.Location;
            Invalidate();
        }
        base.OnMouseDown(mevent);
    }

    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        _pressed = false;
        _mousePos = mevent.Location;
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

    private void DrawGlyph(Graphics g, Color c, Rectangle r)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (Pen pen = new Pen(c, 1.45f))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;

            float cx = r.X + r.Width / 2f;
            float cy = r.Y + r.Height / 2f;

            switch (Glyph)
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
            }
        }
    }

    private void DrawMouseSpotlight(Graphics g, GraphicsPath clipPath)
    {
        if (!_hovered || !Enabled) return;

        int radius = Math.Max(Width, Height) / 2 + 18;
        Rectangle glowBounds = new Rectangle(_mousePos.X - radius, _mousePos.Y - radius, radius * 2, radius * 2);

        Color centerColor = IsPrimary
            ? Color.FromArgb(_pressed ? 95 : 68, 45, 212, 191)
            : (IsDanger
                ? Color.FromArgb(_pressed ? 85 : 58, 239, 68, 68)
                : Color.FromArgb(_pressed ? 90 : 62, 15, 118, 110));

        GraphicsState state = g.Save();
        try
        {
            g.SetClip(clipPath, CombineMode.Intersect);
            using (GraphicsPath glowPath = new GraphicsPath())
            {
                glowPath.AddEllipse(glowBounds);
                using (PathGradientBrush pgb = new PathGradientBrush(glowPath))
                {
                    pgb.CenterColor = centerColor;
                    pgb.SurroundColors = new Color[] { Color.FromArgb(0, centerColor) };
                    g.FillPath(pgb, glowPath);
                }
            }
        }
        finally
        {
            g.Restore(state);
        }
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        Graphics g = pevent.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent != null ? Parent.BackColor : Color.FromArgb(238, 242, 246));

        int offsetY = (_hovered && Enabled && !_pressed) ? -1 : 0;
        Rectangle rect = offsetY == 0
            ? new Rectangle(0, 1, Width - 1, Height - 2)
            : new Rectangle(0, 0, Width - 1, Height - 2);

        Color fill = !Enabled
            ? Color.FromArgb(226, 232, 240)
            : (_pressed ? PressFill : (_hovered ? HoverFill : NormalFill));
        Color border = !Enabled
            ? Color.FromArgb(203, 213, 225)
            : (_hovered && !IsPrimary ? (IsDanger ? Color.FromArgb(153, 27, 27) : Color.FromArgb(13, 148, 136)) : BorderColor);
        Color text = !Enabled ? Color.FromArgb(148, 163, 184) : ForeColor;

        if (_hovered && Enabled)
        {
            Rectangle shadowRect = new Rectangle(rect.X, rect.Y + 2, rect.Width, rect.Height);
            using (GraphicsPath shadowPath = Program.CreateRoundedPath(shadowRect, CornerRadius))
            using (SolidBrush shadowBrush = new SolidBrush(Color.FromArgb(24, 15, 23, 42)))
                g.FillPath(shadowBrush, shadowPath);
        }

        using (GraphicsPath path = Program.CreateRoundedPath(rect, CornerRadius))
        using (SolidBrush brush = new SolidBrush(fill))
        using (Pen pen = new Pen(border, IsPrimary ? 1.5f : (_hovered ? 1.5f : 1.25f)))
        {
            g.FillPath(brush, path);
            DrawMouseSpotlight(g, path);
            g.DrawPath(pen, path);

            if (IsPrimary && Enabled)
            {
                using (SolidBrush accent = new SolidBrush(Color.FromArgb(45, 212, 191)))
                    g.FillRectangle(accent, rect.X + 8, rect.Y + 1, rect.Width - 16, 3);
            }
        }

        Rectangle textRect = new Rectangle(0, rect.Y, Width, rect.Height);
        if (Glyph != ButtonGlyph.None && (Width >= 150 || string.IsNullOrEmpty(Text)))
        {
            if (Width >= 150)
            {
                Rectangle glyphRect = new Rectangle(12, rect.Y + (rect.Height - 16) / 2, 16, 16);
                DrawGlyph(g, text, glyphRect);
                textRect = new Rectangle(28, rect.Y, Width - 34, rect.Height);
            }
            else
            {
                Rectangle glyphRect = new Rectangle((Width - 16) / 2, rect.Y + (rect.Height - 16) / 2, 16, 16);
                DrawGlyph(g, text, glyphRect);
            }
        }

        TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        if (Text.StartsWith("\u200F")) flags |= TextFormatFlags.RightToLeft;
        TextRenderer.DrawText(g, Text, Font, textRect, text, flags);
    }
}

// ListBox that reports every scroll, so a custom scrollbar can follow it.
class PrinterList : ListBox
{
    public event EventHandler Scrolled;

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        // WM_KEYDOWN, WM_VSCROLL, WM_MOUSEWHEEL, WM_MOUSEMOVE (drag-scrolling)
        if ((m.Msg == 0x0100 || m.Msg == 0x0115 || m.Msg == 0x020A || m.Msg == 0x0200) && Scrolled != null)
            Scrolled(this, EventArgs.Empty);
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
        BackColor = Color.White;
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
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath track = Program.CreateRoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), Width / 2))
        using (SolidBrush brush = new SolidBrush(Color.FromArgb(238, 242, 246)))
            g.FillPath(brush, track);

        Rectangle thumb = Thumb();
        thumb.Width -= 1;
        thumb.Height -= 1;
        Color color = _dragging ? Color.FromArgb(13, 148, 136)
            : _hover ? Color.FromArgb(71, 85, 105) : Color.FromArgb(148, 163, 184);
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

