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

partial class Program
{
    static bool IsCs2Model(string value)
    {
        return !string.IsNullOrEmpty(value) &&
               System.Text.RegularExpressions.Regex.IsMatch(value, @"HiTi.*CS[- ]?2\d\d", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }

    // Win32_PrintJob.Name is "PrinterName, JobId": match this printer only.
    static string BuildJobsQuery(string printerName)
    {
        string escaped = printerName.Replace("\\", "\\\\").Replace("'", "\\'")
            .Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]");
        return "SELECT * FROM Win32_PrintJob WHERE Name LIKE '" + escaped + ", %'";
    }

    static string GetDefaultPrinterName()
    {
        try
        {
            PrinterSettings settings = new PrinterSettings();
            return settings.PrinterName ?? "";
        }
        catch { return ""; }
    }

    static string GetSpoolerStatus()
    {
        try
        {
            using (ServiceController sc = new ServiceController("Spooler"))
                return sc.Status.ToString();
        }
        catch { return "Unknown"; }
    }

    static int? GetPrinterJobCount(string printerName)
    {
        try
        {
            string q = BuildJobsQuery(printerName);
            using (var s = new ManagementObjectSearcher(q))
            {
                int count = 0;
                foreach (ManagementObject job in s.Get()) count++;
                return count;
            }
        }
        catch (Exception ex)
        {
            Log("Could not read jobs for " + printerName + ": " + ex.Message);
            return null;
        }
    }

    static string NormalizePrinterIdentifier(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        StringBuilder normalized = new StringBuilder(value.Length);
        foreach (char c in value)
            if (char.IsLetterOrDigit(c)) normalized.Append(char.ToUpperInvariant(c));
        return normalized.ToString();
    }

    static List<UsbPrinterDevice> GetHiTiUsbDevices()
    {
        try
        {
            using (var searcher = new ManagementObjectSearcher(
                "SELECT Name, DeviceID, Status FROM Win32_PnPEntity WHERE DeviceID LIKE '%VID[_]0D16%' OR DeviceID LIKE '%HiTi%'"))
            {
                List<UsbPrinterDevice> devices = new List<UsbPrinterDevice>();
                foreach (ManagementObject dev in searcher.Get())
                {
                    devices.Add(new UsbPrinterDevice
                    {
                        Name = dev["Name"] != null ? dev["Name"].ToString() : "",
                        DeviceId = dev["DeviceID"] != null ? dev["DeviceID"].ToString() : "",
                        Status = dev["Status"] != null ? dev["Status"].ToString() : ""
                    });
                }
                return devices;
            }
        }
        catch (Exception ex)
        {
            Log("Could not enumerate HiTi USB devices: " + ex.Message);
            return null;
        }
    }

    static bool? GetUsbStatusForPrinter(string printerName, string driverName, string portName, List<UsbPrinterDevice> devices)
    {
        if (string.IsNullOrEmpty(portName) || !portName.StartsWith("USB", StringComparison.OrdinalIgnoreCase)) return null;
        if (devices == null) return null;
        if (devices.Count == 0) return false;

        string printerKey = NormalizePrinterIdentifier(printerName);
        string driverKey = NormalizePrinterIdentifier(driverName);
        int matches = 0;
        bool hasKnownStatus = false;

        foreach (UsbPrinterDevice device in devices)
        {
            string deviceName = NormalizePrinterIdentifier(device.Name);
            string deviceId = NormalizePrinterIdentifier(device.DeviceId);
            bool matchesPrinter =
                (printerKey.Length >= 7 && (deviceName.Contains(printerKey) || deviceId.Contains(printerKey))) ||
                (driverKey.Length >= 7 && (deviceName.Contains(driverKey) || deviceId.Contains(driverKey)));
            if (!matchesPrinter) continue;

            matches++;
            if (string.Equals(device.Status, "OK", StringComparison.OrdinalIgnoreCase))
                return true;
            if (!string.IsNullOrEmpty(device.Status) &&
                !string.Equals(device.Status, "Unknown", StringComparison.OrdinalIgnoreCase))
                hasKnownStatus = true;
        }

        return matches > 0 && hasKnownStatus ? (bool?)false : null;
    }

