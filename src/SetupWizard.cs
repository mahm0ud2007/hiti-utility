using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

// Install progress bar that follows the theme and fills from the right in Arabic.
sealed class ProgressStrip : Control
{
    int _value;
    public bool FromRight;
    public Color Fill = Color.FromArgb(59, 130, 246);

    public ProgressStrip()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
    }

    public int Value
    {
        get { return _value; }
        set { _value = Math.Max(0, Math.Min(100, value)); Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        bool dark = ThemeManager.Current == AppTheme.Dark;
        e.Graphics.Clear(dark ? Color.FromArgb(55, 58, 66) : Color.FromArgb(225, 228, 234));
        int filled = Width * _value / 100;
        using (var brush = new SolidBrush(Fill))
            e.Graphics.FillRectangle(brush, FromRight ? Width - filled : 0, 0, filled, Height);
    }
}

partial class Program
{
    static string InstalledExePath()
    {
        return Path.Combine(ProtectedDir("HitiSetting"), "Hiti Setting.exe");
    }

    static void InstallSelf()
    {
        if (!IsAdministrator())
        {
            RunElevated("--setup");
            return;
        }
        ShowSetupWizard();
    }

    // Welcome page (Next) -> progress page -> finished page (opens the installed copy).
    static void ShowSetupWizard()
    {
        bool working = false, installed = false;

        using (Form dlg = new Form())
        {
            dlg.Text = T("HiTi Utility Setup", "تثبيت برنامج HiTi");
            dlg.ClientSize = new Size(520, 250);
            dlg.StartPosition = FormStartPosition.CenterScreen;
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.MaximizeBox = false;
            dlg.MinimizeBox = false;
            dlg.Icon = LoadAppIcon();
            dlg.RightToLeft = Ar ? RightToLeft.Yes : RightToLeft.No;
            dlg.RightToLeftLayout = Ar;
            dlg.HandleCreated += (s, e) => { ApplyRoundedWindow(dlg); ApplyTitleBarTheme(dlg, ThemeManager.Current); };

            Label heading = new Label
            {
                Location = new Point(20, 24), Size = new Size(480, 34),
                Text = T("Install HiTi CS-2xx Utility", "تثبيت برنامج HiTi CS-2xx"),
                TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 13f, FontStyle.Bold)
            };
            Label message = new Label
            {
                Location = new Point(20, 70), Size = new Size(480, 60),
                Text = T("The program will be installed on this PC with a desktop shortcut.\nPress Next to start.",
                         "سيتم تثبيت البرنامج على الجهاز مع اختصار على سطح المكتب.\nاضغط \"التالي\" للبدء."),
                TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 9.5f)
            };
            ProgressStrip bar = new ProgressStrip { Location = new Point(40, 145), Size = new Size(440, 12), Visible = false, FromRight = Ar };

            ModernButton next = new ModernButton { Text = T("Next", "التالي"), Location = new Point(265, 190), Size = new Size(140, 38) };
            next.ApplyPrimaryStyle();
            ModernButton cancel = new ModernButton { Text = T("Cancel", "إلغاء"), Location = new Point(115, 190), Size = new Size(130, 38) };
            cancel.ApplyNormalStyle();
            cancel.Click += (s, e) => dlg.Close();

            Action<int, string> report = (percent, text) =>
                dlg.BeginInvoke(new Action(() => { bar.Value = percent; message.Text = text + "  " + percent + "%"; }));

