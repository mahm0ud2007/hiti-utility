using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

partial class Program
{
    sealed partial class MainForm
    {
        void DrawPrinter(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var item = (PrinterInfo)_list.Items[e.Index];
            ThemePalette palette = ThemeManager.Palette;
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            Color fg = item.IsIncompleteDriver ? palette.WarningText : item.IsOffline ? palette.DangerText : palette.SuccessText;
            Color fill = item.IsIncompleteDriver ? palette.WarningFill : item.IsOffline ? palette.OfflineFill : palette.SuccessFill;
            Graphics g = e.Graphics;
            GraphicsState state = g.Save();
            try
            {
                g.SetClip(e.Bounds, CombineMode.Intersect);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillRectangle(PrinterBrush(selected ? palette.Selection : palette.Surface), e.Bounds);
                if (e.Index == _list.HoveredIndex)
                {
                    Rectangle highlight = Rectangle.Inflate(e.Bounds, -S(3), -S(3));
                    g.FillRectangle(PrinterBrush(Color.FromArgb(20, palette.Spotlight)), highlight);
                }
                Color indicator = item.IsIncompleteDriver ? palette.WarningIndicator : item.IsOffline ? palette.DangerIndicator : palette.SuccessIndicator;
                // Ribbon level overrides the healthy green: yellow when low, red when finished.
                bool empty = !item.IsOffline && !item.IsIncompleteDriver && item.RibbonRemaining == 0;
                bool low = !empty && !item.IsOffline && !item.IsIncompleteDriver && item.RibbonRemaining <= LowRibbon;
                if (empty) { indicator = palette.DangerIndicator; fill = palette.DangerFill; fg = palette.DangerText; }
                if (low) { indicator = palette.WarningIndicator; fill = palette.WarningFill; fg = palette.WarningText; }
                int badgeWidth = empty || low ? S(140) : S(84);
                g.FillEllipse(PrinterBrush(indicator), e.Bounds.X + S(10), e.Bounds.Y + S(15), S(10), S(10));
                var badge = new Rectangle(e.Bounds.Right - badgeWidth - S(12), e.Bounds.Y + S(9), badgeWidth, S(22));
                using (GraphicsPath path = CreateRoundedPath(badge, S(11)))
                    g.FillPath(PrinterBrush(fill), path);
                if (item.IsOffline && ThemeManager.Current == AppTheme.Light)
                {
                    using (GraphicsPath path = CreateRoundedPath(badge, S(11)))
                        g.DrawPath(PrinterPen(palette.DangerBorder), path);
                }
                const TextFormatFlags middle = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
                string status = item.IsIncompleteDriver ? T("Incomplete", "ناقص") : item.IsOffline ? T("Offline", "غير متصلة") : T("Online", "متصلة");
                if (empty) status = T("Ribbon finished", "الريبون خلص");
                if (low) status = T("Ribbon low: ", "قرب يخلص: ") + item.RibbonRemaining;
                TextFormatFlags statusFlags = middle | TextFormatFlags.HorizontalCenter;
                if (Ar) statusFlags |= TextFormatFlags.RightToLeft;
                TextRenderer.DrawText(g, status, _badge, badge, fg, statusFlags);
                TextRenderer.DrawText(g, item.ToString(), _bold, new Rectangle(e.Bounds.X + S(28), e.Bounds.Y, e.Bounds.Width - badgeWidth - S(50), e.Bounds.Height), palette.Text, middle | TextFormatFlags.EndEllipsis);
            }
            finally
            {
                g.Restore(state);
            }
        }

        SolidBrush PrinterBrush(Color color)
        {
            SolidBrush brush;
            if (!_printerBrushes.TryGetValue(color, out brush))
            {
                brush = new SolidBrush(color);
                _printerBrushes.Add(color, brush);
            }
            return brush;
        }

        Pen PrinterPen(Color color)
        {
            Pen pen;
            if (!_printerPens.TryGetValue(color, out pen))
            {
                pen = new Pen(color, 1f);
                _printerPens.Add(color, pen);
            }
            return pen;
        }

        void DisposePrinterDrawingResources()
        {
            foreach (SolidBrush brush in _printerBrushes.Values) brush.Dispose();
            foreach (Pen pen in _printerPens.Values) pen.Dispose();
            _printerBrushes.Clear();
            _printerPens.Clear();
        }

        // ---------- language and refresh ----------

        void ApplyLanguage()
        {
            foreach (KeyValuePair<ModernButton, string[]> item in _names)
            {
                item.Key.Text = T(item.Value[0], item.Value[1]);
                item.Key.Invalidate();
            }
            _lang.Text = Ar ? "English" : "عربي";
            _title.Text = T("Select Your HiTi Printer", "اختر طابعة HiTi");
            _groupPrint.Text = T("Printing", "الطباعة");
            _groupCare.Text = T("Maintenance", "الصيانة");
            _groupInstall.Text = T("Installation", "التثبيت");
            _groupSupport.Text = T("Support", "الدعم");
            // TableLayoutPanel mirrors its columns in right-to-left mode.
            _root.RightToLeft = Ar ? RightToLeft.Yes : RightToLeft.No;
            _list.RightToLeft = RightToLeft.No;
            ShowPage(_setupPage.Visible && Visible);
        }

