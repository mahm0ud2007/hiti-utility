using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

partial class Program
{
    // QueryRibbonInfo is exported by the installed HiTi driver (DevIO3u.dll). It is not a documented API:
    // the signature was read from the driver 2.6.26.51 itself. Returns 0 on success.
    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    delegate int QueryRibbonInfoFn(string printerName, out byte extra1, out byte ribbonType, out uint deviceStatus,
        out uint remaining, out byte extra2, out uint extra3, out uint extra4);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
    static extern IntPtr GetProcAddress(IntPtr module, string name);
    [DllImport("kernel32.dll")]
    static extern bool FreeLibrary(IntPtr module);

    static int QueryRibbon(string printerName, out byte type, out uint status, out uint remaining)
    {
        string dll = Path.Combine(Environment.SystemDirectory,
            @"spool\drivers\" + (IntPtr.Size == 8 ? "x64" : "w32x86") + @"\3\DevIO3u.dll");
        const uint LOAD_WITH_ALTERED_SEARCH_PATH = 0x00000008;
        IntPtr module = LoadLibraryEx(dll, IntPtr.Zero, LOAD_WITH_ALTERED_SEARCH_PATH);
        if (module == IntPtr.Zero)
            throw new FileNotFoundException("Could not load " + dll + " (error " + Marshal.GetLastWin32Error() + ")");
        try
        {
            IntPtr address = GetProcAddress(module, "QueryRibbonInfo");
            if (address == IntPtr.Zero) throw new EntryPointNotFoundException("QueryRibbonInfo");
            var query = (QueryRibbonInfoFn)Marshal.GetDelegateForFunctionPointer(address, typeof(QueryRibbonInfoFn));
            byte extra1, extra2;
            uint extra3, extra4;
            return query(printerName, out extra1, out type, out status, out remaining, out extra2, out extra3, out extra4);
        }
        finally { FreeLibrary(module); }
    }

    // Same mapping as the driver's own "Ribbon Status" button. Capacity 0 = unknown type.
    static void DescribeRibbon(byte raw, out string name, out int capacity)
    {
        name = null;
        capacity = 0;
        switch (raw & 0x3F)
        {
            case 0x01: case 0x21: case 0x24: name = "YMCKO"; capacity = 400; break;
            case 0x02: case 0x09: case 0x23: name = "K"; capacity = 1000; break;
            case 0x0B: case 0x27: case 0x28: name = "1/2 YMCKO"; capacity = 560; break;
            case 0x08: case 0x25: case 0x26: name = "YMCKOK"; capacity = 330; break;
            case 0x07: case 0x33: case 0x34: name = "KO"; capacity = 500; break;
            case 0x2F: case 0x30: name = "YMCKFO"; capacity = 165; break;
        }
    }

    static void ShowRibbonStatus(Form owner, PrinterInfo printer)
    {
        if (printer == null || printer.IsOffline) return;
        string title = T("Ribbon Status", "حالة الريبون");
        byte type = 0;
        uint status = 0, remaining = 0;
        int result = -1;
        if (printer.IsDemo)
        {
            title += T(" (Test)", " (تجريبي)");
            type = printer.DemoRibbonType;
            remaining = printer.DemoRemaining;
            result = 0;
        }
        else try
        {
            RunBusy(owner, T("Reading the ribbon...", "جاري قراءة الريبون..."),
                () => result = QueryRibbon(printer.Name, out type, out status, out remaining));
        }
        catch (Exception ex)
        {
            Log("Ribbon query failed: " + ex.Message);
            Msg(T("Could not read the ribbon:\n", "تعذرت قراءة الريبون:\n") + ex.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Log("Ribbon query: result=" + result + " type=0x" + type.ToString("X2") + " status=0x" + status.ToString("X8") + " remaining=" + remaining);

        bool noCount = RibbonCountMissing(status);
        if (result != 0 || noCount)
        {
            Msg(T("Could not read the ribbon. Check the ribbon, the cover and the USB cable.",
                  "تعذرت قراءة الريبون. راجع الريبون والغطاء وكابل USB."), title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (!printer.IsDemo) ForgetRibbonCrash(); // a manual read worked, so automatic reads are safe again
        printer.RibbonRemaining = remaining;
        if (owner != null) owner.Invalidate(true); // repaint the printer list with the new level
        if (!ShowRibbonDialog(owner, title, type, remaining)) return;

        if (printer.IsDemo)
        {
            Msg(T("This is a test printer; sensor correction needs a real one.", "هذه طابعة تجريبية، وتصحيح الحساس يحتاج طابعة حقيقية."));
            return;
        }
        RunRibbonCorrection(owner, printer);
    }

    // Runs HiTi's own ribbon sensor tool, started the same way the driver's Tools tab starts it.
    static void RunRibbonCorrection(Form owner, PrinterInfo printer)
    {
        string localToolDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"SentafeTech\HitiSetting\Tool");
        string[] candidates =
        {
            Path.Combine(CleaningToolDirectoryFor(Application.ExecutablePath), "RbnCal.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"HiTi\CS2xx\Tool\RbnCal.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"HiTi\CS2xx\Tool\RbnCal.exe"),
            Path.Combine(localToolDir, @"CS2xx\Tool\RbnCal.exe")
        };

        try
        {
            string tool = null;
            foreach (string path in candidates)
                if (File.Exists(path)) { tool = path; break; }
            if (tool == null)
            {
                RunBusy(owner, T("Preparing the ribbon sensor tool...", "جاري تجهيز أداة حساس الريبون..."),
                    () => ExtractPackage(DriverResourceName, localToolDir));
                tool = candidates[candidates.Length - 1];
                if (!File.Exists(tool)) throw new FileNotFoundException("RbnCal.exe was not found in the driver package.");
            }
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(tool, "-n\"" + printer.Name + "\"")
            {
                WorkingDirectory = Path.GetDirectoryName(tool),
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Log("Ribbon sensor correction failed to start: " + ex.Message);
            Msg(T("Could not start the ribbon sensor tool:\n", "تعذر تشغيل أداة حساس الريبون:\n") + ex.Message);
        }
    }

    const uint LowRibbon = 20;
    static readonly object RibbonLock = new object();

    static string RibbonFlag() { return DataFile("ribbon-query.flag"); }

    static void ForgetRibbonCrash()
    {
        try { File.Delete(RibbonFlag()); }
        catch (Exception ex) { Log("Could not delete the ribbon flag: " + ex.Message); }
    }

    // Reads the level of every connected, idle printer for the list colours. The driver call is
    // undocumented: a flag file survives a crash inside it, and automatic reads then stay off.
    static void ReadRibbonLevels(List<PrinterInfo> printers)
    {
        lock (RibbonLock)
        {
            foreach (PrinterInfo p in printers)
            {
                if (p.IsOffline || p.IsIncompleteDriver || p.JobCount != 0 || p.PortName == null ||
                    !p.PortName.StartsWith("USB", StringComparison.OrdinalIgnoreCase)) continue;
                if (File.Exists(RibbonFlag())) return;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(RibbonFlag()));
                    File.WriteAllText(RibbonFlag(), p.Name);
                    byte type;
                    uint status, remaining;
                    if (QueryRibbon(p.Name, out type, out status, out remaining) == 0 && !RibbonCountMissing(status))
                        p.RibbonRemaining = remaining;
                }
                catch (Exception ex) { Log("Automatic ribbon read failed: " + ex.Message); }
                ForgetRibbonCrash();
            }
        }
    }

    // With these device states the driver discards the count.
    static bool RibbonCountMissing(uint status)
    {
        return status == 0x80004 || status == 0x80103 || status == 0x804FE || status == 0x806FE || status == 0x808FE;
    }

    static bool ShowRibbonDialog(Form owner, string title, byte type, uint remaining)
    {
        string name;
        int capacity;
        DescribeRibbon(type, out name, out capacity);
        bool known = capacity > 0 && remaining <= capacity;
        bool low = remaining <= LowRibbon;
        ThemePalette palette = ThemeManager.Palette;
        Color level = remaining == 0 ? palette.DangerIndicator : low ? palette.WarningIndicator : palette.SuccessIndicator;

        using (Form dlg = new Form())
        {
            dlg.Text = title;
            dlg.ClientSize = new Size(360, low ? 300 : 270);
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.MaximizeBox = false;
            dlg.MinimizeBox = false;
            dlg.ShowInTaskbar = false;
            dlg.StartPosition = FormStartPosition.CenterParent;
            dlg.Icon = LoadAppIcon();
            dlg.RightToLeft = Ar ? RightToLeft.Yes : RightToLeft.No;
            dlg.RightToLeftLayout = Ar;
            dlg.HandleCreated += (s, e) => { ApplyRoundedWindow(dlg); ApplyTitleBarTheme(dlg, ThemeManager.Current); };

            Label number = new Label { Text = remaining.ToString(), Location = new Point(24, 12), Size = new Size(312, 50), TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 26f, FontStyle.Bold) };
            dlg.Controls.Add(number);
            dlg.Controls.Add(new Label { Text = T("cards remaining", "كارت متبقي"), Location = new Point(24, 62), Size = new Size(312, 24), TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 9.5f) });
            if (known)
                dlg.Controls.Add(new ProgressStrip { Location = new Point(24, 94), Size = new Size(312, 10), FromRight = Ar, Fill = level, Value = (int)(remaining * 100 / (uint)capacity) });

            int y = 116;
            Action<string, string> row = (label, value) =>
            {
                dlg.Controls.Add(new Label { Text = label, Location = new Point(24, y), Size = new Size(156, 28), TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 10f) });
                dlg.Controls.Add(new Label { Text = "\u200E" + value, Location = new Point(180, y), Size = new Size(156, 28), TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 10f, FontStyle.Bold) });
                y += 30;
            };
            row(T("Ribbon type", "نوع الريبون"), name ?? "0x" + type.ToString("X2"));
            if (known)
            {
                row(T("Printed", "المطبوع"), (capacity - remaining).ToString());
                row(T("Full ribbon", "سعة الريبون"), capacity.ToString());
            }

            Label warning = null;
            if (low)
            {
                warning = new Label
                {
                    Text = remaining == 0 ? T("The ribbon is finished. Replace it.", "الريبون خلص. ركّب ريبون جديد.")
                                          : T("About to run out. Get a new ribbon ready.", "الريبون قرب يخلص. جهّز ريبون جديد."),
                    Location = new Point(24, 210), Size = new Size(312, 28), TextAlign = ContentAlignment.MiddleCenter,
                    Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
                };
                dlg.Controls.Add(warning);
            }

            ModernButton ok = new ModernButton { Text = T("OK", "حسنًا"), Location = new Point(226, low ? 250 : 218), Size = new Size(110, 38), DialogResult = DialogResult.OK };
            ok.ApplyPrimaryStyle();
            dlg.Controls.Add(ok);
            ModernButton correct = new ModernButton { Text = T("Correct ribbon sensor", "تصحيح حساس الريبون"), Location = new Point(24, low ? 250 : 218), Size = new Size(190, 38), DialogResult = DialogResult.Retry };
            correct.ApplyNormalStyle();
            dlg.Controls.Add(correct);
            dlg.AcceptButton = ok;
            dlg.CancelButton = ok;

            ThemeManager.ApplyForm(dlg);
            number.ForeColor = level; // after the theme, which sets label colours
            if (warning != null) warning.ForeColor = level;
            ScaleDialog(dlg);
            return dlg.ShowDialog(owner) == DialogResult.Retry;
        }
    }
}
