// 真实鼠标拖放验证：在独立沙箱中启动 EdgePeek，不读取用户配置。
// csc /nologo /target:exe /out:RealDrag.exe /r:System.dll /r:System.Core.dll /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationClient.dll /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationTypes.dll RealDrag.cs
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;

class RealDrag
{
    delegate bool EnumProc(IntPtr h, IntPtr l);

    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr hwnd, EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint f, uint dx, uint dy, uint d, IntPtr e);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int n);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
    [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr hdc, int index);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT point);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    struct POINT { public int X, Y; }
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
    [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr hwnd);
    [DllImport("user32.dll")] static extern void SwitchToThisWindow(IntPtr hwnd, bool fAltTab);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
    static IntPtr _foundChild = IntPtr.Zero;

    struct RECT { public int Left, Top, Right, Bottom; }

    static RECT FindWindowRect(string title, string cls, uint pid, string titleContains)
    {
        RECT found = new RECT();
        EnumProc cb = delegate (IntPtr h, IntPtr l)
        {
            StringBuilder t = new StringBuilder(256), c = new StringBuilder(128);
            GetWindowText(h, t, 256);
            GetClassName(h, c, 128);
            bool ok = true;
            if (title != null) ok &= t.ToString() == title;
            if (titleContains != null) ok &= t.ToString().IndexOf(titleContains, StringComparison.OrdinalIgnoreCase) >= 0;
            if (cls != null) ok &= c.ToString() == cls;
            if (pid != 0)
            {
                uint p;
                GetWindowThreadProcessId(h, out p);
                ok &= p == pid;
            }
            if (ok)
            {
                GetWindowRect(h, out found);
                return false;
            }
            return true;
        };
        EnumWindows(cb, IntPtr.Zero);
        return found;
    }

    static bool ActivateWindow(IntPtr window)
    {
        if (window == IntPtr.Zero || !IsWindow(window)) return false;
        ShowWindow(window, 9);
        uint foregroundPid;
        uint foregroundThread = GetWindowThreadProcessId(GetForegroundWindow(), out foregroundPid);
        uint windowThread = GetWindowThreadProcessId(window, out foregroundPid);
        uint currentThread = GetCurrentThreadId();
        bool attachedForeground = foregroundThread != 0 && AttachThreadInput(currentThread, foregroundThread, true);
        bool attachedWindow = windowThread != 0 && AttachThreadInput(currentThread, windowThread, true);
        try
        {
            BringWindowToTop(window);
            SetForegroundWindow(window);
            SwitchToThisWindow(window, true);
            SetWindowPos(window, new IntPtr(-1), 40, 40, 900, 620, 0x0040);
        }
        finally
        {
            if (attachedWindow) AttachThreadInput(currentThread, windowThread, false);
            if (attachedForeground) AttachThreadInput(currentThread, foregroundThread, false);
        }
        Thread.Sleep(500);
        return GetForegroundWindow() == window;
    }

    static float GetScale()
    {
        IntPtr dc = GetDC(IntPtr.Zero);
        try { return Math.Max(1f, GetDeviceCaps(dc, 88) / 96f); }
        finally { ReleaseDC(IntPtr.Zero, dc); }
    }

    static bool FindChildProc(IntPtr h, IntPtr l)
    {
        StringBuilder c = new StringBuilder(128);
        GetClassName(h, c, 128);
        if (c.ToString() == "SysListView32")
        {
            _foundChild = h;
            return false;
        }
        EnumChildWindows(h, FindChildProc, IntPtr.Zero);
        return _foundChild == IntPtr.Zero;
    }

    static bool FirstItemRect(IntPtr listView, out RECT rect)
    {
        rect = new RECT();
        if (listView == IntPtr.Zero) return false;
        IntPtr memory = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(RECT)));
        try
        {
            RECT request = new RECT();
            request.Left = 2;
            Marshal.StructureToPtr(request, memory, false);
            IntPtr result = SendMessage(listView, 0x100E, IntPtr.Zero, memory);
            rect = (RECT)Marshal.PtrToStructure(memory, typeof(RECT));
            return result != IntPtr.Zero && rect.Right > rect.Left && rect.Bottom > rect.Top;
        }
        finally { Marshal.FreeHGlobal(memory); }
    }

    static bool FindAutomationItem(string name, int processId, out int x, out int y, out IntPtr window)
    {
        x = 0;
        y = 0;
        window = IntPtr.Zero;
        try
        {
            Condition condition = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem);
            if (processId != 0)
                condition = new AndCondition(condition,
                    new PropertyCondition(AutomationElement.ProcessIdProperty, processId));
            AutomationElementCollection items = AutomationElement.RootElement.FindAll(TreeScope.Descendants, condition);
            for (int i = 0; i < items.Count; i++)
            {
                string itemName = items[i].Current.Name;
                if (itemName.IndexOf(name, StringComparison.OrdinalIgnoreCase) < 0) continue;
                System.Windows.Rect bounds = items[i].Current.BoundingRectangle;
                if (double.IsNaN(bounds.X) || double.IsNaN(bounds.Y) ||
                    bounds.Width <= 0 || bounds.Height <= 0) continue;
                AutomationElement current = items[i];
                while (current != null)
                {
                    if (current.Current.ControlType == ControlType.Window)
                    {
                        window = new IntPtr(current.Current.NativeWindowHandle);
                        break;
                    }
                    current = TreeWalker.ControlViewWalker.GetParent(current);
                }
                if (window == IntPtr.Zero) continue;
                x = (int)Math.Round(bounds.X + bounds.Width / 2);
                y = (int)Math.Round(bounds.Y + bounds.Height / 2);
                return true;
            }
            return false;
        }
        catch { return false; }
    }

    static void RestoreWindowLayer(IntPtr window)
    {
        if (window != IntPtr.Zero && IsWindow(window))
            SetWindowPos(window, new IntPtr(-2), 0, 0, 0, 0, 0x0013);
    }

    static bool WindowTitleContains(IntPtr window, string text)
    {
        if (window == IntPtr.Zero) return false;
        StringBuilder title = new StringBuilder(1024);
        GetWindowText(window, title, title.Capacity);
        return title.ToString().IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    static int Main(string[] args)
    {
        SetProcessDPIAware();
        string root = args.Length > 0
            ? Path.GetFullPath(args[0])
            : Path.Combine(Path.GetTempPath(), "EdgePeek-real-drag");
        string leaf = args.Length > 1 ? args[1] : "dragme.txt";
        if (string.IsNullOrWhiteSpace(leaf) || Path.GetFileName(leaf) != leaf ||
            leaf == "." || leaf == ".." || leaf.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            Console.WriteLine("Usage: RealDrag.exe [sandbox-root] [file-name]");
            return 2;
        }

        string sandbox = Path.Combine(root, "run-" + Guid.NewGuid().ToString("N"));
        string sourceDir = Path.Combine(sandbox, "source-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        string dataDir = Path.Combine(sandbox, "data");
        string sample = Path.Combine(sourceDir, leaf);
        string sandboxLeaf = Path.GetFileName(sourceDir);
        string exe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "EdgePeek.exe");
        Process app = null;
        IntPtr explorerHwnd = IntPtr.Zero;
        try
        {
            if (!File.Exists(exe))
            {
                Console.WriteLine("EdgePeek.exe not found beside RealDrag.exe");
                return 2;
            }
            Directory.CreateDirectory(sourceDir);
            Directory.CreateDirectory(dataDir);
            File.WriteAllText(sample, "EdgePeek isolated drag test\r\n", new UTF8Encoding(false));
            int panelWidth = 240, panelHeight = 160;
            int panelX = Math.Max(0, GetSystemMetrics(0) / 2 - panelWidth / 2);
            int panelY = Math.Max(0, GetSystemMetrics(1) / 2 - panelHeight / 2);
            string initialConfig = string.Format(
                "{{\"items\":[],\"pinned\":true,\"opacity\":98,\"density\":5,\"language\":\"zh-CN\",\"cx\":{0},\"cy\":{1},\"w\":{2},\"h\":{3}}}",
                panelX, panelY, panelWidth, panelHeight);
            File.WriteAllText(Path.Combine(dataDir, "config.json"), initialConfig, new UTF8Encoding(false));

            app = Process.Start(new ProcessStartInfo(exe, "--data-dir \"" + dataDir + "\"")
            {
                UseShellExecute = false,
                WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory
            });
            if (app == null) return 2;

            RECT panel = new RECT();
            for (int i = 0; i < 50 && panel.Right == 0; i++)
            {
                if (app.HasExited) break;
                app.Refresh();
                panel = FindWindowRect("EdgePeek", null, (uint)app.Id, null);
                if (panel.Right == 0) Thread.Sleep(200);
            }
            if (panel.Right == 0)
            {
                Console.WriteLine("Isolated EdgePeek window not found");
                return 3;
            }

            Process explorerProcess = Process.Start(new ProcessStartInfo("explorer.exe", "/n,\"" + sourceDir + "\"")
            {
                UseShellExecute = true
            });
            int sx = 0, sy = 0;
            for (int i = 0; i < 30 && explorerHwnd == IntPtr.Zero; i++)
            {
                int itemX, itemY;
                IntPtr itemWindow;
                int explorerPid = explorerProcess != null ? explorerProcess.Id : 0;
                if (!FindAutomationItem(leaf, explorerPid, out itemX, out itemY, out itemWindow) && explorerPid != 0)
                    FindAutomationItem(leaf, 0, out itemX, out itemY, out itemWindow);
                if (itemWindow != IntPtr.Zero && WindowTitleContains(itemWindow, sandboxLeaf))
                {
                    explorerHwnd = itemWindow;
                    sx = itemX;
                    sy = itemY;
                }
                else Thread.Sleep(300);
            }
            if (explorerHwnd == IntPtr.Zero)
            {
                Console.WriteLine("Isolated Explorer item not found");
                return 3;
            }
            if (!ActivateWindow(explorerHwnd))
            {
                Console.WriteLine("Isolated Explorer window could not be activated");
                return 3;
            }
            int updatedX, updatedY;
            IntPtr updatedWindow;
            if (FindAutomationItem(leaf, 0, out updatedX, out updatedY, out updatedWindow) &&
                updatedWindow == explorerHwnd && WindowTitleContains(updatedWindow, sandboxLeaf))
            {
                sx = updatedX;
                sy = updatedY;
            }

            if (explorerHwnd != IntPtr.Zero)
            {
                RECT exp = new RECT();
                if (!GetWindowRect(explorerHwnd, out exp) || sx == 0 || sy == 0)
                {
                    _foundChild = IntPtr.Zero;
                    EnumChildWindows(explorerHwnd, FindChildProc, IntPtr.Zero);
                    RECT itemRect, listRect;
                    int fallbackX, fallbackY;
                    if (FirstItemRect(_foundChild, out itemRect) && GetWindowRect(_foundChild, out listRect))
                    {
                        fallbackX = listRect.Left + itemRect.Left + (itemRect.Right - itemRect.Left) / 2;
                        fallbackY = listRect.Top + itemRect.Top + (itemRect.Bottom - itemRect.Top) / 2;
                    }
                    else
                    {
                        float scale = GetScale();
                        fallbackX = Math.Min(exp.Right - 20, exp.Left + (int)(430 * scale));
                        fallbackY = Math.Min(exp.Bottom - 20, exp.Top + (int)(224 * scale));
                    }
                    sx = fallbackX;
                    sy = fallbackY;
                }
            }
            int px = (panel.Left + panel.Right) / 2, py = (panel.Top + panel.Bottom) / 2;
            SetCursorPos(sx, sy);
            Thread.Sleep(200);
            mouse_event(0x0002, 0, 0, 0, IntPtr.Zero);
            Thread.Sleep(80);
            mouse_event(0x0004, 0, 0, 0, IntPtr.Zero);
            Thread.Sleep(350);
            SetCursorPos(sx, sy);
            Thread.Sleep(250);
            mouse_event(0x0002, 0, 0, 0, IntPtr.Zero);
            Thread.Sleep(120);
            for (int k = 1; k <= 28; k++)
            {
                double t = k / 28.0;
                SetCursorPos((int)(sx + (px - sx) * t), (int)(sy + (py - sy) * t));
                Thread.Sleep(45);
            }
            Thread.Sleep(500);
            IntPtr hit = WindowFromPoint(new POINT { X = px, Y = py });
            IntPtr hitRoot = GetAncestor(hit, 2);
            uint hitPid;
            GetWindowThreadProcessId(hitRoot, out hitPid);
            StringBuilder hitClass = new StringBuilder(128), hitTitle = new StringBuilder(256);
            GetClassName(hitRoot, hitClass, 128);
            GetWindowText(hitRoot, hitTitle, 256);
            mouse_event(0x0004, 0, 0, 0, IntPtr.Zero);

            string cfg = Path.Combine(dataDir, "config.json");
            bool passed = false;
            for (int i = 0; i < 30; i++)
            {
                if (File.Exists(cfg))
                {
                    string json = File.ReadAllText(cfg);
                    passed = json.IndexOf(leaf, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (passed) break;
                }
                Thread.Sleep(200);
            }
            Console.WriteLine(passed ? "REAL-DRAG: PASS (isolated)" : "REAL-DRAG: FAIL (isolated)");
            if (!passed)
            {
                Console.WriteLine("source=" + (sx + "," + sy) + " target=" + (px + "," + py));
                Console.WriteLine("hit=" + hitRoot + " pid=" + hitPid + "/" + app.Id +
                    " class=" + hitClass + " title=" + hitTitle);
                string log = Path.Combine(dataDir, "drag.log");
                string error = Path.Combine(dataDir, "error.log");
                if (File.Exists(log)) Console.WriteLine(File.ReadAllText(log));
                if (File.Exists(error)) Console.WriteLine(File.ReadAllText(error));
                if (File.Exists(cfg)) Console.WriteLine("config=" + File.ReadAllText(cfg));
            }
            return passed ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.WriteLine("REAL-DRAG: ERROR " + ex.GetType().Name);
            return 4;
        }
        finally
        {
            RestoreWindowLayer(explorerHwnd);
            if (explorerHwnd != IntPtr.Zero && IsWindow(explorerHwnd))
                SendMessage(explorerHwnd, 0x10, IntPtr.Zero, IntPtr.Zero);
            try
            {
                if (app != null && !app.HasExited)
                {
                    app.Kill();
                    app.WaitForExit();
                }
            }
            catch { }
            try { if (Directory.Exists(sandbox)) Directory.Delete(sandbox, true); }
            catch { }
        }
    }
}
