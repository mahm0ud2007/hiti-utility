using System.Collections.Generic;
using System.Windows.Forms;

// Test mode (--demo): four fake printers to try the interface without hardware.
partial class Program
{
    static bool DemoMode;

    static void AddDemoPrinters(List<PrinterInfo> printers)
    {
        printers.Add(DemoPrinter("HiTi CS-270e (Test)", 0x01, 250)); // YMCKO colour, 400 prints
        printers.Add(DemoPrinter("HiTi CS-220e (Test)", 0x0B, 320)); // 1/2 YMCKO, 560 prints
        printers.Add(DemoPrinter("HiTi CS-270e Low (Test)", 0x01, 5));  // colour ribbon about to run out
        printers.Add(DemoPrinter("HiTi CS-220e Empty (Test)", 0x0B, 0));  // finished ribbon
    }

    static PrinterInfo DemoPrinter(string name, byte ribbonType, uint remaining)
    {
        return new PrinterInfo
        {
            Name = name,
            PortName = "TEST",
            DriverName = name,
            StatusText = "Online",
            JobCount = 0,
            IsDemo = true,
            DemoRibbonType = ribbonType,
            DemoRemaining = remaining,
            RibbonRemaining = remaining
        };
    }

    sealed partial class MainForm
    {
        // Real actions make no sense on a fake printer.
        bool DemoBlocked()
        {
            if (Selected == null || !Selected.IsDemo) return false;
            Msg(T("This is a test printer; this action needs a real one.", "هذه طابعة تجريبية، وهذا الأمر يحتاج طابعة حقيقية."));
            return true;
        }
    }
}