        void ApplyTheme()
        {
            DisposePrinterDrawingResources();
            ThemePalette palette = ThemeManager.Palette;
            ThemeManager.ApplyControls(this);
            BackColor = palette.Window;
            _root.BackColor = palette.Window;
            _header.BackColor = palette.Surface;
            _headerTitle.ForeColor = palette.Title;
            _headerSubtitle.ForeColor = palette.Muted;
            _title.ForeColor = palette.Title;
            _info.ForeColor = palette.Muted;
            _status.ForeColor = palette.Muted;
            _groupPrint.ForeColor = palette.Muted;
            _groupCare.ForeColor = palette.Muted;
            _groupInstall.ForeColor = palette.Muted;
            _groupSupport.ForeColor = palette.Muted;
            _titleRow.BackColor = palette.Window;
            _listCard.BackColor = palette.Surface;
            _listClip.BackColor = palette.Surface;
            _list.BackColor = palette.Surface;
            _list.ForeColor = palette.Text;
            _scroll.BackColor = palette.Surface;

            PrinterInfo selected = Selected;
            bool broken = selected == null || selected.IsOffline || selected.IsIncompleteDriver || _driverMissing;
            bool warning = !broken && (HasUnknownDiagnostic(selected) ||
                (selected.JobCount.HasValue && selected.JobCount.Value > 0));
            bool empty = !broken && selected != null && selected.RibbonRemaining == 0;
            if (!broken && selected != null && selected.RibbonRemaining <= LowRibbon) warning = true;
            _diagRow.BackColor = broken || empty ? palette.DangerFill : warning ? palette.WarningFill : palette.SuccessFill;
            _diagRow.BorderColor = broken ? palette.DangerBorder : Color.Empty;
            _diag.ForeColor = broken || empty ? palette.DangerText : warning ? palette.WarningText : palette.SuccessText;
            StyleFixButton();

            foreach (ModernButton button in _names.Keys) button.ApplyTheme();
            foreach (ModernButton button in new[] { _themeButton, _lang, _fix }) button.ApplyTheme();

            bool dark = ThemeManager.Current == AppTheme.Dark;
            _themeButton.Glyph = dark ? ButtonGlyph.Sun : ButtonGlyph.Moon;
            _themeButton.AccessibleName = dark
                ? T("Switch to Light Mode", "التبديل إلى الوضع الفاتح")
                : T("Switch to Dark Mode", "التبديل إلى الوضع الداكن");
            _themeTip.SetToolTip(_themeButton, _themeButton.AccessibleName);
            _scroll.Invalidate();
            _list.Invalidate();
            _root.Invalidate(true);
        }

        void ToggleTheme()
        {
            if (_themeTransition != null) return;

            AppTheme nextTheme = ThemeManager.Current == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark;
            Bitmap source = CanAnimateThemeTransition() ? CaptureThemeFrame() : null;
            ThemeManager.Current = nextTheme;
            SaveThemePreference(ThemeManager.Current);
            ApplyTheme();
            ApplyTitleBarTheme(this, nextTheme);

            if (source != null)
            {
                _themeButton.TransitionGlyphTo(nextTheme == AppTheme.Dark ? ButtonGlyph.Sun : ButtonGlyph.Moon);
                StartThemeTransition(source);
                return;
            }

            _themeButton.SetGlyphImmediately(nextTheme == AppTheme.Dark ? ButtonGlyph.Sun : ButtonGlyph.Moon);
        }

        bool CanAnimateThemeTransition()
        {
            return IsHandleCreated && !IsDisposed && ClientSize.Width > 0 && ClientSize.Height > 0 &&
                !SystemInformation.TerminalServerSession;
        }

