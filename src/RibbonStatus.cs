using System;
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
        try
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

        // With these device states the driver discards the count.
        bool noCount = status == 0x80004 || status == 0x80103 || status == 0x804FE || status == 0x806FE || status == 0x808FE;
        if (result != 0 || noCount)
        {
            Msg(T("Could not read the ribbon. Check the ribbon, the cover and the USB cable.",
                  "تعذرت قراءة الريبون. راجع الريبون والغطاء وكابل USB."), title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        string name;
        int capacity;
        DescribeRibbon(type, out name, out capacity);
        string lrm = "\u200E";
        string text = T("Ribbon type: ", "نوع الريبون: ") + lrm + (name ?? "0x" + type.ToString("X2")) + lrm +
            "\n" + T("Remaining: ", "المتبقي: ") + remaining;
        if (capacity > 0 && remaining <= capacity)
            text += "\n" + T("Printed: ", "المطبوع: ") + (capacity - remaining) +
                    "\n" + T("Full ribbon: ", "سعة الريبون: ") + capacity;
        Msg(text, title, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }
}
