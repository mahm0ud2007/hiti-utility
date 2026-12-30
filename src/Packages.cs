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
    // A package is used only if its SHA-256 matches the value compiled into the app.
    // To ship a new driver: change the name and hash here, then upload the zip to the "packages" release.
    private const string DriverSha256 = "dd71314d08800cb492118bd3834b11d4eac92701096d3a1fe14787d33b16c16d";
    private const string CardDesireeSha256 = "0f4c87bf6431791cb44404f7dd0f0d776819dc1c4566b7ae7e3ddc599381ef9c";
    private const string PackageBaseUrl = "https://github.com/" + UpdateRepo + "/releases/download/packages/";

    static bool IsValidPackage(string path, string name)
    {
        string expected = name == DriverResourceName ? DriverSha256 : CardDesireeSha256;
        return File.Exists(path) && string.Equals(ComputeSha256(path), expected, StringComparison.OrdinalIgnoreCase);
    }

    // Order: embedded resource, local cache, download. The copy we are about to use is what gets verified.
    static void FetchPackage(string name, string destination, string cachePath, string resourceExecutablePath)
    {
        using (Stream resource = PackageResourceAssembly(resourceExecutablePath).GetManifestResourceStream(name))
        {
            if (resource != null)
                using (FileStream file = File.Create(destination)) resource.CopyTo(file);
            else if (File.Exists(cachePath))
                File.Copy(cachePath, destination, true);
        }
        if (IsValidPackage(destination, name)) return;

        if (File.Exists(destination)) { Log("Rejected package with a wrong checksum: " + name); File.Delete(destination); }
        System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Tls12;
        using (System.Net.WebClient client = new System.Net.WebClient())
        {
            client.Headers.Add("User-Agent", "HitiSetting");
            client.DownloadFile(PackageBaseUrl + name, destination);
        }
        if (!IsValidPackage(destination, name))
        {
            File.Delete(destination);
            throw new InvalidDataException("The downloaded package failed the SHA-256 check: " + name);
        }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(cachePath));
            File.Copy(destination, cachePath, true);
        }
        catch (Exception ex) { Log("Could not cache package: " + ex.Message); }
    }

    // Best effort: keep the embedded packages before a small updater build replaces the full exe.
    static void CachePackages(string executablePath, string resourceExecutablePath)
    {
        foreach (string name in new string[] { DriverResourceName, CardDesireeResourceName })
        {
            try
            {
                string cachePath = PackageArchivePathFor(executablePath, name);
                if (IsValidPackage(cachePath, name)) continue;
                using (Stream resource = PackageResourceAssembly(resourceExecutablePath).GetManifestResourceStream(name))
                {
                    if (resource == null) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(cachePath));
                    using (FileStream file = File.Create(cachePath)) resource.CopyTo(file);
                }
            }
            catch (Exception ex) { Log("Could not cache " + name + ": " + ex.Message); }
        }
    }

    static void ExtractPackage(string resourceName, string targetDir)
    {
        ExtractPackage(resourceName, targetDir, Application.ExecutablePath, Application.ExecutablePath);
    }

    static Assembly PackageResourceAssembly(string executablePath)
    {
        string sourcePath = Path.GetFullPath(executablePath);
        if (string.Equals(sourcePath, Path.GetFullPath(Application.ExecutablePath), StringComparison.OrdinalIgnoreCase))
            return Assembly.GetExecutingAssembly();
        return Assembly.LoadFrom(sourcePath);
    }

    static void ExtractPackage(string resourceName, string targetDir, string packageExecutablePath, string resourceExecutablePath)
    {
        Directory.CreateDirectory(targetDir);
        string zipPath = Path.Combine(targetDir, resourceName);
        FetchPackage(resourceName, zipPath, PackageArchivePathFor(packageExecutablePath, resourceName), resourceExecutablePath);

        ProcessStartInfo unzip = new ProcessStartInfo(
            SystemExe(@"WindowsPowerShell\v1.0\powershell.exe"),
            "-NoProfile -Command \"$ErrorActionPreference='Stop'; Expand-Archive -LiteralPath '" + zipPath.Replace("'", "''") +
            "' -DestinationPath '" + targetDir.Replace("'", "''") + "' -Force\""
        ) { CreateNoWindow = true, UseShellExecute = false };

        using (Process p = Process.Start(unzip))
        {
            if (!p.WaitForExit(180000)) { p.Kill(); throw new System.TimeoutException("Extraction timed out."); }
            if (p.ExitCode != 0) throw new IOException("Extraction failed (code " + p.ExitCode + ").");
        }
    }

    static string PackageArchiveDirectoryFor(string executablePath)
    {
        string fullExePath = Path.GetFullPath(executablePath);
        string installDir = Path.GetFullPath(ProtectedDir("HitiSetting"))
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (fullExePath.StartsWith(installDir, StringComparison.OrdinalIgnoreCase))
            return ProtectedDir(@"Packages\Resources");
        return Path.Combine(Path.GetDirectoryName(fullExePath), "Packages");
    }

    static string PackageArchivePathFor(string executablePath, string resourceName)
    {
        return Path.Combine(PackageArchiveDirectoryFor(executablePath), resourceName);
    }
}
