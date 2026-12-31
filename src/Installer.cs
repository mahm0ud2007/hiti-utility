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
    static string CleaningToolDirectoryFor(string executablePath)
    {
        return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(executablePath)), @"HitiCleaningTool\CS2xx\Tool");
    }

    static void CopyDirectory(string sourceDir, string targetDir)
    {
        Directory.CreateDirectory(targetDir);
        foreach (string file in Directory.GetFiles(sourceDir))
            File.Copy(file, Path.Combine(targetDir, Path.GetFileName(file)), true);
        foreach (string directory in Directory.GetDirectories(sourceDir))
            CopyDirectory(directory, Path.Combine(targetDir, Path.GetFileName(directory)));
    }

    static void EnsureCleaningToolFiles(string executablePath)
    {
        EnsureCleaningToolFiles(executablePath, Application.ExecutablePath);
    }

    static void EnsureCleaningToolFiles(string executablePath, string resourceExecutablePath)
    {
        string targetToolDir = CleaningToolDirectoryFor(executablePath);
        if (File.Exists(Path.Combine(targetToolDir, "CleanKit.exe"))) return;

        string localToolDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"SentafeTech\HitiSetting\Tool\CS2xx\Tool");
        string[] sourceDirs =
        {
            CleaningToolDirectoryFor(Application.ExecutablePath),
            localToolDir,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"HiTi\CS2xx\Tool")
        };

        foreach (string sourceDir in sourceDirs)
        {
            if (string.Equals(sourceDir, targetToolDir, StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(Path.Combine(sourceDir, "CleanKit.exe"))) continue;
            CopyDirectory(sourceDir, targetToolDir);
            return;
        }

        string stagingDir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(executablePath)),
            "CleaningTool-" + Guid.NewGuid().ToString("N"));
        try
        {
            ExtractPackage(DriverResourceName, stagingDir, executablePath, resourceExecutablePath);
            string extractedToolDir = Path.Combine(stagingDir, @"CS2xx\Tool");
            if (!File.Exists(Path.Combine(extractedToolDir, "CleanKit.exe")))
                throw new FileNotFoundException("CleanKit.exe was not found in the driver package.");
            CopyDirectory(extractedToolDir, targetToolDir);
        }
        finally
        {
            try { if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, true); }
            catch (Exception ex) { Log("Could not remove cleaning tool staging files: " + ex.Message); }
        }
    }

    static string StartMenuDir()
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "Sentafe HiTi Utility");
    }

    static string DesktopLink()
    {
        return Path.Combine(Environment.GetEnvironmentVariable("PUBLIC"), @"Desktop\HiTi Utility.lnk");
    }

    static void CreateShortcut(string link, string target, string arguments)
    {
        Type shellType = Type.GetTypeFromProgID("WScript.Shell");
        object shell = Activator.CreateInstance(shellType);
        object shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { link });
        shortcut.GetType().InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { target });
        shortcut.GetType().InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, new object[] { arguments });
        shortcut.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
    }

    static void UninstallSelf()
    {
        System.Security.Principal.WindowsPrincipal user = new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent());
        if (!user.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator))
        {
            RunElevated("--uninstall");
            return;
        }

        if (Msg(T("Remove HiTi Utility from this PC? The printer driver and CardDesiree stay installed.",
                  "هل تريد إزالة البرنامج من الجهاز؟ تعريف الطابعة وCardDésirée سيظلان مثبتين."),
                "HITI Card Printer", MessageBoxButtons.YesNo) != DialogResult.Yes) return;

        try
        {
            Process me = Process.GetCurrentProcess();
            foreach (Process other in Process.GetProcessesByName(me.ProcessName))
                if (other.Id != me.Id) { try { other.Kill(); } catch { } }

            if (File.Exists(DesktopLink())) File.Delete(DesktopLink());
            if (Directory.Exists(StartMenuDir())) Directory.Delete(StartMenuDir(), true);
            Microsoft.Win32.Registry.LocalMachine.DeleteSubKeyTree(UninstallKey, false);

            Msg(T("The program was removed.", "تم إلغاء تثبيت البرنامج."));

            // The running exe cannot delete itself, so cmd does it a few seconds after we exit.
            Process.Start(new ProcessStartInfo(SystemExe("cmd.exe"),
                "/c ping 127.0.0.1 -n 4 >nul & rmdir /s /q \"" + ProtectedDir("HitiSetting") + "\" & rmdir /s /q \"" + ProtectedDir("Packages") + "\"")
            { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Environment.SystemDirectory });
            Application.Exit();
        }
        catch (Exception ex) { Msg(ex.Message); }
    }

    static void InstallSelf()
    {
        if (!IsAdministrator())
        {
            RunElevated("--setup");
            return;
        }

        try
        {
            string dir = ProtectedDir("HitiSetting");
            Directory.CreateDirectory(dir);
            string target = Path.Combine(dir, "Hiti Setting.exe");
            File.Copy(Application.ExecutablePath, target, true);
            CachePackages(target, Application.ExecutablePath);
            EnsureCleaningToolFiles(target);

            Directory.CreateDirectory(StartMenuDir());
            CreateShortcut(DesktopLink(), target, "");
            CreateShortcut(Path.Combine(StartMenuDir(), "HiTi Utility.lnk"), target, "");
            CreateShortcut(Path.Combine(StartMenuDir(), "Uninstall HiTi Utility.lnk"), target, "--uninstall");

            using (var key = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(UninstallKey))
            {
                key.SetValue("DisplayName", "HiTi CS-2xx Utility");
                key.SetValue("DisplayVersion", Application.ProductVersion);
                key.SetValue("Publisher", "Sentafe Technology");
                key.SetValue("DisplayIcon", target);
                key.SetValue("UninstallString", "\"" + target + "\" --uninstall");
            }

            Msg(T("Installed. A desktop shortcut was created.", "تم التثبيت وإنشاء اختصار على سطح المكتب."));
        }
        catch (Exception ex) { Msg(ex.Message); }
    }

    static void InstallEmbeddedDriver(Form owner)
    {
        bool confirmed = Elevated || ConfirmRtlDialog(
            owner,
            T("Install driver", "تثبيت تعريف HiTi CS-2"),
            !Ar ? new string[] { "1. Unplug the printer USB cable now.", "2. The driver installs as Administrator.", "3. Then reconnect USB and press Refresh (F5)." } : new string[]
            {
                "1. افصل كابل " + Lrm + "USB" + Rlm + " من الطابعة الآن.",
                "2. سيتم تثبيت التعريف بصلاحيات " + Lrm + "Administrator" + Rlm + " (قد يظهر تأكيد).",
                "3. بعد الانتهاء وصّل الكابل واضغط " + Lrm + "Refresh (F5)" + Rlm + " للتحديث."
            },
            T("Yes, unplugged", "نعم، فصلت الكابل"),
            "إلغاء"
        );
        if (!confirmed) return;
        if (!Elevated) { RunElevated("--driver"); return; }

        string extractDir = ProtectedDir(@"Packages\Driver");
        try
        {
            RunBusy(owner, T("Extracting driver...", "جاري تجهيز التعريف..."), () =>
            {
                if (Directory.Exists(extractDir)) Directory.Delete(extractDir, true);
                ExtractPackage(DriverResourceName, extractDir);
            });

            string setupRel = Environment.Is64BitOperatingSystem ? @"CS2xx\Setup64.exe" : @"CS2xx\Setup32.exe";
            string setupPath = Path.Combine(extractDir, setupRel);
            if (!File.Exists(setupPath)) setupPath = Path.Combine(extractDir, @"CS2xx\Setup.exe");

            if (!File.Exists(setupPath))
            {
                ConfirmRtlDialog(owner, "حزمة التعريف", !Ar ? new string[] { "The driver package setup could not be found." } : new string[] { "تعذر العثور على ملف " + Lrm + "Setup" + Rlm + " داخل حزمة التعريف." }, "حسناً", null);
                return;
            }

            Process.Start(new ProcessStartInfo(setupPath) { Verb = "runas", UseShellExecute = true });
            ConfirmRtlDialog(
                owner,
                "الخطوة التالية",
                !Ar ? new string[] { "Setup wizard started. When it finishes, connect USB and press F5." } : new string[]
                {
                    "تم تشغيل معالج تثبيت تعريف " + Lrm + "HiTi CS-2" + Rlm + ".",
                    "بعد انتهاء التثبيت، وصّل كابل " + Lrm + "USB" + Rlm + " وشغّل الطابعة ثم اضغط " + Lrm + "Refresh (F5)" + Rlm + "."
                },
                "حسناً",
                null
            );
        }
        catch (Exception ex)
        {
            ConfirmRtlDialog(owner, "خطأ في تثبيت التعريف", !Ar ? new string[] { "Could not start the driver installation:", ErrorText(ex) } : new string[] { "تعذر بدء تثبيت التعريف:", ErrorText(ex) }, "حسناً", null);
        }
    }

    static void InstallEmbeddedCardDesiree(Form owner)
    {
        bool confirmed = Elevated || ConfirmRtlDialog(
            owner,
            T("Install CardDesiree", "تثبيت CardDésirée CS"),
            !Ar ? new string[] { "1. The CardDesiree CS setup wizard will start.", "2. Accept the Administrator prompt.", "3. Follow the wizard to the end." } : new string[]
            {
                "1. سيتم تجهيز برنامج " + Lrm + "CardDésirée CS" + Rlm + " وتشغيل معالج التثبيت.",
                "2. وافق على صلاحيات " + Lrm + "Administrator" + Rlm + " إذا ظهرت.",
                "3. اتبع خطوات المعالج حتى النهاية."
            },
            T("Install now", "تثبيت الآن"),
            "إلغاء"
        );
        if (!confirmed) return;
        if (!Elevated) { RunElevated("--card"); return; }

        string extractDir = ProtectedDir(@"Packages\CardDesiree");
        try
        {
            RunBusy(owner, T("Extracting CardDesiree...", "جاري تجهيز CardDésirée..."), () =>
            {
                if (Directory.Exists(extractDir)) Directory.Delete(extractDir, true);
                ExtractPackage(CardDesireeResourceName, extractDir);
            });

            string setupPath = Path.Combine(extractDir, "setup.exe");
            if (!File.Exists(setupPath))
            {
                ConfirmRtlDialog(owner, "ملف التثبيت", !Ar ? new string[] { "setup.exe was not found in the package." } : new string[] { "تعذر العثور على " + Lrm + "setup.exe" + Rlm + " داخل حزمة التثبيت." }, "حسناً", null);
                return;
            }

            Process.Start(new ProcessStartInfo(setupPath) { WorkingDirectory = extractDir, Verb = "runas", UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ConfirmRtlDialog(owner, "خطأ في التثبيت", !Ar ? new string[] { "Could not start the installation:", ErrorText(ex) } : new string[] { "تعذر بدء تثبيت " + Lrm + "CardDésirée CS" + Rlm + ":", ErrorText(ex) }, "حسناً", null);
        }
    }
}
