using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

// A progress bar that follows the light/dark theme (the native one ignores colours).
sealed class MarqueeBar : Control
{
    readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 20 };
    readonly Stopwatch _clock = Stopwatch.StartNew();

    public MarqueeBar()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        _timer.Tick += (s, e) => Invalidate();
        _timer.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        bool dark = ThemeManager.Current == AppTheme.Dark;
        e.Graphics.Clear(dark ? Color.FromArgb(55, 58, 66) : Color.FromArgb(225, 228, 234));
        int block = Width / 3;
        int x = (int)(_clock.ElapsedMilliseconds % 1400) * (Width + block) / 1400 - block;
        using (var brush = new SolidBrush(Color.FromArgb(59, 130, 246)))
            e.Graphics.FillRectangle(brush, x, 0, block, Height);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }
}

partial class Program
{
    // Like RunBusy, but with a Cancel button and a time limit. Only for work that is safe to abandon.
    // Returns false if cancelled; throws on failure or timeout.
    static bool RunCancellable(Form owner, string message, int timeoutMs, Action work)
    {
        Exception error = null;
        bool done = false, cancelled = false;

        using (Form dlg = new Form())
        using (System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer { Interval = 100 })
        {
            dlg.Text = "HiTi Card Printer";
            dlg.ClientSize = new Size(360, 120);
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.ControlBox = false;
            dlg.ShowInTaskbar = owner == null;
            dlg.StartPosition = owner == null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
            dlg.Icon = LoadAppIcon();

            ModernButton cancel = new ModernButton { Text = T("Cancel", "إلغاء"), Location = new Point(120, 72), Size = new Size(120, 34) };
            cancel.ApplyNormalStyle();
            cancel.Click += (s, e) => { cancelled = true; dlg.Close(); };

            dlg.Controls.Add(new Label { Text = message, Location = new Point(16, 14), Size = new Size(328, 24), TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 9.5f) });
            dlg.Controls.Add(new MarqueeBar { Location = new Point(16, 48), Size = new Size(328, 10) });
            dlg.Controls.Add(cancel);
            dlg.CancelButton = cancel;
            dlg.HandleCreated += (s, e) => { ApplyRoundedWindow(dlg); ApplyTitleBarTheme(dlg, ThemeManager.Current); };
            ThemeManager.ApplyForm(dlg);

            Thread worker = new Thread(() =>
            {
                try { work(); }
                catch (Exception ex) { error = ex; }
                Volatile.Write(ref done, true);
            });
            worker.IsBackground = true;

            Stopwatch clock = new Stopwatch();
            poll.Tick += (s, e) =>
            {
                if (Volatile.Read(ref done) || clock.ElapsedMilliseconds >= timeoutMs) { poll.Stop(); dlg.Close(); }
            };
            dlg.Shown += (s, e) => { clock.Start(); worker.Start(); poll.Start(); };
            ScaleDialog(dlg);
            dlg.ShowDialog(owner);
        }

        if (cancelled) return false;
        if (!Volatile.Read(ref done)) throw new System.Net.WebException("Timed out.", System.Net.WebExceptionStatus.Timeout);
        if (error != null) throw new InvalidOperationException(error.Message, error);
        return true;
    }
}