            next.Click += (s, e) =>
            {
                if (installed)
                {
                    // Through Explorer, so the program does not inherit administrator rights.
                    try { Process.Start("explorer.exe", "\"" + InstalledExePath() + "\""); }
                    catch (Exception ex) { Log("Could not start the installed program: " + ex.Message); }
                    dlg.Close();
                    return;
                }

                working = true;
                next.Enabled = false;
                cancel.Visible = false;
                bar.Visible = true;

                Thread worker = new Thread(() =>
                {
                    Exception error = null;
                    try { InstallFiles(report); }
                    catch (Exception ex) { error = ex; Log("Setup failed: " + ex.Message); }

                    dlg.BeginInvoke(new Action(() =>
                    {
                        working = false;
                        next.Enabled = true;
                        if (error != null)
                        {
                            heading.Text = T("Installation failed", "تعذر التثبيت");
                            message.Text = error.Message;
                            next.Text = T("Try again", "إعادة المحاولة");
                            cancel.Visible = true;
                            return;
                        }
                        installed = true;
                        CloseOtherCopies(null);
                        bar.Value = 100;
                        heading.Text = T("Installation complete", "اكتمل التثبيت");
                        message.Text = T("Press Finish to open the installed program.", "اضغط \"إنهاء\" لفتح البرنامج المثبت.");
                        next.Text = T("Finish", "إنهاء");
                        next.Location = new Point(190, 190);
                    }));
                });
                worker.SetApartmentState(ApartmentState.STA); // shortcuts are created through COM
                worker.IsBackground = true;
                worker.Start();
            };

            dlg.FormClosing += (s, e) => { if (working) e.Cancel = true; };
            dlg.Controls.AddRange(new Control[] { heading, message, bar, next, cancel });
            ThemeManager.ApplyForm(dlg);
            dlg.AcceptButton = next;
            ScaleDialog(dlg);
            dlg.ShowDialog();
        }
    }

    static void InstallFiles(Action<int, string> report)
    {
        string target = InstalledExePath();
        Directory.CreateDirectory(Path.GetDirectoryName(target));

        report(0, T("Preparing...", "جاري التجهيز..."));
        CloseOtherCopies(target); // an installed copy that is open would lock the file

        string source = Application.ExecutablePath;
        if (!string.Equals(Path.GetFullPath(source), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
        {
            using (FileStream input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (FileStream output = File.Create(target))
            {
                byte[] buffer = new byte[1024 * 1024];
                long copied = 0;
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, read);
                    copied += read;
                    report((int)(copied * 60 / input.Length), T("Copying the program...", "جاري نسخ البرنامج..."));
                }
            }
        }

        report(60, T("Saving the setup packages...", "جاري حفظ ملفات التثبيت..."));
        CachePackages(target, source);
        report(75, T("Preparing the cleaning tool...", "جاري تجهيز أداة التنظيف..."));
        EnsureCleaningToolFiles(target);

        report(90, T("Creating shortcuts...", "جاري إنشاء الاختصارات..."));
        Directory.CreateDirectory(StartMenuDir());
        CreateShortcut(DesktopLink(), target, "");
        CreateShortcut(Path.Combine(StartMenuDir(), "HiTi Utility.lnk"), target, "");
        CreateShortcut(Path.Combine(StartMenuDir(), "Uninstall HiTi Utility.lnk"), target, "--uninstall");

        report(95, T("Finishing...", "جاري الإنهاء..."));
        using (var key = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(UninstallKey))
        {
            key.SetValue("DisplayName", "HiTi CS-2xx Utility");
            key.SetValue("DisplayVersion", Application.ProductVersion);
            key.SetValue("Publisher", "Sentafe Technology");
            key.SetValue("DisplayIcon", target);
            key.SetValue("UninstallString", "\"" + target + "\" --uninstall");
        }
    }

    // Closes other running copies of this program. With onlyPath, just the copy running from that file.
    static void CloseOtherCopies(string onlyPath)
    {
        Process me = Process.GetCurrentProcess();
        foreach (string name in new string[] { me.ProcessName, "Hiti Setting", "Hiti.Setting" })
            foreach (Process other in Process.GetProcessesByName(name))
            {
                try
                {
                    if (other.Id == me.Id || other.HasExited) continue;
                    if (onlyPath != null && !string.Equals(other.MainModule.FileName, onlyPath, StringComparison.OrdinalIgnoreCase)) continue;
                    other.CloseMainWindow();
                    if (!other.WaitForExit(3000)) { other.Kill(); other.WaitForExit(3000); }
                }
                catch (Exception ex) { Log("Could not close another copy: " + ex.Message); }
            }
    }
}
