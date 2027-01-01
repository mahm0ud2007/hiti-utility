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

[assembly: AssemblyTitle("HITI Card Printer")]
[assembly: AssemblyProduct("HITI Card Printer")]
[assembly: AssemblyCompany("Sentafe Tech - Mahmoud Mostafa")]
[assembly: AssemblyCopyright("Copyright © 2026 Mahmoud Mostafa")]
[assembly: AssemblyDescription("Quick Printing Preferences and maintenance utility for HiTi CS-2 card printers.")]
[assembly: AssemblyVersion("1.17.1.0")]
[assembly: AssemblyFileVersion("1.17.1.0")]
[assembly: ComVisible(false)]

partial class Program
{
    static bool Ar;
    // GitHub repository for updates, as "user/repo". Empty = no update check.
    private const string UpdateRepo = "mahm0ud2007/hiti-utility";
    private const int UpdateCheckIntervalDays = 7;
    private static bool _updateCheckInProgress;
    private static bool _manualUpdateCheckPending;
    private static string _updateConfirmationPath;

    static bool IsAdministrator()
    {
        System.Security.Principal.WindowsPrincipal user = new System.Security.Principal.WindowsPrincipal(
            System.Security.Principal.WindowsIdentity.GetCurrent());
        return user.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    }

    static bool Elevated;
    // Support WhatsApp number with country code, digits only (e.g. 2010xxxxxxxx).
    private const string SupportPhone = "201024072800";

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int cmd);

    static string SystemExe(string relative)
    {
        return Path.Combine(Environment.SystemDirectory, relative);
    }

    // Only administrators can write here, so packages cannot be swapped before they run.
    static string ProtectedDir(string name)
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"SentafeTech\" + name);
    }

    static void RunElevated(string argument)
    {
        try { Process.Start(new ProcessStartInfo(Application.ExecutablePath, argument) { Verb = "runas", UseShellExecute = true }); }
        catch (Exception ex) { Msg(ex.Message); }
    }

    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\SentafeHitiUtility";

    static void ShowAbout()
    {
        bool installed = Application.ExecutablePath.StartsWith(
            ProtectedDir("HitiSetting"), StringComparison.OrdinalIgnoreCase);
        string info = "HiTi CS-2xx Utility  v" + Application.ProductVersion + "\nSentafe Technology - Mahmoud Mostafa"
            + (SupportPhone.Length > 0 ? "\nWhatsApp: +" + SupportPhone : "");

        using (Font englishFont = new Font("Segoe UI", 10f))
        using (Font buttonFont = new Font("Segoe UI", Ar ? 10f : 9f, FontStyle.Bold))
        using (Form dlg = new Form())
        {
            dlg.Text = "HiTi Card Printer";
            dlg.ClientSize = new Size(560, 270);
            dlg.StartPosition = FormStartPosition.CenterParent;
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.MaximizeBox = false;
            dlg.MinimizeBox = false;
            dlg.Icon = LoadAppIcon();
            dlg.RightToLeft = Ar ? RightToLeft.Yes : RightToLeft.No;
            dlg.RightToLeftLayout = Ar;
            dlg.HandleCreated += (s, e) => { ApplyRoundedWindow(dlg); ApplyTitleBarTheme(dlg, ThemeManager.Current); };

            ThemeSurfacePanel body = new ThemeSurfacePanel
            {
                Location = new Point(16, 16),
                Size = new Size(528, 174),
            };

            Label details = new Label
            {
                Location = new Point(14, 16),
                Size = new Size(500, 78),
                Text = info,
                UseMnemonic = false,
                TextAlign = ContentAlignment.MiddleCenter,
                RightToLeft = RightToLeft.No,
                Font = englishFont,
                ForeColor = ThemeManager.Palette.Text
            };

            ModernButton btnCheck = new ModernButton
            {
                Text = T("Check for updates", "البحث عن تحديثات"),
                Location = new Point(164, 112),
                Size = new Size(200, 38),
                CornerRadius = 8,
                Glyph = ButtonGlyph.Refresh,
                AccessibleName = T("Check for updates", "التحقق من التحديثات"),
            };

            ModernButton btnClose = new ModernButton
            {
                Text = T("Close", "إغلاق"),
                Location = new Point(installed ? 215 : 122, 216),
                Size = new Size(130, 38),
                Font = buttonFont,
                DialogResult = DialogResult.Cancel
            };
            btnClose.ApplyNormalStyle();

            ModernButton btnInstall = new ModernButton
            {
                Text = T("Install on this PC", "تثبيت على الجهاز"),
                Location = new Point(268, 216),
                Size = new Size(170, 38),
                Font = buttonFont,
                Visible = !installed
            };
            btnInstall.ApplyPrimaryStyle();

            btnCheck.Click += (s, e) => { dlg.Close(); CheckForUpdate(true); };
            btnInstall.Click += (s, e) => { dlg.Close(); RunElevated("--setup"); };

            body.Controls.AddRange(new Control[] { details, btnCheck });
            dlg.Controls.AddRange(new Control[] { body, btnClose, btnInstall });
            ThemeManager.ApplyForm(dlg);
            dlg.CancelButton = btnClose;
            ScaleDialog(dlg);
            dlg.ShowDialog(Form.ActiveForm);
        }
    }

    static string T(string en, string ar) { return Ar ? "\u200F" + ar : en; }

    static DialogResult Msg(string text, string title = "HiTi Card Printer", MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxIcon icon = MessageBoxIcon.None)
    {
        bool ask = buttons == MessageBoxButtons.YesNo;
        bool yes = ConfirmRtlDialog(Form.ActiveForm, title, text.Split('\n'),
            ask ? T("Yes", "نعم") : T("OK", "حسناً"), ask ? T("No", "لا") : null);
        return yes ? DialogResult.Yes : DialogResult.No;
    }

    static string DataFile(string name)
    {
        return Path.Combine(Path.GetDirectoryName(GetStateFilePath()), name);
    }

    static void Log(string text)
    {
        try
        {
            string f = DataFile("log.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(f));
            if (File.Exists(f) && new FileInfo(f).Length > 500000) File.Delete(f);
            File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + text + "\r\n", Encoding.UTF8);
        }
        catch { }
    }

    private const string Rlm = "\u200F";
    private const string Lrm = "\u200E";
    private const string DriverResourceName = "CS2_Driver_2.6.26.51.zip";
    private const string CardDesireeResourceName = "CardDesireeCS_v1.1.53.30.zip";
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_CAPTION_COLOR = 35;
    private const int DWMWA_TEXT_COLOR = 36;
    private const int DWMWCP_ROUND = 2;

    private static Icon _cachedAppIcon;
    private static bool _dwmThemeUnavailable;
    private static bool _dwmThemeWarningLogged;

    [DllImport("user32.dll")]
    private static extern bool SetProcessDPIAware();

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("winspool.drv", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern bool OpenPrinter(string pPrinterName, out IntPtr phPrinter, IntPtr pDefault);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool ClosePrinter(IntPtr hPrinter);

    [DllImport("winspool.drv", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern bool GetPrinter(IntPtr hPrinter, int Level, IntPtr pPrinter, int cbBuf, out int pcbNeeded);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct PRINTER_INFO_2
    {
        public string pServerName;
        public string pPrinterName;
        public string pShareName;
        public string pPortName;
        public string pDriverName;
        public string pComment;
        public string pLocation;
        public IntPtr pDevMode;
        public string pSepFile;
        public string pPrintProcessor;
        public string pDatatype;
        public string pParameters;
        public IntPtr pSecurityDescriptor;
        public uint Attributes;
        public uint Priority;
        public uint DefaultPriority;
        public uint StartTime;
        public uint UntilTime;
        public uint Status;
        public uint cJobs;
        public uint AveragePPM;
    }

    static Icon LoadAppIcon()
    {
        if (_cachedAppIcon != null) return _cachedAppIcon;
        try
        {
            string exePath = Application.ExecutablePath;
            if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
            {
                Icon extracted = Icon.ExtractAssociatedIcon(exePath);
                if (extracted != null)
                {
                    _cachedAppIcon = (Icon)extracted.Clone();
                    extracted.Dispose();
                    return _cachedAppIcon;
                }
            }
        }
        catch { }

        _cachedAppIcon = SystemIcons.Application;
        return _cachedAppIcon;
    }

    static string FormatNow12Hour()
    {
        return DateTime.Now.ToString("hh:mm:ss tt", CultureInfo.InvariantCulture);
    }

    static bool ConfirmRtlDialog(Form owner, string title, string[] lines, string okText = "متابعة", string cancelText = "إلغاء")
    {
        using (Form dlg = new Form())
        {
            if (!Ar)
            {
                if (okText == "متابعة") okText = "Continue";
                if (okText == "حسناً") okText = "OK";
                if (cancelText == "إلغاء") cancelText = "Cancel";
            }
            int bodyHeight = 16 + (lines.Length * 46);
            dlg.Text = title;
            dlg.ClientSize = new Size(560, bodyHeight + 82);
            dlg.StartPosition = FormStartPosition.CenterParent;
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.MaximizeBox = false;
            dlg.MinimizeBox = false;
            dlg.Icon = LoadAppIcon();
            dlg.RightToLeft = Ar ? RightToLeft.Yes : RightToLeft.No;
            dlg.RightToLeftLayout = Ar;
            dlg.HandleCreated += (s, e) => { ApplyRoundedWindow(dlg); ApplyTitleBarTheme(dlg, ThemeManager.Current); };

            ThemeSurfacePanel body = new ThemeSurfacePanel
            {
                Location = new Point(16, 16),
                Size = new Size(528, bodyHeight),
            };

            int y = 6;
            foreach (string line in lines)
            {
                body.Controls.Add(new Label
                {
                    Location = new Point(10, y),
                    Size = new Size(506, 44),
                    Text = line,
                    UseMnemonic = false,
                    TextAlign = ContentAlignment.MiddleLeft,
                    RightToLeft = Ar ? RightToLeft.Yes : RightToLeft.No,
                    Font = new Font("Segoe UI", 9.5f)
                });
                y += 46;
            }

            dlg.Controls.Add(body);

            if (!string.IsNullOrEmpty(cancelText))
            {
                ModernButton btnOk = new ModernButton
                {
                    Text = okText,
                    Size = new Size(150, 38),
                    Location = new Point(286, bodyHeight + 30),
                    DialogResult = DialogResult.Yes
                };
                btnOk.ApplyPrimaryStyle();

                ModernButton btnCancel = new ModernButton
                {
                    Text = cancelText,
                    Size = new Size(125, 38),
                    Location = new Point(140, bodyHeight + 30),
                    DialogResult = DialogResult.No
                };
                btnCancel.ApplySoftDangerStyle();

                dlg.Controls.AddRange(new Control[] { btnOk, btnCancel });
                dlg.AcceptButton = btnOk;
                dlg.CancelButton = btnCancel;
            }
            else
            {
                ModernButton btnOk = new ModernButton
                {
                    Text = okText,
                    Size = new Size(130, 38),
                    Location = new Point(215, bodyHeight + 30),
                    DialogResult = DialogResult.Yes
                };
                btnOk.ApplyPrimaryStyle();
                dlg.Controls.Add(btnOk);
                dlg.AcceptButton = btnOk;
            }

            ThemeManager.ApplyForm(dlg);
            ScaleDialog(dlg);

            return dlg.ShowDialog(owner) == DialogResult.Yes;
        }
    }

    static string GetStateFilePath()
    {
        string dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SentafeTech",
            "HitiSetting"
        );
        return Path.Combine(dir, "last_printer.txt");
    }

    static string LoadLastPrinterName()
    {
        try
        {
            string path = GetStateFilePath();
            if (File.Exists(path))
                return File.ReadAllText(path, Encoding.UTF8).Trim();
        }
        catch { }
        return "";
    }

    static void SaveLastPrinterName(string printerName)
    {
        if (string.IsNullOrEmpty(printerName)) return;
        try
        {
            string path = GetStateFilePath();
            string dir = Path.GetDirectoryName(path);
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, printerName, Encoding.UTF8);
        }
        catch { }
    }

    internal static void ApplyRoundedWindow(Form form)
    {
        try
        {
            if (form == null || !form.IsHandleCreated) return;
            int pref = DWMWCP_ROUND;
            DwmSetWindowAttribute(form.Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
        }
        catch { }
    }

    internal static void ApplyTitleBarTheme(Form form, AppTheme theme)
    {
        if (_dwmThemeUnavailable || form == null || !form.IsHandleCreated) return;

        Color caption = theme == AppTheme.Dark
            ? Color.FromArgb(0x20, 0x23, 0x2A)
            : Color.FromArgb(0xF3, 0xF4, 0xF6);
        Color text = theme == AppTheme.Dark
            ? Color.FromArgb(0xF3, 0xF4, 0xF6)
            : Color.FromArgb(0x11, 0x18, 0x27);
        int darkMode = theme == AppTheme.Dark ? 1 : 0;

        try
        {
            SetDwmThemeAttribute(form, DWMWA_USE_IMMERSIVE_DARK_MODE, darkMode);
            SetDwmThemeAttribute(form, DWMWA_CAPTION_COLOR, ColorTranslator.ToWin32(caption));
            SetDwmThemeAttribute(form, DWMWA_TEXT_COLOR, ColorTranslator.ToWin32(text));
        }
        catch (DllNotFoundException ex)
        {
            _dwmThemeUnavailable = true;
            LogDwmThemeFallback(ex.Message);
        }
        catch (EntryPointNotFoundException ex)
        {
            _dwmThemeUnavailable = true;
            LogDwmThemeFallback(ex.Message);
        }
    }

    private static void SetDwmThemeAttribute(Form form, int attribute, int value)
    {
        int result = DwmSetWindowAttribute(form.Handle, attribute, ref value, sizeof(int));
        if (result < 0 && !_dwmThemeWarningLogged)
        {
            _dwmThemeWarningLogged = true;
            Log("Windows did not support one or more native title-bar theme attributes; the standard title bar will be used where unsupported (HRESULT 0x" +
                result.ToString("X8", CultureInfo.InvariantCulture) + ").");
        }
    }

    private static void LogDwmThemeFallback(string reason)
    {
        if (_dwmThemeWarningLogged) return;
        _dwmThemeWarningLogged = true;
        Log("Native title-bar theme synchronization is unavailable; using the Windows default: " + reason);
    }

    internal static GraphicsPath CreateRoundedPath(Rectangle rect, int radius)
    {
        GraphicsPath path = new GraphicsPath();
        int d = radius * 2;
        if (d > rect.Width) d = rect.Width;
        if (d > rect.Height) d = rect.Height;
        if (d <= 0)
        {
            path.AddRectangle(rect);
            return path;
        }

        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    [STAThread]
    static void Main(string[] args)
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        try { Ar = File.ReadAllText(DataFile("lang.txt")) == "ar"; } catch { }
        ThemeManager.Current = LoadThemePreference();

        DemoMode = args.Length == 1 && args[0] == "--demo";

        if (args.Length > 0 && !DemoMode)
        {
            if (args[0] == "--apply-update")
            {
                ApplyUpdate(args);
                return;
            }

            if (args[0] == "--confirm-update" && args.Length == 2)
            {
                string confirmationPath = Path.GetFullPath(args[1]);
                string tempRoot = Path.GetFullPath(Path.GetTempPath())
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (!confirmationPath.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase) ||
                    !Path.GetFileName(confirmationPath).StartsWith("HitiUpdateReady-", StringComparison.OrdinalIgnoreCase))
                {
                    Msg("Invalid update confirmation request.", "HiTi Card Printer", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                _updateConfirmationPath = confirmationPath;
                Elevated = IsAdministrator();
            }
            else
            {
                Elevated = IsAdministrator();
                if (args[0] == "--driver") InstallEmbeddedDriver(null);
                else if (args[0] == "--card") InstallEmbeddedCardDesiree(null);
                else if (args[0] == "--setup") InstallSelf();
                else if (args[0] == "--uninstall") UninstallSelf();
                return;
            }
        }

        bool first;
        System.Threading.Mutex mutex = new System.Threading.Mutex(true, "Local\\SentafeHitiSetting" + (DemoMode ? "Demo" : ""), out first);
        if (!first)
        {
            Process me = Process.GetCurrentProcess();
            foreach (Process other in Process.GetProcessesByName(me.ProcessName))
                if (other.Id != me.Id && other.MainWindowHandle != IntPtr.Zero)
                {
                    ShowWindow(other.MainWindowHandle, 9);
                    SetForegroundWindow(other.MainWindowHandle);
                }
            Msg(T("The program is already open.", "البرنامج مفتوح بالفعل."));
            return;
        }

        try
        {
            List<PrinterInfo> printers = null;
            RunBusy(null, T("Searching for HiTi printers...", "جاري البحث عن الطابعات..."), () => printers = GetHitiPrinters());
            Application.Run(new MainForm(printers));
        }
        catch (Exception ex)
        {
            MessageBox.Show("Error: " + ex.Message, "HiTi Card Printer", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        GC.KeepAlive(mutex);
    }

    // Runs slow work off the UI thread while showing a progress window.
    static void RunBusy(Form owner, string message, Action work)
    {
        Exception error = null;
        bool done = false;

        using (Form dlg = new Form())
        using (BackgroundWorker worker = new BackgroundWorker())
        {
            dlg.Text = "HiTi Card Printer";
            dlg.ClientSize = new Size(360, 86);
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.ControlBox = false;
            dlg.ShowInTaskbar = owner == null;
            dlg.StartPosition = owner == null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
            dlg.Icon = LoadAppIcon();

            dlg.Controls.Add(new Label { Text = message, Location = new Point(16, 14), Size = new Size(328, 24), TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 9.5f) });
            dlg.Controls.Add(new MarqueeBar { Location = new Point(16, 48), Size = new Size(328, 10) });

            dlg.HandleCreated += (s, e) => { ApplyRoundedWindow(dlg); ApplyTitleBarTheme(dlg, ThemeManager.Current); };
            ThemeManager.ApplyForm(dlg);
            worker.DoWork += (s, e) => work();
            worker.RunWorkerCompleted += (s, e) => { error = e.Error; done = true; dlg.Close(); };
            dlg.Shown += (s, e) => worker.RunWorkerAsync();
            dlg.FormClosing += (s, e) => { if (!done) e.Cancel = true; };
            ScaleDialog(dlg);
            dlg.ShowDialog(owner);
        }

        if (error != null) throw new InvalidOperationException(error.Message, error);
    }

}