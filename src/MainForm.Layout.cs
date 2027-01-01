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

        ModernButton Named(string english, string arabic, ModernButton button)
        {
            _names.Add(button, new[] { english, arabic });
            return button;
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
            _about = Named("About", "عن البرنامج", Button_(ButtonGlyph.None, () => ShowAbout()));
            _refresh = Named("Refresh (F5)", "تحديث F5", Button_(ButtonGlyph.None, () => Reload()));
            _themeButton = Button_(ButtonGlyph.Moon, ToggleTheme);
            _themeButton.CornerRadius = 7;
            _themeButton.Margin = new Padding(S(4), S(1), S(4), S(1));
            _lang = Button_(ButtonGlyph.None, ToggleLanguage);
            _titleRow.Controls.AddRange(new Control[] { _title, _about, _refresh, _themeButton, _lang });

            _listCard = new ThemeSurfacePanel { Dock = DockStyle.Top, Margin = new Padding(S(20), S(4), S(20), 0), Padding = new Padding(S(8)), Elevated = true };
            _list = new PrinterList { DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = S(RowHeight), BorderStyle = BorderStyle.None, IntegralHeight = false };
            _list.DrawItem += DrawPrinter;
            _list.SelectedIndexChanged += (s, e) => { Sync(); FitWindow(); };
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
            _tabPrinter = Named("Printer", "الطابعة", Button_(ButtonGlyph.None, () => ShowPage(false)));
            _tabSetup = Named("Setup & Support", "التثبيت والدعم", Button_(ButtonGlyph.None, () => ShowPage(true)));
            _tabPrinter.IsTab = true;
            _tabSetup.IsTab = true;
            tabs.Controls.AddRange(new Control[] { _tabPrinter, _tabSetup });

            _open = Named("Open Settings", "الإعدادات", Button_(ButtonGlyph.Settings, () => { if (!DemoBlocked()) OpenPreferences(Selected); }));
            _queue = Named("Printing Queue", "قائمة الطباعة", Button_(ButtonGlyph.Queue, () => { if (Selected != null && !DemoBlocked()) OpenPrintQueue(Selected.Name); }));
            _test = Named("Test Page", "صفحة اختبار", Button_(ButtonGlyph.TestPage, () => { if (!DemoBlocked()) PrintTestPage(Selected); }));
            _ribbon = Named("Ribbon Status", "حالة الريبون", Button_(ButtonGlyph.Queue, () => { ShowRibbonStatus(this, Selected); Sync(); }));
            _guide = Named("Cleaning Guide", "دليل التنظيف", Button_(ButtonGlyph.Guide, () => { if (Selected != null) ShowCleaningGuide(this, Selected.Name); }));
            _clean = Named("Run Cleaning", "بدء التنظيف", Button_(ButtonGlyph.Clean, () => { if (!DemoBlocked()) RunCleaningTool(this, Selected); }));
            _cancel = Named("Cancel Jobs", "إلغاء مهام الطباعة", Button_(ButtonGlyph.CancelJobs, CancelJobs));
            _auto = Named("Auto Fix", "إصلاح تلقائي", Button_(ButtonGlyph.Wrench, () => { if (!DemoBlocked()) RunAutoFix(); }));
            _spooler = Named("Restart Print Service", "إعادة تشغيل الطباعة", Button_(ButtonGlyph.SpoolerCycle, () => { RestartPrintSpooler(); Reload(); }));
            _default = Named("Set as Default", "تعيين كافتراضية", Button_(ButtonGlyph.DefaultCheck, () => { if (!DemoBlocked()) { SetDefaultPrinter(Selected); Reload(); } }));
            _driver = Named("Install Driver", "تثبيت التعريف", Button_(ButtonGlyph.DownloadApp, () => InstallEmbeddedDriver(this)));
            _card = Named("Install CardDésirée", "تثبيت CardDésirée", Button_(ButtonGlyph.DownloadApp, () => InstallEmbeddedCardDesiree(this)));
            _report = Named("Support Report", "تقرير للدعم", Button_(ButtonGlyph.TestPage, () => SaveReport(this)));
            _install = Named(IsInstalled() ? "Uninstall Program" : "Install on this PC", IsInstalled() ? "إزالة البرنامج" : "تثبيت على الجهاز",
                Button_(IsInstalled() ? ButtonGlyph.CancelJobs : ButtonGlyph.DownloadApp, () =>
            {
                if (IsInstalled()) UninstallSelf();
                else RunElevated("--setup");
            }));

            _whatsapp = Named("WhatsApp Support", "الدعم على واتساب", Button_(ButtonGlyph.Guide, OpenSupportChat));
            _groupInstall = Text_(_bold, ThemeManager.Palette.Muted);
            _groupSupport = Text_(_bold, ThemeManager.Palette.Muted);
            _groupPrint = Text_(_bold, ThemeManager.Palette.Muted);
            _groupCare = Text_(_bold, ThemeManager.Palette.Muted);
            _printerPage = Table(200, 100);
            _printerPage.Padding = new Padding(S(16), S(4), S(16), 0);
            _setupPage = Table(200, 100);
            _setupPage.Padding = new Padding(S(16), S(4), S(16), 0);
            ArrangePages();
            _setupPage.Visible = false;

            _root.Controls.AddRange(new Control[] { _header, _titleRow, _listCard, infoRow, _diagRow, tabs, _printerPage, _setupPage });
            Controls.Add(_root);
        }

        // Places only the buttons that apply, so hidden ones leave no holes. Each row holds up to three
        // buttons and fills the full width (6 columns: a button spans 2, 3 or 6). Returns the height needed.
        static int ArrangePage(TableLayoutPanel page, Label[] labels, ModernButton[][] groups, ICollection<Control> hidden)
        {
            page.SuspendLayout();
            page.Controls.Clear();
            page.ColumnStyles.Clear();
            page.RowStyles.Clear();
            page.ColumnCount = 6;
            for (int i = 0; i < 6; i++) page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 6));

            int height = 0, row = 0;
            for (int g = 0; g < groups.Length; g++)
            {
                List<Control> shown = new List<Control>();
                foreach (ModernButton button in groups[g])
                    if (!hidden.Contains(button)) shown.Add(button);
                if (shown.Count == 0) continue;

                page.RowStyles.Add(new RowStyle(SizeType.Absolute, S(22)));
                height += S(22);
                page.Controls.Add(labels[g], 0, row);
                page.SetColumnSpan(labels[g], 6);
                row++;

                int rows = (shown.Count + 2) / 3, next = 0;
                for (int r = 0; r < rows; r++)
                {
                    // Spread evenly: 4 buttons become 2 + 2 rather than 3 + 1.
                    int count = (shown.Count - next + rows - r - 1) / (rows - r);
                    page.RowStyles.Add(new RowStyle(SizeType.Absolute, S(46)));
                    height += S(46);
                    for (int k = 0; k < count; k++)
                    {
                        Control button = shown[next++];
                        page.Controls.Add(button, k * (6 / count), row);
                        page.SetColumnSpan(button, 6 / count);
                    }
                    row++;
                }
            }
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            page.RowCount = row + 1;
            page.ResumeLayout();
            return height + page.Padding.Vertical + S(8);
        }

        void ArrangePages()
        {
            int printer = ArrangePage(_printerPage, new[] { _groupPrint, _groupCare },
                new[] { new[] { _open, _queue, _test, _ribbon }, new[] { _guide, _clean, _cancel, _auto, _spooler, _default } }, _hidden);
            int setup = ArrangePage(_setupPage, new[] { _groupInstall, _groupSupport },
                new[] { new[] { _driver, _card, _install }, new[] { _report, _whatsapp } }, _hidden);
            // Same height for both tabs, so switching between them does not resize the window.
            _printerPage.Height = _setupPage.Height = Math.Max(printer, setup);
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
            int fixedHeight = S(60 + 38 + 30 + 40 + 40 + 80) + _printerPage.Height;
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
    }
}