    static bool IsPrinterOfflineNative(string printerName, bool wmiOffline, out uint spoolStatus)
    {
        spoolStatus = 0;
        if (wmiOffline) return true;

        IntPtr hPrinter;
        if (!OpenPrinter(printerName, out hPrinter, IntPtr.Zero))
            return true;

        try
        {
            int needed = 0;
            GetPrinter(hPrinter, 2, IntPtr.Zero, 0, out needed);
            if (needed <= 0) return wmiOffline;

            IntPtr buf = Marshal.AllocHGlobal(needed);
            try
            {
                if (GetPrinter(hPrinter, 2, buf, needed, out needed))
                {
                    PRINTER_INFO_2 info = (PRINTER_INFO_2)Marshal.PtrToStructure(buf, typeof(PRINTER_INFO_2));
                    spoolStatus = info.Status;
                    const uint PRINTER_STATUS_OFFLINE = 0x00000080;
                    const uint PRINTER_ATTRIBUTE_WORK_OFFLINE = 0x00000400;
                    if ((info.Status & PRINTER_STATUS_OFFLINE) != 0) return true;
                    if ((info.Attributes & PRINTER_ATTRIBUTE_WORK_OFFLINE) != 0) return true;
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
        finally { ClosePrinter(hPrinter); }
        return false;
    }

    static List<PrinterInfo> GetHitiPrinters()
    {
        string defaultName = GetDefaultPrinterName();
        List<PrinterInfo> printers = new List<PrinterInfo>();
        List<UsbPrinterDevice> usbDevices = GetHiTiUsbDevices();

        using (var searcher = new ManagementObjectSearcher("SELECT Name, PortName, DriverName, WorkOffline, PrinterStatus, PrinterState FROM Win32_Printer"))
        {
            foreach (ManagementObject printer in searcher.Get())
            {
                string name = printer["Name"] != null ? printer["Name"].ToString() : "";
                string portName = printer["PortName"] != null ? printer["PortName"].ToString() : "";
                string driverName = printer["DriverName"] != null ? printer["DriverName"].ToString() : "";

                // Only CS-2xx: a healthy queue uses a HiTi CS-2xx driver (the queue may be renamed).
                // A queue still named "HiTi CS-2..." with another driver is an incomplete install.
                bool driverIsCs2 = IsCs2Model(driverName);
                if (!driverIsCs2 && !IsCs2Model(name)) continue;
                bool isIncompleteCardPrinter = !driverIsCs2;

                bool workOffline = printer["WorkOffline"] != null && Convert.ToBoolean(printer["WorkOffline"]);
                int statusCode = printer["PrinterStatus"] != null ? Convert.ToInt32(printer["PrinterStatus"]) : 0;
                int stateCode = printer["PrinterState"] != null ? Convert.ToInt32(printer["PrinterState"]) : 0;

                bool wmiOffline = workOffline || statusCode == 7 || (stateCode & 0x00000080) != 0;
                uint spoolStatus;
                bool spoolOffline = IsPrinterOfflineNative(name, wmiOffline, out spoolStatus);

                bool? usbActive = GetUsbStatusForPrinter(name, driverName, portName, usbDevices);
                bool isIncomplete = isIncompleteCardPrinter || string.IsNullOrEmpty(driverName);
                bool isOffline = isIncomplete || spoolOffline || usbActive == false;

                string statusText = isIncomplete ? "Incomplete" : (isOffline ? "Offline" : "Online");
                bool isDefault = !string.IsNullOrEmpty(defaultName) &&
                                 string.Equals(name, defaultName, StringComparison.OrdinalIgnoreCase);

                printers.Add(new PrinterInfo
                {
                    Name = name,
                    PortName = portName,
                    DriverName = driverName,
                    StatusText = statusText,
                    IsOffline = isOffline,
                    IsDefault = isDefault,
                    IsIncompleteDriver = isIncomplete,
                    JobCount = GetPrinterJobCount(name),
                    WmiStatusCode = statusCode,
                    WmiStateCode = stateCode,
                    SpoolStatusCode = spoolStatus,
                    UsbActive = usbActive
                });
            }
        }

        ReadRibbonLevels(printers);
        if (DemoMode) AddDemoPrinters(printers);

        printers.Sort((a, b) =>
        {
            if (a.IsOffline != b.IsOffline) return a.IsOffline ? 1 : -1;
            if (a.IsDefault != b.IsDefault) return a.IsDefault ? -1 : 1;
            return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        });

        return printers;
    }

    // true/false = a CS-2xx driver is/isn't installed in Windows; null = could not tell.
    static bool? IsDriverInstalled()
    {
        try
        {
            string path = @"SYSTEM\CurrentControlSet\Control\Print\Environments\" +
                (Environment.Is64BitOperatingSystem ? "Windows x64" : "Windows NT x86") + @"\Drivers";
            using (var drivers = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(path))
            {
                if (drivers == null) return null;
                foreach (string version in drivers.GetSubKeyNames())
                    using (var key = drivers.OpenSubKey(version))
                        foreach (string name in key.GetSubKeyNames())
                            if (IsCs2Model(name)) return true;
                return false;
            }
        }
        catch (Exception ex)
        {
            Log("Could not check the printer driver: " + ex.Message);
            return null;
        }
    }

    static string BuildQuickDiagnostic(PrinterInfo p)
    {
        bool? driver = IsDriverInstalled();
        if (driver == false)
            return T("HiTi driver is not installed. Install it first.", "تعريف HiTi غير مثبت. لازم تثبته الأول.");
        if (p == null && driver == true)
            return T("Driver installed. Connect the printer and turn it on.", "التعريف مثبت. وصّل الطابعة وشغّلها.");
        if (p == null)
            return T("No HiTi CS-2 printer found: check USB cable and driver.", "لا توجد طابعة HiTi: راجع الكابل والتعريف.");
        if (p.IsIncompleteDriver)
            return T("Incomplete driver: unplug USB then click Install Driver.", "التعريف ناقص: افصل USB ثم اضغط تثبيت التعريف.");
        if (p.IsOffline)
            return p.UsbActive == false
                ? T("Not connected: check the power, then the USB cable.", "غير متصلة: تأكد من الكهرباء، ثم كابل USB.")
                : T("Offline: check USB and power, or use Auto Fix.", "الطابعة غير متصلة: راجع الكهرباء أو اضغط إصلاح تلقائي.");
        if (p.JobCount.HasValue && p.JobCount.Value > 0)
            return T("Queued jobs: ", "أوامر معلقة: ") + p.JobCount.Value;
        if (!p.JobCount.HasValue)
            return T("Could not read the print queue status.", "تعذر قراءة حالة قائمة الطباعة.");
        if (!string.IsNullOrEmpty(p.PortName) &&
            p.PortName.StartsWith("USB", StringComparison.OrdinalIgnoreCase) &&
            !p.UsbActive.HasValue)
            return T("USB status is unknown; check the printer in Windows.", "حالة اتصال USB غير معروفة؛ راجع حالة الطابعة في Windows.");
        return T("Ready.", "الطابعة جاهزة.");
    }

    static bool HasUnknownDiagnostic(PrinterInfo printer)
    {
        return printer != null &&
            (!printer.JobCount.HasValue ||
             (!string.IsNullOrEmpty(printer.PortName) &&
              printer.PortName.StartsWith("USB", StringComparison.OrdinalIgnoreCase) &&
              !printer.UsbActive.HasValue));
    }

    static string FormatJobCount(int? count)
    {
        return count.HasValue
            ? count.Value.ToString(CultureInfo.InvariantCulture)
            : T("Unknown", "غير معروف");
    }

    static string FormatUsbStatus(PrinterInfo printer)
    {
        if (printer == null || string.IsNullOrEmpty(printer.PortName) ||
            !printer.PortName.StartsWith("USB", StringComparison.OrdinalIgnoreCase))
            return "N/A";
        if (!printer.UsbActive.HasValue) return "Unknown";
        return printer.UsbActive.Value ? "Connected" : "Disconnected";
    }

    static void RunCleaningTool(Form owner, PrinterInfo printer)
    {
        if (printer != null && printer.IsOffline)
        {
            bool ok = ConfirmRtlDialog(
                owner,
                T("Cleaning", "تنبيه التنظيف"),
                !Ar ? new string[] { "The printer appears to be offline.", "Run the cleaning tool anyway?" } : new string[]
                {
                    "الطابعة تبدو " + Lrm + "Offline" + Rlm + " حالياً.",
                    "هل تريد محاولة تشغيل أداة التنظيف على أي حال؟"
                },
                T("Run", "تشغيل"),
                "إلغاء"
            );
            if (!ok) return;
        }

        string localToolDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"SentafeTech\HitiSetting\Tool");
        string legacyTempToolDir = Path.Combine(Path.GetTempPath(), @"SentafeTech\HitiSetting\Tool");
        string[] candidatePaths =
        {
            Path.Combine(CleaningToolDirectoryFor(Application.ExecutablePath), "CleanKit.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"HiTi\CS2xx\Tool\CleanKit.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"HiTi\CS2xx\Tool\CleanKit.exe"),
            Path.Combine(localToolDir, @"CS2xx\Tool\CleanKit.exe"),
            Path.Combine(legacyTempToolDir, @"CS2xx\Tool\CleanKit.exe")
        };

        foreach (string path in candidatePaths)
        {
            if (File.Exists(path))
            {
                Process.Start(new ProcessStartInfo(path) { WorkingDirectory = Path.GetDirectoryName(path), UseShellExecute = true });
                return;
            }
        }

        try
        {
            RunBusy(owner, T("Preparing cleaning tool...", "جاري تجهيز أداة التنظيف..."), () => ExtractPackage(DriverResourceName, localToolDir));

            string extractedExe = Path.Combine(localToolDir, @"CS2xx\Tool\CleanKit.exe");
            if (!File.Exists(extractedExe))
                throw new FileNotFoundException("CleanKit.exe was not found after preparing the cleaning tool.");
            Process.Start(new ProcessStartInfo(extractedExe) { WorkingDirectory = Path.GetDirectoryName(extractedExe), UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log("Could not prepare cleaning tool: " + ex.Message);
            Msg(T("Could not open the cleaning tool:\n", "تعذر تشغيل أداة التنظيف:\n") + ex.Message,
                "HiTi Card Printer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    static void SetDefaultPrinter(PrinterInfo printer)
    {
        if (printer == null) return;
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo("rundll32.exe", "printui.dll,PrintUIEntry /y /n \"" + printer.Name + "\"");
            psi.UseShellExecute = false;
            Process p = Process.Start(psi);
            if (p != null) p.WaitForExit(5000);
            if (string.Equals(GetDefaultPrinterName(), printer.Name, StringComparison.OrdinalIgnoreCase))
                Msg(T("Default printer set.", "تم تعيين الطابعة الافتراضية."));
            else
                Msg(T("Windows did not change the default printer.", "ويندوز لم يغير الطابعة الافتراضية."));
        }
        catch (Exception ex)
        {
            Msg(T("Could not set default printer:\n", "تعذر تعيين الطابعة الافتراضية:\n") + ex.Message, T("Set Default", "الطابعة الافتراضية"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    static void CancelAllJobs(PrinterInfo printer)
    {
        if (printer == null) return;
        DialogResult confirm = Msg(
            T("Delete all queued jobs for \"", "مسح كل أوامر الطباعة للطابعة: \"") + printer.Name + "\"?",
            T("Cancel Jobs", "إلغاء مهام الطباعة"), MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes) return;

        int removed = 0;
        try
        {
            RunBusy(Form.ActiveForm, T("Cancelling jobs...", "جاري إلغاء مهام الطباعة..."), () =>
            {
                using (var searcher = new ManagementObjectSearcher(BuildJobsQuery(printer.Name)))
                {
                    foreach (ManagementObject job in searcher.Get()) { job.Delete(); removed++; }
                }
            });
            Msg(T("Removed ", "تم مسح ") + removed + T(" queued job(s) for \"", " أمر من طابعة \"") + printer.Name + "\".", T("Cancel Jobs", "إلغاء مهام الطباعة"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            Msg(T("Could not cancel jobs:\n", "تعذر مسح الأوامر:\n") + ex.Message, T("Cancel Jobs", "إلغاء مهام الطباعة"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    static void OpenPreferences(PrinterInfo printer)
    {
        if (printer == null) return;
        if (printer.IsOffline)
        {
            DialogResult res = Msg(
                T("Printer \"", "الطابعة \"") + printer.Name + T("\" appears Offline or Incomplete.\nOpen Printing Preferences anyway?", "\" غير متصلة أو تعريفها ناقص.\nهل تريد فتح الإعدادات؟"),
                T("Offline Warning", "الطابعة غير متصلة"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning
            );
            if (res != DialogResult.Yes) return;
        }
        Process.Start("rundll32.exe", "printui.dll,PrintUIEntry /e /n \"" + printer.Name + "\"");
    }

    static void OpenPrintQueue(string printerName)
    {
        if (string.IsNullOrEmpty(printerName)) return;
        Process.Start("rundll32.exe", "printui.dll,PrintUIEntry /o /n \"" + printerName + "\"");
    }

    static void PrintTestPage(PrinterInfo printer)
    {
        if (printer == null) return;
        if (printer.IsOffline)
        {
            DialogResult res = Msg(
                T("Printer \"", "الطابعة \"") + printer.Name + T("\" is Offline or Incomplete.\nSend test page anyway?", "\" غير متصلة أو تعريفها ناقص.\nهل تريد إرسال صفحة الاختبار؟"),
                T("Offline Test Page", "صفحة اختبار"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning
            );
            if (res != DialogResult.Yes) return;
        }
        Process.Start("rundll32.exe", "printui.dll,PrintUIEntry /k /n \"" + printer.Name + "\"");
    }

    static void RestartPrintSpooler()
    {
        DialogResult confirm = Msg(
            T("This restarts Print Spooler for all printers. Queued jobs will be preserved, but active printing may be interrupted.\nAdministrator approval may be required.\nContinue?", "سيتم إعادة تشغيل خدمة الطباعة لكل الطابعات مع الحفاظ على الأوامر المعلقة، وقد تتوقف الطباعة الجارية مؤقتاً.\nقد تحتاج صلاحيات المدير.\nهل تريد المتابعة؟"),
            T("Restart Print Service", "إعادة تشغيل الطباعة"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning
        );
        if (confirm != DialogResult.Yes) return;

        try
        {
            ProcessStartInfo psi = new ProcessStartInfo(SystemExe("cmd.exe"),
                "/c net stop spooler /y & net start spooler")
            { Verb = "runas", UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden };

            bool ok = false;
            using (Process p = Process.Start(psi))
            {
                RunBusy(Form.ActiveForm, T("Restarting Print Spooler...", "جاري إعادة تشغيل خدمة الطباعة..."), () =>
                {
                    ok = p.WaitForExit(60000) && p.ExitCode == 0;
                });
            }

            if (ok && GetSpoolerStatus() == "Running")
                Msg(T("Print Spooler restarted successfully.", "تمت إعادة تشغيل خدمة الطباعة بنجاح."), T("Restart Print Service", "إعادة تشغيل الطباعة"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            else
                Msg(T("Could not restart Print Spooler. Queued jobs were not deleted; check administrator permissions and try again.", "تعذرت إعادة تشغيل خدمة الطباعة. لم يتم حذف الأوامر المعلقة؛ راجع صلاحيات المسؤول وحاول مرة أخرى."), T("Restart Print Service", "إعادة تشغيل الطباعة"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (Exception ex)
        {
            Msg(T("Could not restart Print Spooler:\n", "تعذر إعادة تشغيل خدمة الطباعة:\n") + ex.Message, T("Restart Print Service", "إعادة تشغيل الطباعة"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    static void AutoFix(Form owner, PrinterInfo p)
    {
        try
        {
            string result;
            if (GetSpoolerStatus() != "Running")
            {
                RestartPrintSpooler();
                result = T("Spooler was stopped. Status now: ", "خدمة الطباعة كانت واقفة. حالتها الآن: ") + GetSpoolerStatus();
            }
            else if (p == null || p.IsIncompleteDriver)
                result = T("Driver is missing or incomplete. Use Install Driver.", "التعريف ناقص أو غير مثبت. استخدم زر تثبيت التعريف.");
            else if (p.UsbActive == false)
                result = T("USB not detected. Check the cable and power.", "الطابعة غير متصلة. راجع كابل USB والكهرباء.");
            else if (p.IsOffline)
            {
                RunBusy(owner, T("Fixing...", "جاري الإصلاح..."), () =>
                {
                    using (var q = new ManagementObjectSearcher("SELECT * FROM Win32_Printer"))
                        foreach (ManagementObject m in q.Get())
                            if (string.Equals(m["Name"] as string, p.Name, StringComparison.OrdinalIgnoreCase))
                            {
                                m["WorkOffline"] = false;
                                m.Put();
                            }
                });
                uint st;
                result = IsPrinterOfflineNative(p.Name, false, out st)
                    ? T("Still offline. Restart the printer.", "الطابعة ما زالت غير متصلة. أعد تشغيلها.")
                    : T("Offline mode cleared.", "تم إلغاء وضع عدم الاتصال.");
            }
            else if (!p.JobCount.HasValue)
                result = T("Could not read the printer queue. Refresh and try again.", "تعذر قراءة قائمة الطباعة. حدّث الحالة وحاول مرة أخرى.");
            else if (p.JobCount.Value > 0)
            {
                CancelAllJobs(p);
                return;
            }
            else result = T("No problem found.", "لا توجد مشكلة ظاهرة.");
            Log("AutoFix: " + result);
            Msg(result);
        }
        catch (Exception ex) { Log("AutoFix failed: " + ex.Message); Msg(ex.Message); }
    }

    static void ShowCleaningGuide(Form owner, string printerName)
    {
        ConfirmRtlDialog(
            owner,
            T("Cleaning Guide - ", "دليل التنظيف - ") + printerName,
            !Ar ? new string[] { "1. Make sure no print job is active or queued.", "2. Load a new ribbon and wait for Printer Ready.", "3. Open Settings, then Tool, then Cleaning Tool.", "4. Open the cover, remove the ribbon, insert the cleaning card, click Next." } : new string[]
            {
                "1. تأكد من عدم وجود أي أمر طباعة جارٍ أو معلق.",
                "2. ركّب الريبون الجديد وتأكد أن شاشة الطابعة تعرض " + Lrm + "Printer Ready" + Rlm + ".",
                "3. من " + Lrm + "Settings" + Rlm + " ادخل إلى " + Lrm + "Tool" + Rlm + " ثم " + Lrm + "Cleaning Tool" + Rlm + ".",
                "4. افتح الغطاء وأزل الريبون ثم ضع كارت التنظيف واتبع " + Lrm + "Next" + Rlm + "."
            },
            "حسناً",
            null
        );
    }

    static void SaveReport(Form owner)
    {
        try
        {
            string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                "HiTi_Report_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".txt");
            RunBusy(owner, T("Collecting report...", "جاري تجهيز التقرير..."), () =>
            {
                StringBuilder r = new StringBuilder();
                r.AppendLine("App: " + Application.ProductVersion);
                r.AppendLine("Windows: " + Environment.OSVersion + (Environment.Is64BitOperatingSystem ? " x64" : " x86"));
                r.AppendLine("Spooler: " + GetSpoolerStatus());
                foreach (PrinterInfo p in GetHitiPrinters())
                    r.AppendLine(p.Name + " | " + p.PortName + " | " + p.DriverName + " | " + p.StatusText +
                        " | USB=" + FormatUsbStatus(p) + " | Jobs=" + FormatJobCount(p.JobCount));
                r.AppendLine("--- Log ---");
                if (File.Exists(DataFile("log.txt")))
                {
                    string[] lines = File.ReadAllLines(DataFile("log.txt"), Encoding.UTF8);
                    for (int i = Math.Max(0, lines.Length - 60); i < lines.Length; i++) r.AppendLine(lines[i]);
                }
                File.WriteAllText(file, r.ToString(), Encoding.UTF8);
            });
            if (Msg(T("Report saved on Desktop. Send it on WhatsApp?", "التقرير اتحفظ على سطح المكتب. هل تريد إرساله على واتساب؟") + "\n" + Path.GetFileName(file),
                    "HiTi Card Printer", MessageBoxButtons.YesNo) == DialogResult.Yes)
            {
                Process.Start("https://wa.me/" + SupportPhone + "?text=" + Uri.EscapeDataString(T("HiTi support report", "تقرير دعم طابعة HiTi")));
                Process.Start("explorer.exe", "/select,\"" + file + "\"");
            }
        }
        catch (Exception ex) { Msg(ex.Message); }
    }
}
