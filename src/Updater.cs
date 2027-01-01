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
    static bool WasUpdateCheckedRecently()
    {
        try
        {
            string path = DataFile("last_update_check.txt");
            DateTime lastCheck;
            if (File.Exists(path) &&
                DateTime.TryParse(File.ReadAllText(path), CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out lastCheck))
            {
                DateTime lastUtc = lastCheck.ToUniversalTime();
                DateTime now = DateTime.UtcNow;
                return lastUtc <= now && now - lastUtc < TimeSpan.FromDays(UpdateCheckIntervalDays);
            }
        }
        catch (Exception ex) { Log("Could not read update check time: " + ex.Message); }
        return false;
    }

    static void SaveUpdateCheckTime()
    {
        try
        {
            string path = DataFile("last_update_check.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
        }
        catch (Exception ex) { Log("Could not save update check time: " + ex.Message); }
    }

    // Short, readable message for network failures instead of the raw .NET exception text.
    static string ErrorText(Exception ex)
    {
        for (Exception e = ex; e != null; e = e.InnerException)
        {
            System.Net.WebException web = e as System.Net.WebException;
            if (web == null) continue;
            if (web.Status == System.Net.WebExceptionStatus.ProtocolError)
                return T("The download server is unavailable. Try again later.", "خادم التحميل غير متاح حالياً. حاول لاحقاً.");
            if (web.InnerException is UnauthorizedAccessException) break;
            return T("No internet connection. Check the network and try again.", "لا يوجد اتصال بالإنترنت. تأكد من الشبكة وحاول مرة أخرى.");
        }
        return ex.Message;
    }

    static void CheckForUpdate(bool manual)
    {
        if (UpdateRepo.Length == 0) return;
        if (_updateCheckInProgress)
        {
            if (manual && !_manualUpdateCheckPending)
            {
                _manualUpdateCheckPending = true;
                Msg(T("An update check is already running. Its result will appear shortly.",
                      "يوجد فحص تحديثات جارٍ بالفعل. ستظهر نتيجته بعد قليل."),
                    "HiTi Card Printer", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            return;
        }
        if (!manual && WasUpdateCheckedRecently()) return;

        _updateCheckInProgress = true;
        if (manual)
        {
            try
            {
                LatestReleaseInfo release = null;
                bool finished = RunCancellable(Form.ActiveForm, T("Checking for updates...", "جاري التحقق من التحديثات..."),
                    8000, () => release = FetchLatestRelease());
                _updateCheckInProgress = false;
                if (finished) HandleLatestRelease(release, true);
            }
            catch (Exception ex)
            {
                _updateCheckInProgress = false;
                Log("Update check failed: " + ex.Message);
                Msg(ErrorText(ex),
                    "HiTi Card Printer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            return;
        }

        BackgroundWorker worker = new BackgroundWorker();
        worker.DoWork += (s, e) => e.Result = FetchLatestRelease();
        worker.RunWorkerCompleted += (s, e) =>
        {
            bool reportResult = _manualUpdateCheckPending;
            _manualUpdateCheckPending = false;
            _updateCheckInProgress = false;
            if (e.Error != null)
            {
                Log("Update check failed: " + e.Error.Message);
                if (reportResult)
                    Msg(ErrorText(e.Error),
                        "HiTi Card Printer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            HandleLatestRelease(e.Result as LatestReleaseInfo, reportResult);
        };
        worker.RunWorkerAsync();
    }

    static LatestReleaseInfo FetchLatestRelease()
    {
        System.Net.ServicePointManager.SecurityProtocol = (System.Net.SecurityProtocolType)3072; // TLS 1.2
        using (System.Net.WebClient web = new System.Net.WebClient())
        {
            web.Headers.Add("User-Agent", "HitiSetting");
            string json = web.DownloadString("https://api.github.com/repos/" + UpdateRepo + "/releases/latest");
            return ParseLatestRelease(json);
        }
    }

    static LatestReleaseInfo ParseLatestRelease(string json)
    {
        var match = System.Text.RegularExpressions.Regex.Match(json, "\"tag_name\"\\s*:\\s*\"v?([0-9.]+)\"");
        if (!match.Success) throw new InvalidDataException("The latest release has an invalid version tag.");

        Dictionary<string, object> release = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
        object assetsValue;
        List<object> assets = new List<object>();
        if (release != null && release.TryGetValue("assets", out assetsValue))
        {
            System.Collections.IEnumerable assetItems = assetsValue as System.Collections.IEnumerable;
            if (assetItems != null)
                foreach (object asset in assetItems) assets.Add(asset);
        }
        LatestReleaseInfo result = new LatestReleaseInfo { VersionText = match.Groups[1].Value };

        foreach (object assetValue in assets)
        {
            Dictionary<string, object> asset = assetValue as Dictionary<string, object>;
            if (asset == null) continue;
            object value;
            string name = asset.TryGetValue("name", out value) ? Convert.ToString(value, CultureInfo.InvariantCulture) : "";
            if (!string.Equals(name, "Hiti.Setting.Update.exe", StringComparison.Ordinal)) continue;

            string downloadUrl = asset.TryGetValue("browser_download_url", out value)
                ? Convert.ToString(value, CultureInfo.InvariantCulture)
                : "";
            string digest = asset.TryGetValue("digest", out value)
                ? Convert.ToString(value, CultureInfo.InvariantCulture)
                : "";
            const string digestPrefix = "sha256:";
            if (digest.StartsWith(digestPrefix, StringComparison.OrdinalIgnoreCase))
                digest = digest.Substring(digestPrefix.Length);

            result.UpdateUrl = downloadUrl;
            result.UpdateSha256 = digest;
            break;
        }
        return result;
    }

    static void HandleLatestRelease(LatestReleaseInfo release, bool manual)
    {
        SaveUpdateCheckTime();
        Version latest;
        Version current;
        if (release == null || !Version.TryParse(release.VersionText, out latest) ||
            !Version.TryParse(Application.ProductVersion, out current))
        {
            Log("Update check returned an invalid version.");
            if (manual)
                Msg(T("The update version could not be read.", "تعذر قراءة رقم إصدار التحديث."),
                    "HiTi Card Printer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (latest <= current)
        {
            if (manual)
                Msg(T("You are using the latest version.", "أنت تستخدم أحدث إصدار."),
                    "HiTi Card Printer", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        Uri updateUri;
        if (string.IsNullOrEmpty(release.UpdateUrl) ||
            !Uri.TryCreate(release.UpdateUrl, UriKind.Absolute, out updateUri) ||
            updateUri.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(updateUri.Host, "github.com", StringComparison.OrdinalIgnoreCase) ||
            !System.Text.RegularExpressions.Regex.IsMatch(release.UpdateSha256 ?? "", "^[0-9a-fA-F]{64}$"))
        {
            Log("The latest release is missing a valid updater asset or SHA-256 digest.");
            if (manual)
                Msg(T("The new release is missing a valid updater file or checksum.", "الإصدار الجديد لا يحتوي على ملف تحديث أو بصمة تحقق صالحة."),
                    "HiTi Card Printer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (Msg(T("A new version is available: ", "يوجد إصدار جديد: ") + latest + "\n" + T("Download and install it now?", "هل تريد تنزيله وتثبيته الآن؟"),
                "HiTi Card Printer", MessageBoxButtons.YesNo) != DialogResult.Yes) return;

        try
        {
            string updatePath = null;
            RunBusy(Form.ActiveForm, T("Downloading update...", "جاري تنزيل التحديث..."), () =>
            {
                string updateDir = Path.Combine(Path.GetTempPath(), "SentafeTech", "HitiSetting");
                Directory.CreateDirectory(updateDir);
                updatePath = Path.Combine(updateDir, "HitiSetting-" + Guid.NewGuid().ToString("N") + ".exe");

                using (System.Net.WebClient web = new System.Net.WebClient())
                {
                    web.Headers.Add("User-Agent", "HitiSetting");
                    web.DownloadFile(release.UpdateUrl, updatePath);
                }

                string actualSha256 = ComputeSha256(updatePath);
                if (!string.Equals(actualSha256, release.UpdateSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The downloaded update SHA-256 does not match the release digest.");

                Version downloaded;
                string fileVersion = FileVersionInfo.GetVersionInfo(updatePath).FileVersion;
                if (!Version.TryParse(fileVersion, out downloaded) || downloaded < latest || downloaded <= current)
                    throw new InvalidDataException("The downloaded update version does not match the published release.");
            });

            string helperDir = Path.Combine(Path.GetTempPath(), "SentafeTech", "HitiSetting");
            string helperPath = Path.Combine(helperDir, "HitiSettingUpdater-" + Guid.NewGuid().ToString("N") + ".exe");
            File.Copy(updatePath, helperPath, true);

            string arguments = "--apply-update " + QuoteArgument(updatePath) + " " +
                QuoteArgument(Application.ExecutablePath) + " " + Process.GetCurrentProcess().Id + " " +
                QuoteArgument(Application.ExecutablePath);
            ProcessStartInfo start = new ProcessStartInfo(helperPath, arguments);
            if (IsAdministrator())
                start.UseShellExecute = false;
            else
            {
                start.UseShellExecute = true;
                start.Verb = "runas";
            }

            Process.Start(start);
            Application.Exit();
        }
        catch (Exception ex)
        {
            Log("Update failed: " + ex.Message);
            Msg(T("The update could not be installed:\n", "تعذر تثبيت التحديث:\n") + ErrorText(ex),
                "HiTi Card Printer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    static string ComputeSha256(string path)
    {
        using (System.Security.Cryptography.SHA256 sha256 = System.Security.Cryptography.SHA256.Create())
        using (FileStream file = File.OpenRead(path))
        {
            byte[] hash = sha256.ComputeHash(file);
            StringBuilder result = new StringBuilder(hash.Length * 2);
            foreach (byte value in hash)
                result.Append(value.ToString("x2", CultureInfo.InvariantCulture));
            return result.ToString();
        }
    }

    static string QuoteArgument(string value)
    {
        return "\"" + value.Replace("\"", "\\\"") + "\"";
    }

    static void ApplyUpdate(string[] args)
    {
        if (args.Length != 5)
        {
            Msg("Invalid update request.", "HiTi Card Printer", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        string updatePath = Path.GetFullPath(args[1]);
        string targetPath = Path.GetFullPath(args[2]);
        string packageSourcePath = Path.GetFullPath(args[4]);
        int parentId;
        if (!int.TryParse(args[3], out parentId) || !File.Exists(updatePath) ||
            !File.Exists(targetPath) || !File.Exists(packageSourcePath) ||
            string.Equals(updatePath, targetPath, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(targetPath, packageSourcePath, StringComparison.OrdinalIgnoreCase))
        {
            Msg("Invalid update package.", "HiTi Card Printer", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        if (!IsAdministrator())
        {
            RunElevated("--apply-update " + QuoteArgument(updatePath) + " " +
                QuoteArgument(targetPath) + " " + parentId + " " + QuoteArgument(packageSourcePath));
            return;
        }

        string stagedPath = targetPath + ".update";
        string backupPath = targetPath + ".previous";
        string confirmationPath = Path.Combine(Path.GetTempPath(),
            "HitiUpdateReady-" + Guid.NewGuid().ToString("N") + ".txt");
        bool replaced = false;
        bool hadOriginal = false;
        try
        {
            try
            {
                using (Process parent = Process.GetProcessById(parentId))
                    if (!parent.WaitForExit(60000))
                        throw new System.TimeoutException("The running application did not close.");
            }
            catch (ArgumentException) { }

            Version current;
            Version downloaded;
            if (!Version.TryParse(FileVersionInfo.GetVersionInfo(targetPath).FileVersion, out current) ||
                !Version.TryParse(FileVersionInfo.GetVersionInfo(updatePath).FileVersion, out downloaded) ||
                downloaded <= current)
                throw new InvalidDataException("The update package is not newer than the installed version.");

            CachePackages(targetPath, packageSourcePath);
            try { EnsureCleaningToolFiles(targetPath, packageSourcePath); }
            catch (Exception ex) { Log("Cleaning tool will be prepared later: " + ex.Message); }
            string targetDir = Path.GetDirectoryName(targetPath);
            Directory.CreateDirectory(targetDir);
            File.Copy(updatePath, stagedPath, true);
            hadOriginal = File.Exists(targetPath);
            if (File.Exists(backupPath)) File.Delete(backupPath);

            if (hadOriginal)
                File.Replace(stagedPath, targetPath, backupPath);
            else
                File.Move(stagedPath, targetPath);
            replaced = true;

            Process updatedProcess = Process.Start(new ProcessStartInfo(
                targetPath, "--confirm-update " + QuoteArgument(confirmationPath))
            {
                WorkingDirectory = targetDir,
                UseShellExecute = true
            });
            if (updatedProcess == null)
                throw new InvalidOperationException("The updated application could not be started.");

            using (updatedProcess)
            {
                if (!WaitForUpdatedAppStartup(updatedProcess, confirmationPath))
                {
                    if (!updatedProcess.HasExited)
                    {
                        replaced = false;
                        throw new System.TimeoutException("The updated application did not confirm startup. The previous version was kept at " + backupPath);
                    }
                    throw new InvalidOperationException("The updated application exited before its window was ready.");
                }
            }

            replaced = false;
            try { if (File.Exists(backupPath)) File.Delete(backupPath); }
            catch (Exception ex) { Log("Could not remove update backup: " + ex.Message); }
            try { if (File.Exists(updatePath)) File.Delete(updatePath); }
            catch (Exception ex) { Log("Could not remove downloaded update: " + ex.Message); }
        }
        catch (Exception ex)
        {
            if (replaced)
            {
                try
                {
                    if (File.Exists(backupPath))
                    {
                        if (File.Exists(targetPath)) File.Delete(targetPath);
                        File.Move(backupPath, targetPath);
                    }
                    else if (!hadOriginal && File.Exists(targetPath))
                        File.Delete(targetPath);
                }
                catch (Exception rollbackError) { Log("Update rollback failed: " + rollbackError.Message); }
            }

            Log("Update installation failed: " + ex.Message);
            Msg(T("The update could not be installed:\n", "تعذر تثبيت التحديث:\n") + ex.Message,
                "HiTi Card Printer", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            try { if (File.Exists(stagedPath)) File.Delete(stagedPath); }
            catch (Exception ex) { Log("Could not remove staged update: " + ex.Message); }
            try { if (File.Exists(confirmationPath)) File.Delete(confirmationPath); }
            catch (Exception ex) { Log("Could not remove update confirmation marker: " + ex.Message); }
        }
    }

    static bool WaitForUpdatedAppStartup(Process process, string confirmationPath)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(120);
        while (DateTime.UtcNow < deadline)
        {
            if (File.Exists(confirmationPath))
            {
                System.Threading.Thread.Sleep(2000);
                process.Refresh();
                return !process.HasExited;
            }
            if (process.WaitForExit(250)) return false;
        }
        process.Refresh();
        return File.Exists(confirmationPath) && !process.HasExited;
    }

    static void ConfirmUpdateStartup()
    {
        if (string.IsNullOrEmpty(_updateConfirmationPath)) return;
        try { File.WriteAllText(_updateConfirmationPath, Application.ProductVersion); }
        catch (Exception ex) { Log("Could not confirm updated app startup: " + ex.Message); }
    }
}
