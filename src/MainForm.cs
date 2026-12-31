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
    static float _scale;

    static int S(int value)
    {
        if (_scale == 0)
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) _scale = g.DpiX / 96f;
        return (int)Math.Round(value * _scale);
    }

    static void ScaleDialog(Form dialog)
    {
        S(0);
        if (_scale != 1f) dialog.Scale(new SizeF(_scale, _scale));
    }

    sealed class MainForm : DeviceForm
    {
        const int FormWidth = 664, RowHeight = 40, MaxRows = 6;

        readonly Font _bold = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        readonly Font _small = new Font("Segoe UI", 8.8f);
        readonly Font _badge = new Font("Segoe UI", 8f, FontStyle.Bold);

        TableLayoutPanel _root, _titleRow, _printerPage, _setupPage;
        ThemeTableLayoutPanel _diagRow;
        ThemeSurfacePanel _header, _listCard;
        Panel _listClip;
        PrinterList _list;
        SlimScrollBar _scroll;
        bool _overflow; // Control.Visible is false until the form is shown, so keep our own flag.
        Label _headerTitle, _headerSubtitle, _title, _info, _status, _diag, _groupPrint, _groupCare;
        ModernButton _about, _refresh, _themeButton, _lang, _fix, _tabPrinter, _tabSetup,
            _open, _queue, _test, _guide, _clean, _cancel, _auto, _spooler, _default, _driver, _card, _report, _install;
        readonly ToolTip _themeTip = new ToolTip();
        Action _fixAction;
        bool _driverMissing;
        ThemeTransitionOverlay _themeTransition;
        readonly Dictionary<Color, SolidBrush> _printerBrushes = new Dictionary<Color, SolidBrush>();
        readonly Dictionary<Color, Pen> _printerPens = new Dictionary<Color, Pen>();

        public MainForm(List<PrinterInfo> printers)
        {
            Text = "HiTi Card Printer - Sentafe Technology" + (IsAdministrator() ? " (Administrator)" : "");
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            KeyPreview = true;
            Font = new Font("Segoe UI", 9.5f);
            BackColor = ThemeManager.Palette.Window;
            Icon = LoadAppIcon();
            HandleCreated += (s, e) =>
            {
                ApplyRoundedWindow(this);
                ApplyTitleBarTheme(this, ThemeManager.Current);
            };

            Build();
            ApplyLanguage();
            Render(printers, LoadLastPrinterName());
            WireAutoRefresh();

            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) Close();
                else if (e.KeyCode == Keys.F5) { e.Handled = true; Reload(); }
            };
            // Clear the driver warning as soon as the user comes back from the setup wizard.
            Activated += (s, e) => { if (_driverMissing && IsDriverInstalled() == true) Reload(); };
            Shown += (s, e) =>
            {
                ApplyTitleBarTheme(this, ThemeManager.Current);
                ConfirmUpdateStartup();
                CheckForUpdate(false);
            };
        }

        static bool IsInstalled()
        {
            return Application.ExecutablePath.StartsWith(ProtectedDir("HitiSetting"), StringComparison.OrdinalIgnoreCase);
        }

        PrinterInfo Selected { get { return _list.SelectedItem as PrinterInfo; } }

        // ---------- layout ----------

        static ThemeTableLayoutPanel Table(int height, params float[] columns)
        {
            var t = new ThemeTableLayoutPanel { Height = S(height), Dock = DockStyle.Top, ColumnCount = columns.Length, RowCount = 1, Margin = new Padding(0) };
            // Positive = percentage of the free space, negative = fixed logical pixels.
            foreach (float c in columns)
                t.ColumnStyles.Add(c > 0 ? new ColumnStyle(SizeType.Percent, c) : new ColumnStyle(SizeType.Absolute, S((int)-c)));
            return t;
        }

        static Label Text_(Font font, Color color)
        {
            return new Label { Dock = DockStyle.Fill, Font = font, ForeColor = color, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false, Margin = new Padding(S(3), 0, S(3), 0) };
        }

        static ModernButton Button_(ButtonGlyph glyph, Action click)
        {
            var b = new ModernButton { Glyph = glyph, Dock = DockStyle.Fill, Margin = new Padding(S(4), S(3), S(4), S(3)), Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
            b.Click += (s, e) => { Log("Click: " + b.Glyph); if (click != null) click(); };
            return b;
        }

        void Build()
        {
            _root = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Padding = new Padding(0, 0, 0, S(12)) };
            _root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(FormWidth)));

            _header = new ThemeSurfacePanel { Height = S(60), Dock = DockStyle.Top, Margin = new Padding(0), BottomBorderOnly = true };
            _headerTitle = new Label { Text = "HiTi CS-2xx Utility", AutoSize = true, Location = new Point(S(18), S(9)), Font = new Font("Segoe UI Variable Display", 12f, FontStyle.Bold) };
            _headerSubtitle = new Label { Text = "Sentafe Technology - Mahmoud Mostafa", AutoSize = true, Location = new Point(S(19), S(34)), Font = new Font("Segoe UI Variable Display", 8.5f) };
            _header.Controls.AddRange(new Control[] { _headerTitle, _headerSubtitle });

            _titleRow = Table(38, 100, -108, -108, -40, -108);
            _titleRow.Padding = new Padding(S(16), S(4), S(16), 0);
            _title = Text_(new Font("Segoe UI", 10f, FontStyle.Bold), ThemeManager.Palette.Title);
            _about = Button_(ButtonGlyph.None, () => ShowAbout());
            _refresh = Button_(ButtonGlyph.None, () => Reload());
            _themeButton = Button_(ButtonGlyph.Moon, ToggleTheme);
            _themeButton.CornerRadius = 7;
            _themeButton.Margin = new Padding(S(4), S(1), S(4), S(1));
            _lang = Button_(ButtonGlyph.None, ToggleLanguage);
            _titleRow.Controls.AddRange(new Control[] { _title, _about, _refresh, _themeButton, _lang });

            _listCard = new ThemeSurfacePanel { Dock = DockStyle.Top, Margin = new Padding(S(20), S(4), S(20), 0), Padding = new Padding(S(8)), Elevated = true };
            _list = new PrinterList { DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = S(RowHeight), BorderStyle = BorderStyle.None, IntegralHeight = false };
            _list.DrawItem += DrawPrinter;
            _list.SelectedIndexChanged += (s, e) => Sync();
            // The native scrollbar is pushed outside _listClip and replaced by SlimScrollBar.
            _listCard.RightToLeft = RightToLeft.No;
            _listClip = new Panel { Dock = DockStyle.Fill };
            _listClip.Controls.Add(_list);
            _scroll = new SlimScrollBar(_list) { Dock = DockStyle.Right, Width = S(8), Visible = false };
            _listClip.Resize += (s, e) => LayoutList();
            _list.Scrolled += (s, e) => _scroll.Invalidate();
            _list.SelectedIndexChanged += (s, e) => _scroll.Invalidate();
            _listCard.Controls.Add(_listClip);
            _listCard.Controls.Add(_scroll);

            var infoRow = Table(30, 60, 40);
            infoRow.Padding = new Padding(S(20), S(4), S(20), 0);
            _info = Text_(_small, ThemeManager.Palette.Muted);
            _status = Text_(_small, ThemeManager.Palette.Muted);
            _status.TextAlign = ContentAlignment.MiddleRight;
            infoRow.Controls.AddRange(new Control[] { _info, _status });

            _diagRow = Table(40, 100, -170);
            _diagRow.DrawBorder = true;
            _diagRow.Margin = new Padding(S(20), S(4), S(20), 0);
            _diagRow.Padding = new Padding(S(4), 0, S(4), 0);
            _diag = Text_(_small, ThemeManager.Palette.Text);
            _fix = Button_(ButtonGlyph.None, () => { if (_fixAction != null) _fixAction(); });
            _fix.FlatStyle = FlatStyle.Flat;
            _fix.FlatAppearance.BorderSize = 0;
            _fix.TabStop = false;
            _fix.SuppressHoverSpotlight = true;
            _fix.ApplyPrimaryStyle();
            _diagRow.Controls.AddRange(new Control[] { _diag, _fix });

            var tabs = Table(40, -170, -170, 100);
            tabs.Padding = new Padding(S(16), S(6), S(16), 0);
            _tabPrinter = Button_(ButtonGlyph.None, () => ShowPage(false));
            _tabSetup = Button_(ButtonGlyph.None, () => ShowPage(true));
            _tabPrinter.IsTab = true;
            _tabSetup.IsTab = true;
            tabs.Controls.AddRange(new Control[] { _tabPrinter, _tabSetup });

            _open = Button_(ButtonGlyph.Settings, () => { OpenPreferences(Selected); });
            _queue = Button_(ButtonGlyph.Queue, () => { if (Selected != null) OpenPrintQueue(Selected.Name); });
            _test = Button_(ButtonGlyph.TestPage, () => PrintTestPage(Selected));
            _guide = Button_(ButtonGlyph.Guide, () => { if (Selected != null) ShowCleaningGuide(this, Selected.Name); });
            _clean = Button_(ButtonGlyph.Clean, () => RunCleaningTool(this, Selected));
            _cancel = Button_(ButtonGlyph.CancelJobs, CancelJobs);
            _auto = Button_(ButtonGlyph.Wrench, RunAutoFix);
            _spooler = Button_(ButtonGlyph.SpoolerCycle, () => { RestartPrintSpooler(); Reload(); });
            _default = Button_(ButtonGlyph.DefaultCheck, () => { SetDefaultPrinter(Selected); Reload(); });
            _driver = Button_(ButtonGlyph.DownloadApp, () => InstallEmbeddedDriver(this));
            _card = Button_(ButtonGlyph.DownloadApp, () => InstallEmbeddedCardDesiree(this));
            _report = Button_(ButtonGlyph.TestPage, () => SaveReport(this));
            _install = Button_(IsInstalled() ? ButtonGlyph.CancelJobs : ButtonGlyph.DownloadApp, () =>
            {
                if (IsInstalled()) UninstallSelf();
                else RunElevated("--setup");
            });

            _groupPrint = Text_(_bold, ThemeManager.Palette.Muted);
            _groupCare = Text_(_bold, ThemeManager.Palette.Muted);
            _printerPage = Page(204, _groupPrint, new[] { _open, _queue, _test }, _groupCare, new[] { _guide, _clean, _cancel, _auto, _spooler, _default });
            _setupPage = Page(204, null, new[] { _driver, _card, _report, _install }, null, new ModernButton[0]);
            _setupPage.Visible = false;

            _root.Controls.AddRange(new Control[] { _header, _titleRow, _listCard, infoRow, _diagRow, tabs, _printerPage, _setupPage });
            Controls.Add(_root);
        }

        static TableLayoutPanel Page(int height, Label first, ModernButton[] firstButtons, Label second, ModernButton[] secondButtons)
        {
            var page = Table(height, 33.3f, 33.3f, 33.4f);
            page.Padding = new Padding(S(16), S(4), S(16), 0);
            page.RowStyles.Clear();
            page.RowCount = 0;
            Action<int> addRow = h => { page.RowStyles.Add(new RowStyle(SizeType.Absolute, S(h))); page.RowCount++; };
            Action<Label, ModernButton[]> addGroup = (label, buttons) =>
            {
                if (buttons.Length == 0) return;
                if (label != null)
                {
                    addRow(22);
                    page.Controls.Add(label, 0, page.RowCount - 1);
                    page.SetColumnSpan(label, 3);
                }
                for (int i = 0; i < buttons.Length; i++)
                {
                    if (i % 3 == 0) addRow(46);
                    page.Controls.Add(buttons[i], i % 3, page.RowCount - 1);
                }
            };
            addGroup(first, firstButtons);
            addGroup(second, secondButtons);
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            page.RowCount++;
            return page;
        }

        void ShowPage(bool setup)
        {
            _setupPage.Visible = setup;
            _printerPage.Visible = !setup;
            if (setup) { _tabSetup.ApplyPrimaryStyle(); _tabPrinter.ApplyNormalStyle(); }
            else { _tabPrinter.ApplyPrimaryStyle(); _tabSetup.ApplyNormalStyle(); }
            FitWindow();
            ApplyTheme();
        }

        // The list grows with the number of printers, then scrolls once the screen or MaxRows is reached.
        void FitWindow()
        {
            Rectangle area = Screen.FromControl(this).WorkingArea;
            int fixedHeight = S(60 + 38 + 30 + 40 + 40 + 204 + 80);
            int fit = Math.Max(1, (area.Height - fixedHeight) / S(RowHeight));
            int rows = Math.Max(1, Math.Min(_list.Items.Count, Math.Min(MaxRows, fit)));
            _listCard.Height = rows * S(RowHeight) + _listCard.Padding.Vertical;
            _overflow = _list.Items.Count > rows;
            _scroll.Visible = _overflow;
            _root.PerformLayout();
            LayoutList();
            ClientSize = _root.PreferredSize;
            if (IsHandleCreated && Bottom > area.Bottom) Top = Math.Max(area.Top, area.Bottom - Height);
        }

        void LayoutList()
        {
            int hidden = _overflow ? SystemInformation.VerticalScrollBarWidth : 0;
            _list.SetBounds(0, 0, _listClip.Width + hidden, _listClip.Height);
            _scroll.Invalidate();
        }

        // ---------- data ----------

        void Reload()
        {
            List<PrinterInfo> found = null;
            try { RunBusy(this, T("Refreshing...", "جاري التحديث..."), () => found = GetHitiPrinters()); }
            catch (Exception ex) { Msg(T("Could not refresh:\n", "تعذر التحديث:\n") + ex.Message); return; }
            Render(found, LoadLastPrinterName());
        }

        void Render(List<PrinterInfo> printers, string preferred)
        {
            if (Selected != null) preferred = Selected.Name;
            int index = 0;
            _list.BeginUpdate();
            _list.Items.Clear();
            for (int i = 0; i < printers.Count; i++)
            {
                _list.Items.Add(printers[i]);
                if (string.Equals(printers[i].Name, preferred, StringComparison.OrdinalIgnoreCase)) index = i;
            }
            _list.EndUpdate();
            if (printers.Count > 0) _list.SelectedIndex = index;
            _status.Text = T("Last update: ", "آخر تحديث: ") + "\u200E" + FormatNow12Hour() + "\u200E" + T("  •  Printers: ", "  •  الطابعات: ") + printers.Count;
            Sync();
            FitWindow();
        }

        // One place decides what is enabled, what the message says and which fix is offered.
        void Sync()
        {
            PrinterInfo p = Selected;
            bool has = p != null;
            bool broken = has && (p.IsOffline || p.IsIncompleteDriver);
            if (has) SaveLastPrinterName(p.Name);

            foreach (Control c in new Control[] { _open, _queue, _guide, _clean }) c.Enabled = has;
            _test.Enabled = has && !broken;
            _cancel.Enabled = has && (!p.JobCount.HasValue || p.JobCount.Value > 0);
            _default.Enabled = has && !p.IsDefault;

            _info.Text = !has ? "" : T("Port: ", "المنفذ: ") + "\u200E" + (string.IsNullOrEmpty(p.PortName) ? "N/A" : p.PortName) + "\u200E" +
                "   |   " + T("Jobs: ", "الأوامر: ") + FormatJobCount(p.JobCount) +
                "   |   " + T("Spooler: ", "خدمة الطباعة: ") + SpoolerLabel(GetSpoolerStatus()) +
                (p.IsDefault ? "   |   " + T("Default", "الافتراضية") : "");
            _diag.Text = BuildQuickDiagnostic(p);

            _fixAction = null;
            bool? driver = IsDriverInstalled();
            _driverMissing = driver == false;
            if (_driverMissing || (!has && driver == null) || (has && p.IsIncompleteDriver)) Offer(T("Install Driver", "تثبيت التعريف"), () => InstallEmbeddedDriver(this));
            else if (!has) Offer(T("Check again", "إعادة الفحص"), Reload);
            else if (p.UsbActive == false) Offer(T("Check again", "إعادة الفحص"), Reload);
            else if (p.IsOffline) Offer(T("Auto Fix", "إصلاح تلقائي"), RunAutoFix);
            else if (p.JobCount.HasValue && p.JobCount.Value > 0) Offer(T("Cancel Jobs", "إلغاء مهام الطباعة"), CancelJobs);
            else if (HasUnknownDiagnostic(p)) Offer(T("Check again", "إعادة الفحص"), Reload);
            _fix.Visible = _fixAction != null;

            bool bad = !has || broken || _driverMissing;
            bool warn = !bad && (HasUnknownDiagnostic(p) || (p.JobCount.HasValue && p.JobCount.Value > 0));
            ThemePalette palette = ThemeManager.Palette;
            _diagRow.BackColor = bad ? palette.DangerFill : warn ? palette.WarningFill : palette.SuccessFill;
            _diagRow.BorderColor = bad ? palette.DangerBorder : Color.Empty;
            _diag.ForeColor = bad ? palette.DangerText : warn ? palette.WarningText : palette.SuccessText;
            _list.Invalidate();
        }

        static string SpoolerLabel(string status)
        {
            if (status == "Running") return T("Running", "تعمل");
            if (status == "Stopped") return T("Stopped", "متوقفة");
            return status;
        }

        void Offer(string text, Action action)
        {
            _fix.Text = text;
            _fixAction = action;
            StyleFixButton();
            _fix.Invalidate();
        }

        void StyleFixButton()
        {
            if (_fixAction == null) return;
            _fix.FlatStyle = FlatStyle.Flat;
            _fix.FlatAppearance.BorderSize = 0;
            _fix.UseVisualStyleBackColor = false;
            _fix.TabStop = false;
            _fix.SuppressHoverSpotlight = true;
            if (string.Equals(_fix.Text, T("Check again", "إعادة الفحص"), StringComparison.Ordinal))
                _fix.ApplySoftDangerStyle();
            else if (ThemeManager.Current == AppTheme.Light)
                _fix.ApplyNormalStyle();
            else
                _fix.ApplyPrimaryStyle();
        }

        void CancelJobs() { if (Selected != null) { CancelAllJobs(Selected); Reload(); } }

        void RunAutoFix() { AutoFix(this, Selected); Reload(); }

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
                g.FillEllipse(PrinterBrush(indicator), e.Bounds.X + S(10), e.Bounds.Y + S(15), S(10), S(10));
                var badge = new Rectangle(e.Bounds.Right - S(96), e.Bounds.Y + S(9), S(84), S(22));
                using (GraphicsPath path = CreateRoundedPath(badge, S(11)))
                    g.FillPath(PrinterBrush(fill), path);
                if (item.IsOffline && ThemeManager.Current == AppTheme.Light)
                {
                    using (GraphicsPath path = CreateRoundedPath(badge, S(11)))
                        g.DrawPath(PrinterPen(palette.DangerBorder), path);
                }
                const TextFormatFlags middle = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
                string status = item.IsIncompleteDriver ? T("Incomplete", "ناقص") : item.IsOffline ? T("Offline", "غير متصلة") : T("Online", "متصلة");
                TextFormatFlags statusFlags = middle | TextFormatFlags.HorizontalCenter;
                if (Ar) statusFlags |= TextFormatFlags.RightToLeft;
                TextRenderer.DrawText(g, status, _badge, badge, fg, statusFlags);
                TextRenderer.DrawText(g, item.ToString(), _bold, new Rectangle(e.Bounds.X + S(28), e.Bounds.Y, e.Bounds.Width - S(134), e.Bounds.Height), palette.Text, middle | TextFormatFlags.EndEllipsis);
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
            ModernButton[] buttons = { _open, _queue, _test, _guide, _clean, _cancel, _auto, _spooler, _default, _driver, _card, _report, _refresh, _tabPrinter, _tabSetup, _about, _install };
            string[] en = { "Open Settings", "Printing Queue", "Test Page", "Cleaning Guide", "Run Cleaning", "Cancel Jobs", "Auto Fix", "Restart Print Service", "Set as Default", "Install Driver", "Install CardDésirée", "Support Report", "Refresh (F5)", "Printer", "Setup & Support", "About", IsInstalled() ? "Uninstall Program" : "Install on this PC" };
            string[] ar = { "الإعدادات", "قائمة الطباعة", "صفحة اختبار", "دليل التنظيف", "بدء التنظيف", "إلغاء مهام الطباعة", "إصلاح تلقائي", "إعادة تشغيل الطباعة", "تعيين كافتراضية", "تثبيت التعريف", "تثبيت CardDésirée", "تقرير للدعم", "تحديث F5", "الطابعة", "التثبيت والدعم", "عن البرنامج", IsInstalled() ? "إزالة البرنامج" : "تثبيت على الجهاز" };
            for (int i = 0; i < buttons.Length; i++) { buttons[i].Text = T(en[i], ar[i]); buttons[i].Invalidate(); }
            _lang.Text = Ar ? "English" : "عربي";
            _title.Text = T("Select Your HiTi Printer", "اختر طابعة HiTi");
            _groupPrint.Text = T("Printing", "الطباعة");
            _groupCare.Text = T("Maintenance", "الصيانة");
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
            _diagRow.BackColor = broken ? palette.DangerFill : warning ? palette.WarningFill : palette.SuccessFill;
            _diagRow.BorderColor = broken ? palette.DangerBorder : Color.Empty;
            _diag.ForeColor = broken ? palette.DangerText : warning ? palette.WarningText : palette.SuccessText;
            StyleFixButton();

            ModernButton[] buttons =
            {
                _about, _refresh, _themeButton, _lang, _fix, _tabPrinter, _tabSetup,
                _open, _queue, _test, _guide, _clean, _cancel, _auto, _spooler,
                _default, _driver, _card, _report, _install
            };
            foreach (ModernButton button in buttons) button.ApplyTheme();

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

        void ToggleLanguage()
        {
            Ar = !Ar;
            try { Directory.CreateDirectory(Path.GetDirectoryName(DataFile("lang.txt"))); File.WriteAllText(DataFile("lang.txt"), Ar ? "ar" : "en"); }
            catch (Exception ex) { Log("Could not save language: " + ex.Message); }
            ApplyLanguage();
            Reload();
        }

        // Silent refresh 1.5 s after the last USB change, and a daily update check.
        void WireAutoRefresh()
        {
            var timer = new System.Windows.Forms.Timer { Interval = 1500 };
            var worker = new BackgroundWorker();
            var daily = new System.Windows.Forms.Timer { Interval = (int)TimeSpan.FromDays(1).TotalMilliseconds };
            worker.DoWork += (s, e) => e.Result = GetHitiPrinters();
            worker.RunWorkerCompleted += (s, e) =>
            {
                if (e.Error != null || IsDisposed) return;
                if (!CanFocus) { timer.Start(); return; }
                Render((List<PrinterInfo>)e.Result, LoadLastPrinterName());
                Log("Device change: " + _diag.Text);
            };
            timer.Tick += (s, e) => { if (!worker.IsBusy) { timer.Stop(); worker.RunWorkerAsync(); } };
            DeviceChanged += (s, e) => { timer.Stop(); timer.Start(); };
            daily.Tick += (s, e) => CheckForUpdate(false);
            FormClosing += (s, e) =>
            {
                SaveThemePreference(ThemeManager.Current);
                if (_themeTransition != null) FinishThemeTransition(_themeTransition, false);
            };
            FormClosed += (s, e) =>
            {
                timer.Dispose();
                daily.Dispose();
                DisposePrinterDrawingResources();
            };
            daily.Start();
        }
    }
}
