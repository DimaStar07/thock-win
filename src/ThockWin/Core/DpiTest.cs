using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ThockWin
{
    /// <summary>Diagnostics for DPI awareness (ThockWin.exe --dpi).</summary>
    internal static class DpiDiagnostics
    {
        [DllImport("user32.dll")] private static extern IntPtr GetThreadDpiAwarenessContext();
        [DllImport("user32.dll")] private static extern int GetAwarenessFromDpiAwarenessContext(IntPtr ctx);
        [DllImport("user32.dll")] private static extern uint GetDpiForSystem();
        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);

        public static int Run()
        {
            ApplicationConfiguration.Initialize();
            IntPtr ctx = GetThreadDpiAwarenessContext();
            Console.WriteLine("thread awareness=" + GetAwarenessFromDpiAwarenessContext(ctx) + " (0 unaware, 1 system, 2 per-monitor)");
            Console.WriteLine("system dpi=" + GetDpiForSystem());
            using var f = new Form();
            f.AutoScaleMode = AutoScaleMode.Dpi;
            f.Width = 980; f.Height = 680;
            var b = new Button { Text = "test", Location = new System.Drawing.Point(10, 10), Size = new System.Drawing.Size(100, 30), Font = new System.Drawing.Font("Segoe UI Semibold", 9.5f) };
            var lbl = new Label { Text = "hello", Location = new System.Drawing.Point(10, 50), AutoSize = true };
            f.Controls.Add(b);
            f.Controls.Add(lbl);
            Console.WriteLine("auto= Dpi, dims not set: AutoScaleDimensions=" + f.AutoScaleDimensions + " Current=" + f.CurrentAutoScaleDimensions);
            f.Show();
            Application.DoEvents();
            Console.WriteLine("after show: form.Size=" + f.Size + " button.Bounds=" + b.Bounds + " label=" + lbl.Bounds + " font=" + b.Font.Height + " formFont=" + f.Font.Size + " buttonFont=" + b.Font.Size);
            return 0;
        }
    }
}