        Bitmap CaptureThemeFrame()
        {
            Bitmap image = null;
            try
            {
                image = new Bitmap(ClientSize.Width, ClientSize.Height, PixelFormat.Format32bppArgb);
                DrawToBitmap(image, new Rectangle(Point.Empty, ClientSize));
                return image;
            }
            catch (ArgumentException ex)
            {
                if (image != null) image.Dispose();
                Log("Theme transition capture was unavailable: " + ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                if (image != null) image.Dispose();
                Log("Theme transition capture was unavailable: " + ex.Message);
            }
            catch (NotSupportedException ex)
            {
                if (image != null) image.Dispose();
                Log("Theme transition capture was unavailable: " + ex.Message);
            }
            catch (Win32Exception ex)
            {
                if (image != null) image.Dispose();
                Log("Theme transition capture was unavailable: " + ex.Message);
            }
            catch (ExternalException ex)
            {
                if (image != null) image.Dispose();
                Log("Theme transition capture was unavailable: " + ex.Message);
            }
            catch (OutOfMemoryException ex)
            {
                if (image != null) image.Dispose();
                Log("Theme transition capture was unavailable: " + ex.Message);
            }
            return null;
        }

        void StartThemeTransition(Bitmap source)
        {
            ThemeTransitionOverlay transition = null;
            try
            {
                Point overlayScreenOrigin = PointToScreen(Point.Empty);
                Point buttonScreenOrigin = _themeButton.PointToScreen(
                    new Point(_themeButton.Width / 2, _themeButton.Height / 2));
                Point origin = PointToClient(buttonScreenOrigin);
                transition = new ThemeTransitionOverlay(source, origin);
                transition.SetBounds(overlayScreenOrigin.X, overlayScreenOrigin.Y, ClientSize.Width, ClientSize.Height);
                transition.Completed += (s, e) => FinishThemeTransition((ThemeTransitionOverlay)s);
                transition.Failed += ex =>
                {
                    Log("Theme transition rendering failed: " + ex.Message);
                    FinishThemeTransition(transition);
                };
                _themeTransition = transition;
                transition.Owner = this;
                IntPtr transitionHandle = transition.Handle;
                if (transitionHandle == IntPtr.Zero)
                    throw new InvalidOperationException("The theme transition overlay window could not be created.");
                transition.Start();
                transition.Show();
                transition.BringToFront();
            }
            catch (ArgumentException ex)
            {
                if (transition != null) FinishThemeTransition(transition, false);
                else source.Dispose();
                _themeTransition = null;
                _themeButton.SetGlyphImmediately(ThemeManager.Current == AppTheme.Dark ? ButtonGlyph.Sun : ButtonGlyph.Moon);
                Log("Theme transition could not start: " + ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                if (transition != null) FinishThemeTransition(transition, false);
                else source.Dispose();
                _themeTransition = null;
                _themeButton.SetGlyphImmediately(ThemeManager.Current == AppTheme.Dark ? ButtonGlyph.Sun : ButtonGlyph.Moon);
                Log("Theme transition could not start: " + ex.Message);
            }
            catch (ExternalException ex)
            {
                if (transition != null) FinishThemeTransition(transition, false);
                else source.Dispose();
                _themeTransition = null;
                _themeButton.SetGlyphImmediately(ThemeManager.Current == AppTheme.Dark ? ButtonGlyph.Sun : ButtonGlyph.Moon);
                Log("Theme transition could not start: " + ex.Message);
            }
            catch (OutOfMemoryException ex)
            {
                if (transition != null) FinishThemeTransition(transition, false);
                else source.Dispose();
                _themeTransition = null;
                _themeButton.SetGlyphImmediately(ThemeManager.Current == AppTheme.Dark ? ButtonGlyph.Sun : ButtonGlyph.Moon);
                Log("Theme transition could not start: " + ex.Message);
            }
        }

        void FinishThemeTransition(ThemeTransitionOverlay transition)
        {
            FinishThemeTransition(transition, true);
        }

        void FinishThemeTransition(ThemeTransitionOverlay transition, bool redraw)
        {
            if (transition == null) return;
            if (_themeTransition == transition) _themeTransition = null;
            transition.Hide();
            try
            {
                transition.Owner = null;
            }
            finally
            {
                transition.Dispose();
                if (redraw && IsHandleCreated && !IsDisposed)
                {
                    Invalidate(true);
                    Update();
                }
            }
        }

        const int WM_SETREDRAW = 0x000B;

        [DllImport("user32.dll", EntryPoint = "SendMessage")]
        static extern IntPtr SendRedraw(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        void OpenSupportChat()
        {
            try { System.Diagnostics.Process.Start("https://wa.me/" + SupportPhone); }
            catch (Exception ex)
            {
                Log("Could not open WhatsApp: " + ex.Message);
                Msg("WhatsApp: +" + SupportPhone);
            }
        }

        void ToggleLanguage()
        {
            Ar = !Ar;
            try { Directory.CreateDirectory(Path.GetDirectoryName(DataFile("lang.txt"))); File.WriteAllText(DataFile("lang.txt"), Ar ? "ar" : "en"); }
            catch (Exception ex) { Log("Could not save language: " + ex.Message); }
            // Hold painting until the mirrored layout is complete, to avoid a blank flash.
            SendRedraw(Handle, WM_SETREDRAW, new IntPtr(0), IntPtr.Zero);
            try
            {
                ApplyLanguage();
                Reload();
            }
            finally
            {
                SendRedraw(Handle, WM_SETREDRAW, new IntPtr(1), IntPtr.Zero);
                Refresh();
            }
        }
    }
}
