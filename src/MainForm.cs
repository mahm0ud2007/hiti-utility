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

    sealed partial class MainForm : DeviceForm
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
        Label _headerTitle, _headerSubtitle, _title, _info, _status, _diag, _groupPrint, _groupCare, _groupInstall, _groupSupport;
        ModernButton _about, _refresh, _themeButton, _lang, _fix, _tabPrinter, _tabSetup,
            _open, _queue, _test, _guide, _clean, _cancel, _auto, _spooler, _default, _driver, _card, _report, _install, _ribbon, _whatsapp;
        readonly ToolTip _themeTip = new ToolTip();
        Action _fixAction;
        readonly HashSet<Control> _hidden = new HashSet<Control>();
        // English and Arabic text of every button that has a fixed label.
        readonly Dictionary<ModernButton, string[]> _names = new Dictionary<ModernButton, string[]>();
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

            foreach (Control c in new Control[] { _open, _queue, _guide }) c.Enabled = has;
            _clean.Enabled = has && !p.IsOffline;
            _test.Enabled = has && !broken;
            // Not queried while a job is printing.
            _ribbon.Enabled = has && !broken && p.JobCount.HasValue && p.JobCount.Value == 0;
            _cancel.Enabled = has && (!p.JobCount.HasValue || p.JobCount.Value > 0);
            _default.Enabled = has && !p.IsDefault;
            // With a disconnected printer, drop the greyed-out buttons. Cancel Jobs stays while jobs are stuck.
            HashSet<Control> hidden = new HashSet<Control>();
            if (!has || broken) hidden.Add(_ribbon);
            foreach (Control c in new Control[] { _test, _clean, _cancel, _default })
                if (broken && !c.Enabled) hidden.Add(c);
            if (!_hidden.SetEquals(hidden))
            {
                _hidden.Clear();
                _hidden.UnionWith(hidden);
                ArrangePages();
            }

            _info.Text = !has ? "" : T("Port: ", "المنفذ: ") + "\u200E" + (string.IsNullOrEmpty(p.PortName) ? "N/A" : p.PortName) + "\u200E" +
                "   |   " + T("Jobs: ", "الأوامر: ") + FormatJobCount(p.JobCount) +
                (GetSpoolerStatus() == "Stopped" ? "   |   " + T("Print service stopped", "خدمة الطباعة متوقفة") : "") +
                (p.IsDefault ? "   |   " + T("Default", "الافتراضية") : "");
            _diag.Text = BuildQuickDiagnostic(p);
            if (has && !broken && p.RibbonRemaining <= LowRibbon)
                _diag.Text = p.RibbonRemaining == 0
                    ? T("The ribbon is finished. Replace it.", "الريبون خلص. ركّب ريبون جديد.")
                    : T("Ribbon about to run out. Cards left: ", "الريبون قرب يخلص. المتبقي: ") + p.RibbonRemaining;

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
            bool empty = !bad && p.RibbonRemaining == 0;
            bool warn = !bad && (HasUnknownDiagnostic(p) || (p.JobCount.HasValue && p.JobCount.Value > 0) || p.RibbonRemaining <= LowRibbon);
            ThemePalette palette = ThemeManager.Palette;
            _diagRow.BackColor = bad || empty ? palette.DangerFill : warn ? palette.WarningFill : palette.SuccessFill;
            _diagRow.BorderColor = bad ? palette.DangerBorder : Color.Empty;
            _diag.ForeColor = bad || empty ? palette.DangerText : warn ? palette.WarningText : palette.SuccessText;
            _list.Invalidate();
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
