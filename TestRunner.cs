// EdgePeek 功能测试：进程内模拟 拖放新增 / 去重 / 文本网址 / 点×删除 / 点图标打开 / 配置持久化
// csc /nologo /target:exe /out:TestRunner.exe /r:System.dll /r:System.Drawing.dll ^
//     /r:System.Windows.Forms.dll /r:System.Core.dll /r:System.Runtime.Serialization.dll ^
//     /r:EdgePeek.exe TestRunner.cs
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

class TestRunner
{
    static int _fail = 0;

    static class ShellTestNative
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        internal static extern int SHParseDisplayName(string name, IntPtr bindContext, out IntPtr pidl,
            uint attributesIn, out uint attributesOut);
        [DllImport("shell32.dll")] internal static extern IntPtr ILFindChild(IntPtr parent, IntPtr child);
        [DllImport("ole32.dll")] internal static extern void CoTaskMemFree(IntPtr memory);
        internal static bool CanParse(string path)
        {
            IntPtr pidl;
            uint attributes;
            int result = SHParseDisplayName(path, IntPtr.Zero, out pidl, 0, out attributes);
            if (result == 0 && pidl != IntPtr.Zero) CoTaskMemFree(pidl);
            return result == 0 && pidl != IntPtr.Zero;
        }
    }

    static byte[] PidlBytes(IntPtr pidl)
    {
        int length = 0;
        IntPtr current = pidl;
        while (true)
        {
            ushort size = (ushort)Marshal.ReadInt16(current);
            if (size == 0) { length += 2; break; }
            if (size < 2) return null;
            length += size;
            current = new IntPtr(current.ToInt64() + size);
        }
        byte[] bytes = new byte[length];
        Marshal.Copy(pidl, bytes, 0, length);
        return bytes;
    }

    static byte[] MakeShellIdList(string parentPath, string childPath)
    {
        IntPtr parent, full, relative;
        uint attributes;
        if (ShellTestNative.SHParseDisplayName(parentPath, IntPtr.Zero, out parent, 0, out attributes) != 0)
            return null;
        full = IntPtr.Zero;
        try
        {
            if (ShellTestNative.SHParseDisplayName(childPath, IntPtr.Zero, out full, 0, out attributes) != 0)
                return null;
            relative = ShellTestNative.ILFindChild(parent, full);
            if (relative == IntPtr.Zero) return null;
            // ILFindChild may return an interior pointer into full, so it must not be freed separately.
            byte[] parentBytes = PidlBytes(parent), childBytes = PidlBytes(relative);
            if (parentBytes == null || childBytes == null) return null;
            byte[] data = new byte[12 + parentBytes.Length + childBytes.Length];
            Buffer.BlockCopy(BitConverter.GetBytes(1), 0, data, 0, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(12), 0, data, 4, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(12 + parentBytes.Length), 0, data, 8, 4);
            Buffer.BlockCopy(parentBytes, 0, data, 12, parentBytes.Length);
            Buffer.BlockCopy(childBytes, 0, data, 12 + parentBytes.Length, childBytes.Length);
            return data;
        }
        finally
        {
            ShellTestNative.CoTaskMemFree(parent);
            ShellTestNative.CoTaskMemFree(full);
        }
    }

    static byte[] MakeShellIdListZero(string shellPath)
    {
        IntPtr pidl;
        uint attributes;
        if (ShellTestNative.SHParseDisplayName(shellPath, IntPtr.Zero, out pidl, 0, out attributes) != 0)
            return null;
        try
        {
            byte[] item = PidlBytes(pidl);
            if (item == null) return null;
            byte[] data = new byte[8 + item.Length];
            Buffer.BlockCopy(BitConverter.GetBytes(0), 0, data, 0, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(8), 0, data, 4, 4);
            Buffer.BlockCopy(item, 0, data, 8, item.Length);
            return data;
        }
        finally { ShellTestNative.CoTaskMemFree(pidl); }
    }

    static void Ok(bool cond, string msg)
    {
        Console.WriteLine((cond ? "PASS  " : "FAIL  ") + msg);
        if (!cond) _fail++;
    }

    static void Mark(string s)
    {
        Console.WriteLine("....  " + s);
    }

    static object GetCfg(object form)
    {
        FieldInfo f = typeof(EdgePeek.PeekForm).GetField("_cfg", BindingFlags.Instance | BindingFlags.NonPublic);
        return f.GetValue(form);
    }

    static object GetProperty(object target, string name)
    {
        return target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
            .GetValue(target, null);
    }

    static void SetProperty(object target, string name, object value)
    {
        target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
            .SetValue(target, value, null);
    }

    static int ItemCount(object cfg)
    {
        FieldInfo p = cfg.GetType().GetField("items");
        object list = p.GetValue(cfg);
        return ((System.Collections.ICollection)list).Count;
    }

    static string ItemAt(object cfg, int i)
    {
        FieldInfo p = cfg.GetType().GetField("items");
        object list = p.GetValue(cfg);
        object entry = ((System.Collections.IList)list)[i];
        return (string)entry.GetType().GetField("p").GetValue(entry);
    }

    static string ItemGroupByPath(object cfg, string path)
    {
        FieldInfo p = cfg.GetType().GetField("items");
        object list = p.GetValue(cfg);
        foreach (object entry in (System.Collections.IEnumerable)list)
        {
            string entryPath = (string)entry.GetType().GetField("p").GetValue(entry);
            if (string.Equals(entryPath, path, StringComparison.OrdinalIgnoreCase))
                return (string)entry.GetType().GetField("g").GetValue(entry);
        }
        return null;
    }

    static QueryContinueDragEventArgs MakeQueryArgs(DragAction action, bool escapePressed)
    {
        QueryContinueDragEventArgs args = (QueryContinueDragEventArgs)
            System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(QueryContinueDragEventArgs));
        typeof(QueryContinueDragEventArgs).GetField("action", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(args, action);
        typeof(QueryContinueDragEventArgs).GetField("escapePressed", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(args, escapePressed);
        typeof(QueryContinueDragEventArgs).GetField("keyState", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(args, 0);
        return args;
    }

    static void SimDrop(Form form, IDataObject data, string what)
    {
        MethodInfo m = typeof(EdgePeek.PeekForm).GetMethod("OnDragDrop",
            BindingFlags.Instance | BindingFlags.NonPublic, null,
            new Type[] { typeof(object), typeof(DragEventArgs) }, null);
        DragEventArgs e = new DragEventArgs(data, 0, 0, 0, DragDropEffects.All, DragDropEffects.None);
        try { m.Invoke(form, new object[] { form, e }); }
        catch (TargetInvocationException tie) { Console.WriteLine("EXC  drop " + what + ": " + tie.InnerException); }
    }

    static void SimDropAt(Form form, Control target, IDataObject data, string what)
    {
        MethodInfo m = typeof(EdgePeek.PeekForm).GetMethod("OnDragDrop",
            BindingFlags.Instance | BindingFlags.NonPublic, null,
            new Type[] { typeof(object), typeof(DragEventArgs) }, null);
        Point p = new Point(form.Left + target.Parent.Left + target.Left + target.Width / 2,
            form.Top + target.Parent.Top + target.Top + target.Height / 2);
        DragEventArgs e = new DragEventArgs(data, 0, p.X, p.Y, DragDropEffects.All, DragDropEffects.None);
        try { m.Invoke(form, new object[] { target, e }); }
        catch (TargetInvocationException tie) { Console.WriteLine("EXC  drop " + what + ": " + tie.InnerException); }
    }

    // 格子「插入边缘」的屏幕坐标：横排取左右边，竖排取上下边
    static Point CellEdgePoint(Form form, Control cell, bool after)
    {
        FieldInfo f = typeof(EdgePeek.PeekForm).GetField("_horizontal",
            BindingFlags.Instance | BindingFlags.NonPublic);
        bool horizontal = (bool)f.GetValue(form);
        int x = horizontal ? (after ? cell.Width - 3 : 2) : cell.Width / 2;
        int y = horizontal ? cell.Height / 2 : (after ? cell.Height - 3 : 2);
        return cell.PointToScreen(new Point(x, y));
    }

    static void SimDropAtPoint(Form form, Control target, IDataObject data, Point point, string what)
    {
        MethodInfo m = typeof(EdgePeek.PeekForm).GetMethod("OnDragDrop",
            BindingFlags.Instance | BindingFlags.NonPublic, null,
            new Type[] { typeof(object), typeof(DragEventArgs) }, null);
        DragEventArgs e = new DragEventArgs(data, 0, point.X, point.Y, DragDropEffects.All, DragDropEffects.None);
        try { m.Invoke(form, new object[] { target, e }); }
        catch (TargetInvocationException tie) { Console.WriteLine("EXC  drop " + what + ": " + tie.InnerException); }
    }

    static void SimClick(Control c)
    {
        MethodInfo m = typeof(Control).GetMethod("OnMouseClick",
            BindingFlags.Instance | BindingFlags.NonPublic, null,
            new Type[] { typeof(MouseEventArgs) }, null);
        MouseEventArgs a = new MouseEventArgs(MouseButtons.Left, 1, 5, 5, 0);
        m.Invoke(c, new object[] { a });
    }

    static void SimRightClick(Control c)
    {
        MethodInfo m = typeof(Control).GetMethod("OnMouseClick",
            BindingFlags.Instance | BindingFlags.NonPublic, null,
            new Type[] { typeof(MouseEventArgs) }, null);
        MouseEventArgs a = new MouseEventArgs(MouseButtons.Right, 1, 5, 5, 0);
        m.Invoke(c, new object[] { a });
    }

    static void SimRightDownUp(Control c)
    {
        MethodInfo down = typeof(Control).GetMethod("OnMouseDown",
            BindingFlags.Instance | BindingFlags.NonPublic, null,
            new Type[] { typeof(MouseEventArgs) }, null);
        MethodInfo up = typeof(Control).GetMethod("OnMouseUp",
            BindingFlags.Instance | BindingFlags.NonPublic, null,
            new Type[] { typeof(MouseEventArgs) }, null);
        MouseEventArgs a = new MouseEventArgs(MouseButtons.Right, 1, 10, 10, 0);
        down.Invoke(c, new object[] { a });
        up.Invoke(c, new object[] { a });
    }

    static void SimHeaderDoubleClick(Control c)
    {
        MethodInfo down = typeof(Control).GetMethod("OnMouseDown",
            BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo up = typeof(Control).GetMethod("OnMouseUp",
            BindingFlags.Instance | BindingFlags.NonPublic);
        MouseEventArgs args = new MouseEventArgs(MouseButtons.Left, 1, 10, 10, 0);
        down.Invoke(c, new object[] { args });
        up.Invoke(c, new object[] { args });
        down.Invoke(c, new object[] { args });
        up.Invoke(c, new object[] { args });
    }

    delegate bool EnumProc(IntPtr h, IntPtr l);

    // ---- OLE 拖放目标注册探针（手工构造 IDropTarget vtable，绕开 CCW 的 COM 可见性检查） ----
    const int DRAGDROP_E_ALREADYREGISTERED = unchecked((int)0x80040100);
    const int E_NOINTERFACE = unchecked((int)0x80004002);

    [System.Runtime.InteropServices.UnmanagedFunctionPointer(System.Runtime.InteropServices.CallingConvention.StdCall)]
    delegate int D_QI(IntPtr self, ref Guid riid, out IntPtr ppv);
    [System.Runtime.InteropServices.UnmanagedFunctionPointer(System.Runtime.InteropServices.CallingConvention.StdCall)]
    delegate int D_UL(IntPtr self);
    [System.Runtime.InteropServices.UnmanagedFunctionPointer(System.Runtime.InteropServices.CallingConvention.StdCall)]
    delegate int D_DE(IntPtr self, IntPtr data, int key, int x, int y, ref int eff);
    [System.Runtime.InteropServices.UnmanagedFunctionPointer(System.Runtime.InteropServices.CallingConvention.StdCall)]
    delegate int D_DO(IntPtr self, int key, int x, int y, ref int eff);
    [System.Runtime.InteropServices.UnmanagedFunctionPointer(System.Runtime.InteropServices.CallingConvention.StdCall)]
    delegate int D_DL(IntPtr self);

    static readonly Guid IID_IUNKNOWN = new Guid("00000000-0000-0000-C000-000000000046");
    static readonly Guid IID_IDROPTARGET = new Guid("00000122-0000-0000-C000-000000000046");
    static IntPtr _fakeObj = IntPtr.Zero;

    static readonly D_QI _qi = delegate (IntPtr s, ref Guid g, out IntPtr pv)
    {
        if (g == IID_IUNKNOWN || g == IID_IDROPTARGET) { pv = _fakeObj; return 0; }
        pv = IntPtr.Zero; return E_NOINTERFACE;
    };
    static readonly D_UL _ul = delegate (IntPtr s) { return 1; };
    static readonly D_DE _de = delegate (IntPtr s, IntPtr d, int k, int x, int y, ref int e) { return 0; };
    static readonly D_DO _do = delegate (IntPtr s, int k, int x, int y, ref int e) { return 0; };
    static readonly D_DL _dl = delegate (IntPtr s) { return 0; };

    static IntPtr FakeDropTarget()
    {
        IntPtr vt = System.Runtime.InteropServices.Marshal.AllocHGlobal(8 * IntPtr.Size);
        System.Runtime.InteropServices.Marshal.WriteIntPtr(vt, 0, System.Runtime.InteropServices.Marshal.GetFunctionPointerForDelegate(_qi));
        System.Runtime.InteropServices.Marshal.WriteIntPtr(vt, 1, System.Runtime.InteropServices.Marshal.GetFunctionPointerForDelegate(_ul));
        System.Runtime.InteropServices.Marshal.WriteIntPtr(vt, 2, System.Runtime.InteropServices.Marshal.GetFunctionPointerForDelegate(_ul));
        System.Runtime.InteropServices.Marshal.WriteIntPtr(vt, 3, System.Runtime.InteropServices.Marshal.GetFunctionPointerForDelegate(_de));
        System.Runtime.InteropServices.Marshal.WriteIntPtr(vt, 4, System.Runtime.InteropServices.Marshal.GetFunctionPointerForDelegate(_do));
        System.Runtime.InteropServices.Marshal.WriteIntPtr(vt, 5, System.Runtime.InteropServices.Marshal.GetFunctionPointerForDelegate(_dl));
        System.Runtime.InteropServices.Marshal.WriteIntPtr(vt, 6, System.Runtime.InteropServices.Marshal.GetFunctionPointerForDelegate(_do));
        IntPtr obj = System.Runtime.InteropServices.Marshal.AllocHGlobal(IntPtr.Size);
        System.Runtime.InteropServices.Marshal.WriteIntPtr(obj, vt);
        _fakeObj = obj;
        return obj;
    }

    [System.Runtime.InteropServices.DllImport("ole32.dll")]
    static extern int RegisterDragDrop(IntPtr hwnd, IntPtr punk);

    [System.Runtime.InteropServices.DllImport("ole32.dll")]
    static extern int RevokeDragDrop(IntPtr hwnd);

    // 窗口若已向 OLE 注册拖放目标，RegisterDragDrop 返回 DRAGDROP_E_ALREADYREGISTERED
    static bool IsDropTarget(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        int hr = RegisterDragDrop(hwnd, FakeDropTarget());
        Console.WriteLine("       probe hr=0x" + hr.ToString("x8"));
        if (hr == 0) { RevokeDragDrop(hwnd); return false; }
        return hr == DRAGDROP_E_ALREADYREGISTERED;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool EnumWindows(EnumProc cb, IntPtr l);

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int GetClassName(IntPtr h, StringBuilder s, int n);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr h);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr h, out uint processId);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool EnumChildWindows(IntPtr h, EnumProc cb, IntPtr l);

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int GetWindowText(IntPtr h, StringBuilder s, int n);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    static List<IntPtr> ConsoleWindows()
    {
        List<IntPtr> got = new List<IntPtr>();
        EnumProc cb = delegate (IntPtr h, IntPtr l)
        {
            StringBuilder sb = new StringBuilder(64);
            GetClassName(h, sb, 64);
            if (sb.ToString() == "ConsoleWindowClass" && IsWindowVisible(h)) got.Add(h);
            return true;
        };
        EnumWindows(cb, IntPtr.Zero);
        return got;
    }

    static IntPtr FindStandardConfirmation(int processId)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            uint ownerProcess;
            GetWindowThreadProcessId(h, out ownerProcess);
            StringBuilder className = new StringBuilder(64);
            GetClassName(h, className, className.Capacity);
            if (ownerProcess == (uint)processId && className.ToString() == "#32770" && IsWindowVisible(h))
            {
                found = h;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    static IntPtr FindStandardNoButton(IntPtr parent)
    {
        IntPtr found = IntPtr.Zero;
        EnumChildWindows(parent, delegate(IntPtr h, IntPtr l)
        {
            StringBuilder className = new StringBuilder(64), text = new StringBuilder(128);
            GetClassName(h, className, className.Capacity);
            GetWindowText(h, text, text.Capacity);
            if (className.ToString() == "Button" &&
                (text.ToString().IndexOf("否", StringComparison.Ordinal) >= 0 ||
                 text.ToString().IndexOf("No", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                found = h;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    static Control FindHost(Form form)
    {
        foreach (Control c in form.Controls)
            if (c is FlowLayoutPanel) return c;
        return null;
    }

    static Control FindCell(Control host, int idx)
    {
        int n = 0;
        foreach (Control c in host.Controls)
        {
            if (c is Panel && c.Tag is int)
            {
                if (n == idx) return c;
                n++;
            }
        }
        return null;
    }

    static bool IsOwnVisible(Control c)
    {
        MethodInfo getState = typeof(Control).GetMethod("GetState", BindingFlags.Instance | BindingFlags.NonPublic);
        return (bool)getState.Invoke(c, new object[] { 2 });
    }

    static ToolStripMenuItem FindMenuItem(ToolStripItemCollection items, string text)
    {
        foreach (ToolStripItem item in items)
        {
            ToolStripMenuItem menuItem = item as ToolStripMenuItem;
            if (menuItem == null) continue;
            if (menuItem.Text == text) return menuItem;
            ToolStripMenuItem nested = FindMenuItem(menuItem.DropDownItems, text);
            if (nested != null) return nested;
        }
        return null;
    }

    [STAThread]
    static void Main()
    {
        try { RealMain(); }
        catch (Exception ex)
        {
            Console.WriteLine("CRASH type=" + ex.GetType().FullName);
            try { Console.WriteLine("msg=" + ex.Message); } catch { Console.WriteLine("msg=<unreadable>"); }
            Exception inner = ex.InnerException;
            int depth = 0;
            while (inner != null && depth < 4)
            {
                Console.WriteLine("inner[" + depth + "]=" + inner.GetType().FullName);
                try { Console.WriteLine("       " + inner.Message); } catch { }
                inner = inner.InnerException;
                depth++;
            }
            try { Console.WriteLine(ex.StackTrace); } catch { }
            Environment.Exit(9);
        }
    }

    static void RealMain()
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        Application.EnableVisualStyles();
        Application.OleRequired();   // 先初始化 OLE，再创建窗口；否则 RegisterDragDrop 会报 INVALIDHWND

        string dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EdgePeek-test");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);

        string root = Path.GetDirectoryName(Application.ExecutablePath);
        string folder = root;
        string file = Path.Combine(root, "EdgePeek.cs");
        string url = "https://www.example.com";

        // ---- 1. 新建实例，模拟拖 文件夹 + 文件 ----
        Mark("creating form");
        EdgePeek.PeekForm form = new EdgePeek.PeekForm(dir);
        Mark("form created");

        Mark("native visual + opacity defaults");
        Ok(Math.Abs(form.Opacity - 0.98) < 0.001, "默认面板不透明度为 98%");
        Ok(form.Settings.opacity == 98, "默认透明度设置已写入配置对象");
        Ok(form.Settings.language == "zh-CN", "默认语言为简体中文");
        Ok(form.Settings.density == 5, "默认布局密度为单列紧凑版本");
        Ok(form.Settings.showDeleteBadges, "删除角标默认显示");
        Ok(form.Settings.theme == "dark-gray", "默认皮肤为深灰");
        NotifyIcon iconTray = (NotifyIcon)typeof(EdgePeek.PeekForm).GetField("_tray",
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
        using (Icon expectedIcon = Icon.ExtractAssociatedIcon(typeof(EdgePeek.PeekForm).Assembly.Location))
        using (Bitmap expectedBitmap = expectedIcon.ToBitmap())
        using (Bitmap windowBitmap = form.Icon.ToBitmap())
        using (Bitmap trayBitmap = iconTray.Icon.ToBitmap())
        {
            Point iconSample = new Point(expectedBitmap.Width / 2, expectedBitmap.Height / 2);
            Color expectedPixel = expectedBitmap.GetPixel(iconSample.X, iconSample.Y);
            Ok(form.Icon.Width == expectedIcon.Width && form.Icon.Height == expectedIcon.Height &&
                windowBitmap.GetPixel(iconSample.X, iconSample.Y).Equals(expectedPixel) &&
                iconTray.Icon.Width == expectedIcon.Width && iconTray.Icon.Height == expectedIcon.Height &&
                trayBitmap.GetPixel(iconSample.X, iconSample.Y).Equals(expectedPixel),
                "窗口与托盘均使用 EdgePeek 内嵌应用图标");
        }
        Control gripVisual = (Control)typeof(EdgePeek.PeekForm).GetField("_grip",
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
        Ok(gripVisual.Height >= 24 && gripVisual.Height <= 32,
            "紧凑品牌头部高度为原设计约一半（实际 " + gripVisual.Height + "）");
        MethodInfo setOpacity = typeof(EdgePeek.PeekForm).GetMethod("SetOpacity",
            BindingFlags.Instance | BindingFlags.NonPublic);
        setOpacity.Invoke(form, new object[] { 78 });
        Ok(form.Settings.opacity == 78 && Math.Abs(form.Opacity - 0.78) < 0.001,
            "可设置 78% 不透明度并立即生效");
        setOpacity.Invoke(form, new object[] { 10 });
        Ok(form.Settings.opacity == 65 && Math.Abs(form.Opacity - 0.65) < 0.001,
            "低于 65% 时自动限制，避免不可读");
        setOpacity.Invoke(form, new object[] { 140 });
        Ok(form.Settings.opacity == 100 && Math.Abs(form.Opacity - 1.0) < 0.001,
            "高于 100% 时自动限制为不透明");
        setOpacity.Invoke(form, new object[] { 78 });
        ContextMenuStrip visualMenu = form.ContextMenuStrip;
        bool opacityMenuFound = false;
        bool opacity98Found = false;
        bool skinMenuFound = false;
        ToolStripMenuItem skinMenu = null;
        int opacityChoices = 0;
        foreach (ToolStripItem item in visualMenu.Items)
        {
            ToolStripMenuItem menuItem = item as ToolStripMenuItem;
            if (menuItem != null && menuItem.Text == "面板不透明度")
            {
                opacityMenuFound = true;
                opacityChoices = menuItem.DropDownItems.Count;
                foreach (ToolStripItem choice in menuItem.DropDownItems)
                    if (choice.Text == "98%") opacity98Found = true;
            }
        if (menuItem != null && menuItem.Text == "皮肤") { skinMenuFound = true; skinMenu = menuItem; }
        }
        Ok(opacityMenuFound && opacityChoices >= 8, "右键菜单提供多档面板不透明度");
        Ok(opacity98Found, "右键菜单提供 98% 默认档位");
        Ok(skinMenuFound && skinMenu.DropDownItems.Count == 4 &&
            skinMenu.DropDownItems[0].Text == "简洁深色" && skinMenu.DropDownItems[1].Text == "简洁浅色" &&
            skinMenu.DropDownItems[2].Text == "深海深色" && skinMenu.DropDownItems[3].Text == "深海浅色",
            "右键菜单提供简洁深色、简洁浅色、深海深色、深海浅色四种皮肤");
        Ok(((ToolStripMenuItem)skinMenu.DropDownItems[0]).Checked &&
            !((ToolStripMenuItem)skinMenu.DropDownItems[1]).Checked, "默认勾选深灰皮肤");
        FieldInfo paletteField = typeof(EdgePeek.PeekForm).GetField("_pal",
            BindingFlags.Instance | BindingFlags.NonPublic);
        object darkPalette = paletteField.GetValue(form);
        Color darkTop = (Color)darkPalette.GetType().GetField("Top").GetValue(darkPalette);
        Color darkBottom = (Color)darkPalette.GetType().GetField("Bottom").GetValue(darkPalette);
        Color darkHeader = (Color)darkPalette.GetType().GetField("Header").GetValue(darkPalette);
        Color darkCell = (Color)darkPalette.GetType().GetField("Cell").GetValue(darkPalette);
        Color darkHover = (Color)darkPalette.GetType().GetField("Hover").GetValue(darkPalette);
        Color darkBorder = (Color)darkPalette.GetType().GetField("Border").GetValue(darkPalette);
        bool darkMatches = darkTop == Color.FromArgb(43, 43, 43) && darkBottom == Color.FromArgb(37, 37, 37) &&
            darkHover == Color.FromArgb(58, 58, 58) && darkBorder == Color.FromArgb(72, 72, 72);
        Ok(form.Settings.theme == "dark-gray" && darkHeader == darkBottom && darkCell == darkBottom && darkMatches,
            "默认使用固定深灰皮肤且头部与主体背景一致");
        Ok(File.Exists(Path.Combine(dir, "config.json")) &&
            File.ReadAllText(Path.Combine(dir, "config.json"), Encoding.UTF8).IndexOf("\"theme\":\"dark-gray\"") >= 0,
            "默认深灰主题已写入配置");
        FieldInfo formMenuField = typeof(EdgePeek.PeekForm).GetField("_menu",
            BindingFlags.Instance | BindingFlags.NonPublic);
        ContextMenuStrip formMenu = (ContextMenuStrip)formMenuField.GetValue(form);
        FieldInfo menuScaleField = typeof(EdgePeek.PeekForm).GetField("_s",
            BindingFlags.Instance | BindingFlags.NonPublic);
        float menuScale = (float)menuScaleField.GetValue(form);
        Ok(formMenu != null && Math.Abs(formMenu.Font.SizeInPoints - 9f * menuScale) < 0.01f,
            "右键菜单字体按 DPI 缩放显示");
        skinMenu.DropDownItems[1].PerformClick();
        object lightPalette = paletteField.GetValue(form);
        Color lightTop = (Color)lightPalette.GetType().GetField("Top").GetValue(lightPalette);
        Color lightBottom = (Color)lightPalette.GetType().GetField("Bottom").GetValue(lightPalette);
        Color lightHover = (Color)lightPalette.GetType().GetField("Hover").GetValue(lightPalette);
        Color lightText = (Color)lightPalette.GetType().GetField("Text").GetValue(lightPalette);
        Color lightBorder = (Color)lightPalette.GetType().GetField("Border").GetValue(lightPalette);
        Ok(form.Settings.theme == "light-gray" && lightTop == Color.FromArgb(246, 246, 246) &&
            lightBottom == Color.FromArgb(255, 255, 255) && lightHover == Color.FromArgb(240, 240, 240) &&
            lightText == Color.FromArgb(32, 32, 32) && lightBorder == Color.FromArgb(216, 216, 216),
            "点击浅灰皮肤后立即应用浅灰配色");
        EdgePeek.PeekForm lightReload = new EdgePeek.PeekForm(dir);
        object lightReloadPalette = paletteField.GetValue(lightReload);
        Color lightReloadTop = (Color)lightReloadPalette.GetType().GetField("Top").GetValue(lightReloadPalette);
        Ok(lightReload.Settings.theme == "light-gray" && lightReloadTop == Color.FromArgb(246, 246, 246),
            "重启后从磁盘加载仍保持浅灰皮肤");
        lightReload.Dispose();
        MethodInfo setTheme = typeof(EdgePeek.PeekForm).GetMethod("SetTheme",
            BindingFlags.Instance | BindingFlags.NonPublic);
        setTheme.Invoke(form, new object[] { "dark-gray" });
        EdgePeek.PeekForm darkReload = new EdgePeek.PeekForm(dir);
        object darkReloadPalette = paletteField.GetValue(darkReload);
        Color darkReloadTop = (Color)darkReloadPalette.GetType().GetField("Top").GetValue(darkReloadPalette);
        Color darkReloadBottom = (Color)darkReloadPalette.GetType().GetField("Bottom").GetValue(darkReloadPalette);
        Ok(darkReload.Settings.theme == "dark-gray" && darkReloadTop == Color.FromArgb(43, 43, 43) &&
            darkReloadBottom == Color.FromArgb(37, 37, 37),
            "切回深灰后重启仍保持深灰皮肤");
        darkReload.Dispose();
        setTheme.Invoke(form, new object[] { "ocean-dark" });
        object oceanDarkPalette = paletteField.GetValue(form);
        Color oceanDarkTop = (Color)oceanDarkPalette.GetType().GetField("Top").GetValue(oceanDarkPalette);
        Color oceanDarkCell = (Color)oceanDarkPalette.GetType().GetField("Cell").GetValue(oceanDarkPalette);
        Color oceanDarkHover = (Color)oceanDarkPalette.GetType().GetField("Hover").GetValue(oceanDarkPalette);
        Color oceanDarkAccent = (Color)oceanDarkPalette.GetType().GetField("Accent").GetValue(oceanDarkPalette);
        Color oceanDarkHoverLine = (Color)oceanDarkPalette.GetType().GetField("HoverLine").GetValue(oceanDarkPalette);
        Ok(form.Settings.theme == "ocean-dark" && oceanDarkTop == Color.FromArgb(18, 49, 54) &&
            oceanDarkCell == Color.FromArgb(27, 59, 66) && oceanDarkHover == Color.FromArgb(46, 86, 91) &&
            oceanDarkAccent == Color.FromArgb(127, 216, 206) && oceanDarkHoverLine != Color.Empty,
            "点击深海深色皮肤立即应用海雾青配色和悬停描边");
        FieldInfo hostField = typeof(EdgePeek.PeekForm).GetField("_host",
            BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo gripField = typeof(EdgePeek.PeekForm).GetField("_grip",
            BindingFlags.Instance | BindingFlags.NonPublic);
        bool oceanDarkImageBack = (bool)oceanDarkPalette.GetType().GetField("ImageBack").GetValue(oceanDarkPalette);
        Control oceanDarkHost = (Control)hostField.GetValue(form);
        Control oceanDarkGrip = (Control)gripField.GetValue(form);
        Ok(oceanDarkImageBack && oceanDarkHost.BackColor == Color.Transparent &&
            oceanDarkGrip.BackColor == Color.Transparent,
            "深海深色开启海面背景图且头部与容器透出背景");
        EdgePeek.PeekForm oceanDarkReload = new EdgePeek.PeekForm(dir);
        object oceanDarkReloadPalette = paletteField.GetValue(oceanDarkReload);
        Color oceanDarkReloadTop = (Color)oceanDarkReloadPalette.GetType().GetField("Top").GetValue(oceanDarkReloadPalette);
        Ok(oceanDarkReload.Settings.theme == "ocean-dark" &&
            oceanDarkReloadTop == Color.FromArgb(18, 49, 54),
            "重启后从磁盘加载仍保持深海深色皮肤");
        oceanDarkReload.Dispose();
        setTheme.Invoke(form, new object[] { "ocean-light" });
        object oceanLightPalette = paletteField.GetValue(form);
        Color oceanLightTop = (Color)oceanLightPalette.GetType().GetField("Top").GetValue(oceanLightPalette);
        Color oceanLightCell = (Color)oceanLightPalette.GetType().GetField("Cell").GetValue(oceanLightPalette);
        Color oceanLightHover = (Color)oceanLightPalette.GetType().GetField("Hover").GetValue(oceanLightPalette);
        Color oceanLightText = (Color)oceanLightPalette.GetType().GetField("Text").GetValue(oceanLightPalette);
        Color oceanLightHoverText = (Color)oceanLightPalette.GetType().GetField("HoverText").GetValue(oceanLightPalette);
        Ok(form.Settings.theme == "ocean-light" && oceanLightTop == Color.FromArgb(222, 240, 236) &&
            oceanLightCell == Color.FromArgb(255, 255, 255) && oceanLightHover == Color.FromArgb(21, 87, 94) &&
            oceanLightHoverText != oceanLightText,
            "点击深海浅色皮肤立即应用浅滩配色，悬停时文字反转");
        EdgePeek.PeekForm oceanLightReload = new EdgePeek.PeekForm(dir);
        object oceanLightReloadPalette = paletteField.GetValue(oceanLightReload);
        Color oceanLightReloadTop = (Color)oceanLightReloadPalette.GetType().GetField("Top").GetValue(oceanLightReloadPalette);
        Ok(oceanLightReload.Settings.theme == "ocean-light" &&
            oceanLightReloadTop == Color.FromArgb(222, 240, 236),
            "重启后从磁盘加载仍保持深海浅色皮肤");
        oceanLightReload.Dispose();
        string unknownThemeDir = Path.Combine(dir, "unknown-theme");
        Directory.CreateDirectory(unknownThemeDir);
        File.WriteAllText(Path.Combine(unknownThemeDir, "config.json"),
            "{\"theme\":\"ocean-bogus\"}", new UTF8Encoding(false));
        EdgePeek.PeekForm unknownTheme = new EdgePeek.PeekForm(unknownThemeDir);
        Ok(unknownTheme.Settings.theme == "dark-gray",
            "未知主题值自动迁移为深灰");
        unknownTheme.Dispose();
        setTheme.Invoke(form, new object[] { "dark-gray" });
        object grayBackPalette = paletteField.GetValue(form);
        bool grayImageBack = (bool)grayBackPalette.GetType().GetField("ImageBack").GetValue(grayBackPalette);
        Control grayBackHost = (Control)hostField.GetValue(form);
        Control grayBackGrip = (Control)gripField.GetValue(form);
        Ok(!grayImageBack && grayBackHost.BackColor == Color.FromArgb(37, 37, 37) &&
            grayBackGrip.BackColor == Color.FromArgb(37, 37, 37),
            "切回简洁深色后恢复纯色背景且不再使用背景图");
        string legacyThemeDir = Path.Combine(dir, "legacy-theme");
        Directory.CreateDirectory(legacyThemeDir);
        string[] legacyThemes = new string[] { "system", "gray" };
        for (int i = 0; i < legacyThemes.Length; i++)
        {
            string legacyPath = Path.Combine(legacyThemeDir, i.ToString());
            Directory.CreateDirectory(legacyPath);
            File.WriteAllText(Path.Combine(legacyPath, "config.json"),
                "{\"theme\":\"" + legacyThemes[i] + "\"}", new UTF8Encoding(false));
            EdgePeek.PeekForm legacyTheme = new EdgePeek.PeekForm(legacyPath);
            Ok(legacyTheme.Settings.theme == "dark-gray",
                "旧主题配置 " + legacyThemes[i] + " 自动迁移为深灰");
            legacyTheme.Dispose();
        }

        // ---- 0. OLE 拖放目标注册探针（黑盒验证 AllowDrop 是否真的生效） ----
        Control host0 = FindHost(form);
        IntPtr hwndForm = form.Handle;   // 强制创建句柄，触发 WinForms 的注册逻辑
        IntPtr hwndHost = host0.Handle;
        Control hint0 = null;
        foreach (Control c in host0.Controls) if (c is Label) hint0 = c;
        Console.WriteLine("INFO  OLE探针(窗体)=" + IsDropTarget(hwndForm));
        Console.WriteLine("INFO  OLE探针(背板)=" + IsDropTarget(hwndHost));
        Console.WriteLine("INFO  OLE探针(提示区)=" + (hint0 != null && IsDropTarget(hint0.Handle)));

        Mark("drop filedrop");
        DataObject d1 = new DataObject();
        d1.SetData(DataFormats.FileDrop, new string[] { folder, file });
        SimDrop(form, d1, "filedrop");
        Mark("drop 1 done");
        object cfg = GetCfg(form);
        Ok(ItemCount(cfg) == 2, "拖入 文件夹+文件 => 2 项（实际 " + ItemCount(cfg) + "）");

        // ---- 2. 模拟文本拖放（网址） ----
        DataObject d2 = new DataObject();
        d2.SetData(DataFormats.Text, url + "\r\n");
        SimDrop(form, d2, "text");
        Ok(ItemCount(cfg) == 3, "文本拖入 网址 => 3 项（实际 " + ItemCount(cfg) + "）");

        // ---- 3. 重复拖同一文件夹（去重） ----
        DataObject d3 = new DataObject();
        d3.SetData(DataFormats.FileDrop, new string[] { folder });
        SimDrop(form, d3, "dup");
        Ok(ItemCount(cfg) == 3, "重复拖入同一文件夹不重复（实际 " + ItemCount(cfg) + "）");
        Ok(ItemAt(cfg, 0) == folder, "第 1 项是文件夹路径");

        Control host = FindHost(form);
        Control cell0 = FindCell(host, 0);
        Ok(cell0 != null, "找到第 1 个图标单元格");
        Ok(cell0 != null && cell0.Width >= 84 && cell0.Height >= 52,
            "第一稿使用紧凑大图标单元格（实际 " + (cell0 == null ? 0 : cell0.Width) + "x" + (cell0 == null ? 0 : cell0.Height) + "）");
        Ok(host.Padding.Top <= Math.Round(8 * (cell0 == null ? 1 : cell0.Width / 88f)) + 1 &&
            host.Padding.Bottom <= Math.Round(8 * (cell0 == null ? 1 : cell0.Width / 88f)) + 1,
            "容器上下内距收紧到约 8 设计像素");
        ToolTip pathTip = (ToolTip)typeof(EdgePeek.PeekForm).GetField("_pathTip",
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
        Ok(pathTip != null && cell0 != null && pathTip.GetToolTip(cell0) == folder,
            "图标悬停提示显示完整文件路径");
        Ok(pathTip != null && cell0 != null && cell0.Controls.Count > 0 &&
            pathTip.GetToolTip(cell0.Controls[0]) == folder, "删除按钮悬停也显示完整路径");
        Console.WriteLine("INFO  OLE探针(图标)=" + (cell0 != null && IsDropTarget(cell0.Handle)));

        // ---- 4. 配置已落盘 ----
        string cfgPath = Path.Combine(dir, "config.json");
        Ok(File.Exists(cfgPath), "config.json 已写入");
        int diskCount = -1;
        if (File.Exists(cfgPath))
        {
            using (FileStream fs = File.OpenRead(cfgPath))
            {
                DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(EdgePeek.Config));
                EdgePeek.Config c = (EdgePeek.Config)ser.ReadObject(fs);
                diskCount = c.items.Count;
                Ok(c.opacity == 78, "磁盘配置包含不透明度设置（实际 " + c.opacity + "%）");
            }
            Ok(diskCount == 3, "磁盘上的配置有 3 项（实际 " + diskCount + "）");
        }

        // ---- 5. 点 × 删除第 2 项 ----
        Mark("sim click X");
        Control cell1 = FindCell(host, 1);
        Ok(cell1 != null && cell1.Controls.Count > 0, "找到第 2 个图标及其 × 按钮");
        if (cell1 != null && cell1.Controls.Count > 0)
        {
            Control x = cell1.Controls[0];
            float scale = cell1.Width / 88f;
            int expectedLeft = cell1.Width - x.Width - (int)Math.Round(4 * scale);
            int expectedTop = (int)Math.Round(2 * scale);
            Ok(Math.Abs(x.Left - expectedLeft) <= 2 && Math.Abs(x.Top - expectedTop) <= 2,
                "删除按钮位于格子右上角");
            Ok(x.Width <= Math.Round(16 * scale) + 1 && x.Height <= Math.Round(16 * scale) + 1,
                "删除按钮使用顶部同款细线叉号（实际 " + x.Width + "x" + x.Height + "）");
            Point hoverCursor = Cursor.Position;
            try
            {
                Cursor.Position = cell1.PointToScreen(new Point(cell1.Width / 2, cell1.Height / 2));
                typeof(Control).GetMethod("OnMouseEnter", BindingFlags.Instance | BindingFlags.NonPublic,
                    null, new Type[] { typeof(EventArgs) }, null).Invoke(cell1, new object[] { EventArgs.Empty });
                Application.DoEvents();
                Ok(IsOwnVisible(x), "悬停格子时显示细线删除按钮");
                typeof(Control).GetMethod("OnMouseDown", BindingFlags.Instance | BindingFlags.NonPublic,
                    null, new Type[] { typeof(MouseEventArgs) }, null).Invoke(cell1,
                    new object[] { new MouseEventArgs(MouseButtons.Right, 1, 5, 5, 0) });
                Application.DoEvents();
                Ok(!IsOwnVisible(x), "右键图标时立即清除悬停高亮和删除角标");
                Cursor.Position = new Point(form.Left - 30, form.Top - 30);
                typeof(Control).GetMethod("OnMouseLeave", BindingFlags.Instance | BindingFlags.NonPublic,
                    null, new Type[] { typeof(EventArgs) }, null).Invoke(cell1, new object[] { EventArgs.Empty });
                Application.DoEvents();
                Ok(!IsOwnVisible(x), "快速离开格子后删除按钮可靠隐藏");
            }
            finally { Cursor.Position = hoverCursor; }
            Ok(x.Region == null && cell1.Region == null, "格子与删除按钮不使用锯齿 Region 裁剪");
            SimClick(x);
            Ok(ItemCount(cfg) == 2, "点击删除后立即移除且不弹确认（实际 " + ItemCount(cfg) + "）");
            Ok(ItemCount(cfg) > 1 && ItemAt(cfg, 1) == url, "删除的是第 2 项（网址仍保留）");
            string deleteBackupPath = cfgPath + ".bak";
            bool deleteBackupOk = false;
            int deleteBackupCount = -1;
            object deleteBackupCfg = null;
            if (File.Exists(deleteBackupPath))
            {
                using (FileStream fs = File.OpenRead(deleteBackupPath))
                {
                    deleteBackupCfg = new DataContractJsonSerializer(typeof(EdgePeek.Config)).ReadObject(fs);
                    deleteBackupCount = ItemCount(deleteBackupCfg);
                    deleteBackupOk = deleteBackupCount == 3 && ItemAt(deleteBackupCfg, 1) == file;
                }
            }
            Ok(deleteBackupOk, "删除前配置已自动备份，可恢复被移除条目");
            Ok(!File.Exists(cfgPath + ".tmp"), "原子保存后不残留临时文件");
        }

        Mark("delete badge visibility option");
        {
            ToolStripMenuItem badgeItem = FindMenuItem(form.ContextMenuStrip.Items, "图标显示删除角标");
            Ok(badgeItem != null && badgeItem.Checked, "右键菜单提供默认开启的删除角标开关");
            if (badgeItem != null)
            {
                Control badgeHost = FindHost(form);
                Control oldBadgeCell = FindCell(badgeHost, 0);
                badgeItem.Checked = false;
                Control rebuiltHost = FindHost(form);
                Control badgeCell = FindCell(rebuiltHost, 0);
                Ok(!form.Settings.showDeleteBadges && badgeCell != null,
                    "关闭删除角标后设置立即保存并重建图标");
                Ok(oldBadgeCell != null && ReferenceEquals(oldBadgeCell, badgeCell) && !oldBadgeCell.IsDisposed,
                    "重建复用现有图标控件，不再重复创建原生句柄");
                if (badgeCell != null)
                {
                    Control badge = badgeCell.Controls[0];
                    Point badgeCursor = Cursor.Position;
                    try
                    {
                        Cursor.Position = badgeCell.PointToScreen(new Point(badgeCell.Width / 2, badgeCell.Height / 2));
                        typeof(Control).GetMethod("OnMouseEnter", BindingFlags.Instance | BindingFlags.NonPublic,
                            null, new Type[] { typeof(EventArgs) }, null).Invoke(badgeCell, new object[] { EventArgs.Empty });
                        Application.DoEvents();
                        Ok(!IsOwnVisible(badge), "关闭后悬停图标也不会显示删除角标");
                    }
                    finally { Cursor.Position = badgeCursor; }
                }
                badgeItem.Checked = true;
                Control restoredHost = FindHost(form);
                Control restoredCell = FindCell(restoredHost, 0);
                Ok(form.Settings.showDeleteBadges && restoredCell != null,
                    "重新开启删除角标后恢复悬停显示行为");
            }
        }

        // ---- 6. 点图标打开 .bat（落盘证据，证明“点一下真的执行了”） ----
        Mark("prepare marker.bat");
        string batDir = Path.Combine(Path.GetTempPath(), "edgepeek-test");
        Directory.CreateDirectory(batDir);
        string bat = Path.Combine(batDir, "marker.bat");
        string result = Path.Combine(batDir, "marker.result");
        if (File.Exists(result)) File.Delete(result);
        File.WriteAllText(bat, "@echo off\r\necho ok>\"" + result + "\"\r\n");

        Mark("drop marker.bat");
        DataObject d4 = new DataObject();
        d4.SetData(DataFormats.FileDrop, new string[] { bat });
        SimDrop(form, d4, "bat");
        Ok(ItemCount(cfg) == 3, "追加 marker.bat => 3 项（实际 " + ItemCount(cfg) + "）");
        Control cellBat = FindCell(host, 2);
        Ok(cellBat != null, "找到 marker.bat 图标（第 3 个）");
        if (cellBat != null)
        {
            Mark("sim click bat icon");
            SimClick(cellBat);
            bool appeared = false;
            for (int i = 0; i < 40 && !appeared; i++)
            {
                System.Threading.Thread.Sleep(250);
                if (File.Exists(result)) appeared = true;
            }
            string body = appeared ? File.ReadAllText(result).Trim() : "";
            Ok(appeared && body == "ok", "点图标执行了目标（结果文件 " + appeared + " 内容 '" + body + "'）");
            if (File.Exists(result)) File.Delete(result);

            // 回归：右键点击不得执行图标（WinForms 的 MouseClick 对右键同样触发）
            SimRightClick(cellBat);
            System.Threading.Thread.Sleep(700);
            Application.DoEvents();
            Ok(!File.Exists(result), "右键点击图标只弹菜单、不会自动运行");
            if (File.Exists(result)) File.Delete(result);
        }

        // ---- 8. 右键单元格菜单（自定义 OnControlAdded 挂载，必须验证） ----
        Mark("open cell context menu");
        Control cell0c = FindCell(host, 0);
        Ok(cell0c != null, "刷新后仍能找到图标（菜单测试用）");
        if (cell0c != null)
        {
            // 回归：显式弹出共享菜单（不依赖自动 WM_CONTEXTMENU）。
            // 作为本进程第一个弹出的菜单，避免被待关闭的旧菜单干扰。
            MethodInfo showCellMenu = typeof(EdgePeek.PeekForm).GetMethod("ShowCellContextMenu",
                BindingFlags.Instance | BindingFlags.NonPublic, null,
                new Type[] { typeof(Control), typeof(Point) }, null);
            showCellMenu.Invoke(form, new object[] { cell0c, new Point(400, 400) });
            Application.DoEvents();
            FieldInfo sharedField = typeof(EdgePeek.PeekForm).GetField("_sharedCellMenu",
                BindingFlags.Instance | BindingFlags.NonPublic);
            ContextMenuStrip sharedMenu = sharedField != null ? (ContextMenuStrip)sharedField.GetValue(form) : null;
            ContextMenuStrip rcMenu = ((EdgePeek.PeekForm)form).LastCellMenu;
            Ok(sharedMenu != null && ReferenceEquals(sharedMenu, rcMenu) && sharedMenu.Visible,
                "右键显式弹出共享菜单且可见（右键稳定，不再偶发无反应）");
            if (sharedMenu != null) sharedMenu.Close();
            System.Threading.Thread.Sleep(300);
            Application.DoEvents();

            MethodInfo mk = typeof(EdgePeek.PeekForm).GetMethod("BuildCellMenu",
                BindingFlags.Instance | BindingFlags.NonPublic, null,
                new Type[] { typeof(int), typeof(Point) }, null);
            mk.Invoke(form, new object[] { 0, new Point(400, 400) });
            Application.DoEvents();
            ContextMenuStrip mm = ((EdgePeek.PeekForm)form).LastCellMenu;
            Ok(mm != null, "BuildCellMenu 已创建菜单");
            Ok(mm != null && mm.Visible, "菜单已弹出可见");
            StringBuilder sbm = new StringBuilder();
            if (mm != null)
            {
                foreach (ToolStripItem ti in mm.Items) sbm.Append(ti.Text).Append("|");
            }
            Ok(mm != null && mm.Items.Count >= 4, "菜单项 >=4（实际 " + (mm == null ? 0 : mm.Items.Count) + "）");
            Ok(sbm.ToString().Contains("打开") && sbm.ToString().Contains("移除"),
                "菜单含『打开』『移除』：" + sbm.ToString());
            if (mm != null) mm.Close();
        }

        // ---- 9. 重命名（inline TextBox + 落盘） ----
        Mark("rename test");
        Control cellR = FindCell(host, 0);
        Ok(cellR != null, "找到待重命名的图标");
        if (cellR != null)
        {
            MethodInfo sr = typeof(EdgePeek.PeekForm).GetMethod("StartRename",
                BindingFlags.Instance | BindingFlags.NonPublic, null, new Type[] { typeof(int) }, null);
            sr.Invoke(form, new object[] { 0 });
            TextBox tb = null;
            foreach (Control c in cellR.Controls) if (c is TextBox) tb = (TextBox)c;
            Ok(tb != null, "重命名输入框已出现");
            if (tb != null)
            {
                tb.Text = "自定义名字";
                MethodInfo kd = typeof(Control).GetMethod("OnKeyDown",
                    BindingFlags.Instance | BindingFlags.NonPublic, null, new Type[] { typeof(KeyEventArgs) }, null);
                kd.Invoke(tb, new object[] { new KeyEventArgs(Keys.Enter) });
                object cfgNow = GetCfg(form);
                Ok(ItemAt(cfgNow, 0) == folder, "重命名不改变目标路径");
                object list = cfgNow.GetType().GetField("items").GetValue(cfgNow);
                object entry0 = ((System.Collections.IList)list)[0];
                string custom = (string)entry0.GetType().GetField("n").GetValue(entry0);
                Ok(custom == "自定义名字", "自定义名称已写入条目（实际 " + custom + "）");
            }
        }

        // ---- 10. 图钉置顶 + 自由位置持久化 ----
        Mark("pin + position test");
        Control pinC = (Control)typeof(EdgePeek.PeekForm).GetField("_pin",
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
        Control gripC = (Control)typeof(EdgePeek.PeekForm).GetField("_grip",
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
        Ok(IsOwnVisible(pinC), "未置顶时图钉也常驻显示");
        Ok(pinC.Parent == gripC, "图钉已挂载到头部");
        typeof(Control).GetMethod("OnMouseLeave", BindingFlags.Instance | BindingFlags.NonPublic,
            null, new Type[] { typeof(EventArgs) }, null).Invoke(pinC, new object[] { EventArgs.Empty });
        Ok(IsOwnVisible(pinC), "鼠标离开后图钉仍保持显示");
        MethodInfo omc2 = typeof(Control).GetMethod("OnMouseClick",
            BindingFlags.Instance | BindingFlags.NonPublic, null, new Type[] { typeof(MouseEventArgs) }, null);
        omc2.Invoke(pinC, new object[] { new MouseEventArgs(MouseButtons.Left, 1, 5, 5, 0) });
        Ok(form.Settings.pinned && form.TopMost, "点图钉后置顶生效");
        Control minC = (Control)typeof(EdgePeek.PeekForm).GetField("_minimizeButton",
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
        Control closeC = (Control)typeof(EdgePeek.PeekForm).GetField("_closeButton",
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
        Ok(minC != null && minC.Width >= 20, "头部已添加最小化按钮");
        Ok(closeC != null && closeC.Width >= 20, "头部已添加关闭按钮");
        form.Settings.cx = 321; form.Settings.cy = 222;
        typeof(EdgePeek.PeekForm).GetMethod("Position", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(form, null);
        Ok(form.Left == 321 && form.Top == 222, "面板可拖动到任意位置（实际 " + form.Left + "," + form.Top + "）");
        typeof(EdgePeek.PeekForm).GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(form, null);

        // ---- 7. 重新加载：持久化 ----
        Mark("reload form2");
        EdgePeek.PeekForm form2 = new EdgePeek.PeekForm(dir);
        Mark("form2 created");
        object cfg2 = GetCfg(form2);
        Ok(ItemCount(cfg2) == 3, "新实例从磁盘读到 3 项（实际 " + ItemCount(cfg2) + "）");
        Ok(ItemAt(cfg2, 0) == folder && ItemAt(cfg2, 1) == url && ItemAt(cfg2, 2) == bat,
            "持久化路径顺序正确");
        Ok(form2.Settings.pinned, "图钉置顶状态持久化");
        Ok(form2.Settings.opacity == 78 && Math.Abs(form2.Opacity - 0.78) < 0.001,
            "面板不透明度持久化（实际 " + form2.Settings.opacity + "%）");
        Ok(form2.Left == 321 && form2.Top == 222, "自由位置持久化（实际 " + form2.Left + "," + form2.Top + "）");

        Mark("language switch test");
        Type localization = typeof(EdgePeek.PeekForm).Assembly.GetType("EdgePeek.L");
        MethodInfo setLanguage = localization.GetMethod("SetLanguage", BindingFlags.Static | BindingFlags.Public);
        MethodInfo translate = localization.GetMethod("T", BindingFlags.Static | BindingFlags.Public);
        setLanguage.Invoke(null, new object[] { "zh-CN" });
        Ok((string)translate.Invoke(null, new object[] { "DropHere" }) == "把文件拖到这里\r\n创建快捷方式",
            "空状态提示把文件拖到这里创建快捷方式");
        setLanguage.Invoke(null, new object[] { "en-US" });
        Ok((string)translate.Invoke(null, new object[] { "DropHere" }) == "Drop files here\r\nto add them",
            "英文空状态提示同步更新");
        setLanguage.Invoke(null, new object[] { "fr-FR" });
        Ok((string)translate.Invoke(null, new object[] { "DropHere" }) == "Déposez des fichiers\r\npour les ajouter",
            "法文空状态提示同步更新");
        setLanguage.Invoke(null, new object[] { "ru-RU" });
        Ok((string)translate.Invoke(null, new object[] { "DropHere" }) == "Перетащите файлы сюда,\r\nчтобы создать ярлык",
            "俄文空状态提示同步更新");
        setLanguage.Invoke(null, new object[] { "zh-CN" });
        ToolStripMenuItem languageMenu = FindMenuItem(form2.ContextMenuStrip.Items, "语言");
        ToolStripMenuItem englishItem = languageMenu == null ? null : FindMenuItem(languageMenu.DropDownItems, "English");
        ToolStripMenuItem frenchItem = languageMenu == null ? null : FindMenuItem(languageMenu.DropDownItems, "Français");
        ToolStripMenuItem russianItem = languageMenu == null ? null : FindMenuItem(languageMenu.DropDownItems, "Русский");
        Ok(languageMenu != null && englishItem != null && frenchItem != null && russianItem != null &&
            languageMenu.DropDownItems.Count == 4,
            "右键菜单提供简体中文、English、Français、Русский 四种语言");
        if (englishItem != null) englishItem.PerformClick();
        Application.DoEvents();
        Ok(form2.Settings.language == "en-US", "切换英文后语言设置立即生效");
        Ok(FindMenuItem(form2.ContextMenuStrip.Items, "Always on top") != null,
            "表单菜单切换为英文");
        NotifyIcon tray2 = (NotifyIcon)typeof(EdgePeek.PeekForm).GetField("_tray",
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form2);
        Ok(tray2.ContextMenuStrip != null && tray2.ContextMenuStrip.Items.Count > 0 &&
            tray2.ContextMenuStrip.Items[0].Text == "Show panel", "托盘菜单切换为英文");
        MethodInfo cellMenuMethod = typeof(EdgePeek.PeekForm).GetMethod("CellMenu",
            BindingFlags.Instance | BindingFlags.NonPublic);
        ContextMenuStrip englishCellMenu = (ContextMenuStrip)cellMenuMethod.Invoke(form2, new object[] { 0 });
        Ok(FindMenuItem(englishCellMenu.Items, "Open") != null &&
            FindMenuItem(englishCellMenu.Items, "Remove") != null, "图标右键菜单切换为英文");
        englishCellMenu.Dispose();
        EdgePeek.PeekForm form5 = new EdgePeek.PeekForm(dir);
        Ok(form5.Settings.language == "en-US" && FindMenuItem(form5.ContextMenuStrip.Items, "Always on top") != null,
            "英文语言设置重新加载后保持");
        ToolStripMenuItem frenchSwitch = FindMenuItem(form5.ContextMenuStrip.Items, "Français");
        if (frenchSwitch != null) frenchSwitch.PerformClick();
        Application.DoEvents();
        Ok(form5.Settings.language == "fr-FR", "切换法语后语言设置立即生效");
        Ok(FindMenuItem(form5.ContextMenuStrip.Items, "Toujours au premier plan") != null &&
            FindMenuItem(form5.ContextMenuStrip.Items, "Langue") != null, "表单菜单切换为法语");
        NotifyIcon tray5 = (NotifyIcon)typeof(EdgePeek.PeekForm).GetField("_tray",
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form5);
        Ok(tray5.ContextMenuStrip != null && tray5.ContextMenuStrip.Items.Count > 0 &&
            tray5.ContextMenuStrip.Items[0].Text == "Afficher le panneau", "托盘菜单切换为法语");
        ContextMenuStrip frenchCellMenu = (ContextMenuStrip)cellMenuMethod.Invoke(form5, new object[] { 0 });
        Ok(FindMenuItem(frenchCellMenu.Items, "Ouvrir") != null &&
            FindMenuItem(frenchCellMenu.Items, "Retirer") != null, "图标右键菜单切换为法语");
        frenchCellMenu.Dispose();
        EdgePeek.PeekForm form6 = new EdgePeek.PeekForm(dir);
        Ok(form6.Settings.language == "fr-FR" && FindMenuItem(form6.ContextMenuStrip.Items, "Toujours au premier plan") != null,
            "法语语言设置重新加载后保持");
        ToolStripMenuItem russianSwitch = FindMenuItem(form6.ContextMenuStrip.Items, "Русский");
        if (russianSwitch != null) russianSwitch.PerformClick();
        Application.DoEvents();
        Ok(form6.Settings.language == "ru-RU", "切换俄语后语言设置立即生效");
        Ok(FindMenuItem(form6.ContextMenuStrip.Items, "Поверх всех окон") != null &&
            FindMenuItem(form6.ContextMenuStrip.Items, "Язык") != null, "表单菜单切换为俄语");
        NotifyIcon tray6 = (NotifyIcon)typeof(EdgePeek.PeekForm).GetField("_tray",
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form6);
        Ok(tray6.ContextMenuStrip != null && tray6.ContextMenuStrip.Items.Count > 0 &&
            tray6.ContextMenuStrip.Items[0].Text == "Показать панель", "托盘菜单切换为俄语");
        ContextMenuStrip russianCellMenu = (ContextMenuStrip)cellMenuMethod.Invoke(form6, new object[] { 0 });
        Ok(FindMenuItem(russianCellMenu.Items, "Открыть") != null &&
            FindMenuItem(russianCellMenu.Items, "Удалить") != null, "图标右键菜单切换为俄语");
        russianCellMenu.Dispose();
        EdgePeek.PeekForm form7 = new EdgePeek.PeekForm(dir);
        Ok(form7.Settings.language == "ru-RU" && FindMenuItem(form7.ContextMenuStrip.Items, "Поверх всех окон") != null,
            "俄语语言设置重新加载后保持");
        ToolStripMenuItem chineseItem = FindMenuItem(form7.ContextMenuStrip.Items, "简体中文");
        if (chineseItem != null) chineseItem.PerformClick();
        Application.DoEvents();
        Ok(form7.Settings.language == "zh-CN" && FindMenuItem(form7.ContextMenuStrip.Items, "固定在所有窗口最前") != null,
            "可从俄语切回简体中文");
        form7.Dispose();
        form6.Dispose();
        form5.Dispose();

        Mark("old narrow layout migration");
        string narrowDir = Path.Combine(dir, "narrow");
        Directory.CreateDirectory(narrowDir);
        EdgePeek.Config narrowCfg = new EdgePeek.Config();
        narrowCfg.items = form2.Settings.items;
        narrowCfg.cx = 100; narrowCfg.cy = 100;
        narrowCfg.w = 240; narrowCfg.h = 900;
        string narrowJson;
        using (MemoryStream ms = new MemoryStream())
        {
            new DataContractJsonSerializer(typeof(EdgePeek.Config)).WriteObject(ms, narrowCfg);
            narrowJson = Encoding.UTF8.GetString(ms.ToArray());
        }
        narrowJson = Regex.Replace(narrowJson, ",\"opacity\"\\s*:\\s*\\d+", "");
        Ok(narrowJson.IndexOf("\"opacity\"", StringComparison.OrdinalIgnoreCase) < 0,
            "旧窄配置样本已移除不透明度字段");
        File.WriteAllText(Path.Combine(narrowDir, "config.json"), narrowJson, new UTF8Encoding(false));
        EdgePeek.PeekForm form3 = new EdgePeek.PeekForm(narrowDir);
        Control narrowHost = FindHost(form3);
        Ok(form3.Width >= 212 && narrowHost.Controls.Count > 1 && narrowHost.Controls[0].Top == narrowHost.Controls[1].Top,
            "旧窄配置自动扩展为至少两列（实际 " + form3.Width + "x" + form3.Height + "）");
        Ok(form3.Height < 900 && form3.Left == 100 && form3.Top == 100,
            "旧窄配置高度重新适应内容并保留位置");
        Ok(form3.Settings.opacity == 98, "旧配置迁移后使用 98% 默认不透明度");
        form3.Settings.w = 240;
        form3.Settings.h = 400;
        typeof(EdgePeek.PeekForm).GetMethod("Position", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(form3, null);
        Ok(form3.Width == 240, "迁移完成后允许手动缩窄面板（实际 " + form3.Width + "）");
        form3.Dispose();

        Mark("compact density migration");
        string densityDir = Path.Combine(dir, "density");
        Directory.CreateDirectory(densityDir);
        EdgePeek.Config densityCfg = form2.Settings;
        densityCfg.density = 4;
        densityCfg.w = 240;
        densityCfg.h += 100;
        densityCfg.panels[0].w = densityCfg.w;
        densityCfg.panels[0].h = densityCfg.h;
        string densityJson;
        using (MemoryStream ms = new MemoryStream())
        {
            new DataContractJsonSerializer(typeof(EdgePeek.Config)).WriteObject(ms, densityCfg);
            densityJson = Encoding.UTF8.GetString(ms.ToArray());
        }
        File.WriteAllText(Path.Combine(densityDir, "config.json"), densityJson, new UTF8Encoding(false));
        EdgePeek.PeekForm form4 = new EdgePeek.PeekForm(densityDir);
        Control densityHost = FindHost(form4);
        int densityBottom = 0;
        foreach (Control c in densityHost.Controls)
            densityBottom = Math.Max(densityBottom, c.Bottom + c.Margin.Bottom);
        int densityAvailable = form4.Height - gripC.Height;
        Ok(form4.Height < densityCfg.h, "旧面板高度按紧凑密度一次性收紧");
        Ok(form4.Width <= 220 && densityHost.Controls.Count > 1 &&
            densityHost.Controls[0].Top == densityHost.Controls[1].Top,
            "旧面板升级为紧凑两列布局（实际 " + form4.Width + "x" + form4.Height + "）");
        Ok(densityAvailable >= densityHost.Padding.Top + densityBottom &&
            densityAvailable <= densityHost.Padding.Top + densityBottom + densityHost.Padding.Bottom + 2,
            "收紧后底部没有多余空白");
        form4.Dispose();

        Mark("single-column width migration");
        string singleDir = Path.Combine(dir, "single");
        Directory.CreateDirectory(singleDir);
        EdgePeek.Config singleCfg = new EdgePeek.Config();
        singleCfg.items = form2.Settings.items;
        singleCfg.density = 4;
        singleCfg.cx = 100; singleCfg.cy = 100;
        singleCfg.w = 190; singleCfg.h = 900;
        string singleJson;
        using (MemoryStream ms = new MemoryStream())
        {
            new DataContractJsonSerializer(typeof(EdgePeek.Config)).WriteObject(ms, singleCfg);
            singleJson = Encoding.UTF8.GetString(ms.ToArray());
        }
        File.WriteAllText(Path.Combine(singleDir, "config.json"), singleJson, new UTF8Encoding(false));
        EdgePeek.PeekForm singleForm = new EdgePeek.PeekForm(singleDir);
        Control singleHost = FindHost(singleForm);
        MethodInfo minimumWidthMethod = typeof(EdgePeek.PeekForm).GetMethod("MinimumWidth",
            BindingFlags.Instance | BindingFlags.NonPublic);
        int minimumWidth = (int)minimumWidthMethod.Invoke(singleForm, null);
        Control singleFirst = FindCell(singleHost, 0);
        Control singleSecond = FindCell(singleHost, 1);
        Ok(singleForm.Settings.density == 5 && singleForm.Width == minimumWidth,
            "旧单列最小宽度一次性收紧（实际 " + singleForm.Width + "，最小 " + minimumWidth + "）");
        Ok(singleFirst != null && singleSecond != null && singleFirst.Top < singleSecond.Top,
            "收紧后仍保持单列排列");
        Ok(singleForm.Height < 900, "旧单列多余高度同步收紧");
        singleForm.Dispose();

        Mark("config backup restore test");
        {
            string backupDir = Path.Combine(dir, "backup");
            Directory.CreateDirectory(backupDir);
            EdgePeek.PeekForm backupForm = new EdgePeek.PeekForm(backupDir);
            MethodInfo saveConfig = typeof(EdgePeek.PeekForm).GetMethod("Save",
                BindingFlags.Instance | BindingFlags.NonPublic);
            backupForm.Settings.items.Add(new EdgePeek.Entry { p = file });
            saveConfig.Invoke(backupForm, null);
            backupForm.Settings.items.Add(new EdgePeek.Entry { p = folder });
            saveConfig.Invoke(backupForm, null);
            backupForm.Dispose();

            string backupConfigPath = Path.Combine(backupDir, "config.json");
            string backupCopyPath = backupConfigPath + ".bak";
            Ok(File.Exists(backupCopyPath), "再次保存后生成上一版配置备份");
            File.WriteAllText(backupConfigPath, "{broken-json", new UTF8Encoding(false));
            EdgePeek.PeekForm restoredForm = new EdgePeek.PeekForm(backupDir);
            object restoredCfg = GetCfg(restoredForm);
            Ok(ItemCount(restoredCfg) == 1 && ItemAt(restoredCfg, 0) == file,
                "主配置损坏时自动从备份恢复");
            Ok(File.Exists(backupConfigPath + ".corrupt"), "损坏配置保留为 .corrupt 供排查");
            bool repairedMain = false;
            using (FileStream fs = File.OpenRead(backupConfigPath))
            {
                object repaired = new DataContractJsonSerializer(typeof(EdgePeek.Config)).ReadObject(fs);
                repairedMain = ItemCount(repaired) == 1 && ItemAt(repaired, 0) == file;
            }
            Ok(repairedMain, "恢复后主配置已原子修复且可正常读取");
            Ok(!File.Exists(backupConfigPath + ".tmp") && !File.Exists(backupConfigPath + ".restore"),
                "恢复过程不残留临时文件");
            restoredForm.Dispose();

            File.Delete(backupConfigPath);
            EdgePeek.PeekForm missingForm = new EdgePeek.PeekForm(backupDir);
            object missingCfg = GetCfg(missingForm);
            Ok(ItemCount(missingCfg) == 1 && ItemAt(missingCfg, 0) == file && File.Exists(backupConfigPath),
                "主配置缺失时也能从备份恢复");
            missingForm.Dispose();
        }

        // ---- 11. 双击头部切换竖列 / 横列 ----
        Mark("header double-click orientation test");
        {
            int left = form.Left, top = form.Top;
            form.Settings.cx = left;
            form.Settings.cy = top;
            form.Bounds = new Rectangle(left, top, 480, 520);
            form.Settings.w = form.Width;
            form.Settings.h = form.Height;
            Control fitHost = (Control)typeof(EdgePeek.PeekForm).GetField("_host",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
            FieldInfo headerLastClickAt = typeof(EdgePeek.PeekForm).GetField("_headerLastClickAt",
                BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo headerDragPending = typeof(EdgePeek.PeekForm).GetField("_headerDragPending",
                BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo headerMouseDown = typeof(Control).GetMethod("OnMouseDown",
                BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo headerMouseUp = typeof(Control).GetMethod("OnMouseUp",
                BindingFlags.Instance | BindingFlags.NonPublic);
            headerMouseDown.Invoke(gripC, new object[] { new MouseEventArgs(MouseButtons.Left, 1, 10, 10, 0) });
            Ok((bool)headerDragPending.GetValue(form), "标题单击先等待移动阈值，不提前进入原生拖动");
            headerMouseUp.Invoke(gripC, new object[] { new MouseEventArgs(MouseButtons.Left, 1, 10, 10, 0) });
            Ok(!(bool)headerDragPending.GetValue(form), "标题单击抬起后取消拖动等待");
            headerLastClickAt.SetValue(form, 0);
            SimHeaderDoubleClick(gripC);
            int verticalWidth = form.Width, verticalHeight = form.Height;
            Control firstCell = FindCell(fitHost, 0);
            Control secondCell = FindCell(fitHost, 1);
            Control thirdCell = FindCell(fitHost, 2);
            Ok(form.Width == minimumWidth && form.Height < 520,
                "多列双击后收成单列并适应高度（实际 " + form.Width + "x" + form.Height + "）");
            Ok(firstCell != null && secondCell != null && thirdCell != null &&
                firstCell.Top < secondCell.Top && secondCell.Top < thirdCell.Top,
                "单列模式下图标纵向依次排列");
            Ok(form.Left == left && form.Top == top, "切换方向时保留自由位置");
            Ok(form.Settings.w == form.Width && form.Settings.h == form.Height,
                "竖列尺寸已写入配置");

            SimHeaderDoubleClick(gripC);
            Ok(form.Width > verticalWidth && form.Height < verticalHeight,
                "单列双击后展开横列并适应尺寸（实际 " + form.Width + "x" + form.Height + "）");
            firstCell = FindCell(fitHost, 0);
            secondCell = FindCell(fitHost, 1);
            thirdCell = FindCell(fitHost, 2);
            Ok(firstCell != null && secondCell != null && thirdCell != null &&
                firstCell.Top == secondCell.Top && secondCell.Top == thirdCell.Top &&
                firstCell.Left < secondCell.Left && secondCell.Left < thirdCell.Left,
                "横列模式下图标横向依次排列");
            bool cellsFit = true;
            foreach (Control c in fitHost.Controls)
            {
                if (c.Tag is int &&
                    (c.Right + c.Margin.Right > fitHost.ClientSize.Width ||
                     c.Bottom + c.Margin.Bottom > fitHost.ClientSize.Height)) cellsFit = false;
            }
            Ok(cellsFit, "所有图标均完整排布在面板内");

            SimHeaderDoubleClick(gripC);
            firstCell = FindCell(fitHost, 0);
            secondCell = FindCell(fitHost, 1);
            Ok(form.Width == minimumWidth && firstCell != null && secondCell != null &&
                firstCell.Top < secondCell.Top, "再次双击可切回单列竖排");
        }

        // ---- 12. 边角拖拽缩放（反射调用缩放手柄事件）----
        Mark("resize handle test");
        {
            object handles = typeof(EdgePeek.PeekForm).GetField("_handles",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
            System.Collections.IDictionary hd = (System.Collections.IDictionary)handles;
            Control br = (Control)hd["BR"];
            Ok(br != null, "找到右下角缩放手柄");
            Ok(br != null && br.Cursor == Cursors.SizeNWSE, "右下角是 45° 双向缩放光标");
            Ok(br != null && br.Width >= 16 && br.Height >= 16, "右下角手柄足够大（" + (br == null ? 0 : br.Width) + "px）");
            if (br != null)
            {
                MethodInfo rdown = typeof(EdgePeek.PeekForm).GetMethod("RS_Down",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                MethodInfo rmove = typeof(EdgePeek.PeekForm).GetMethod("RS_Move",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                MethodInfo rup = typeof(EdgePeek.PeekForm).GetMethod("RS_Up",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                int w0 = form.Width, h0 = form.Height;
                Point cursor0 = Cursor.Position;
                rdown.Invoke(form, new object[] { br, new MouseEventArgs(MouseButtons.Left, 1, 5, 5, 0) });
                Cursor.Position = new Point(cursor0.X + 60, cursor0.Y);
                Application.DoEvents();
                rmove.Invoke(form, new object[] { br, new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0) });
                int w1 = form.Width, h1 = form.Height;
                Ok(w1 >= w0 + 50 && h1 == h0, "右下角可独立横向放大（" + w0 + "x" + h0 + " -> " + w1 + "x" + h1 + "）");
                Cursor.Position = new Point(Cursor.Position.X, cursor0.Y + 50);
                Application.DoEvents();
                rmove.Invoke(form, new object[] { br, new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0) });
                int w2 = form.Width, h2 = form.Height;
                Ok(Math.Abs(w2 - w1) <= 1 && h2 >= h1 + 40, "右下角可独立纵向放大（" + w1 + "x" + h1 + " -> " + w2 + "x" + h2 + "）");
                rup.Invoke(form, new object[] { br, new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0) });
                rdown.Invoke(form, new object[] { br, new MouseEventArgs(MouseButtons.Left, 1, 5, 5, 0) });
                Cursor.Position = new Point(Cursor.Position.X - 60, Cursor.Position.Y);
                Application.DoEvents();
                rmove.Invoke(form, new object[] { br, new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0) });
                int w3 = form.Width, h3 = form.Height;
                Ok(w3 <= w2 - 50 && h3 == h2, "右下角可独立横向缩小（" + w2 + "x" + h2 + " -> " + w3 + "x" + h3 + "）");
                rup.Invoke(form, new object[] { br, new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0) });
                Cursor.Position = cursor0;
                Ok(form.Settings.w == form.Width && form.Settings.h == form.Height, "大小已写入配置");
            }
        }

        Mark("single-column compact layout test");
        {
            int minW = (int)minimumWidthMethod.Invoke(form, null);
            Control compactHost = (Control)typeof(EdgePeek.PeekForm).GetField("_host",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
            Control compactFirst = FindCell(compactHost, 0);
            Control compactSecond = FindCell(compactHost, 1);
            float compactScale = compactFirst == null ? 1f : compactFirst.Width / 88f;
            form.Bounds = new Rectangle(form.Left, form.Top, minW, Math.Max(form.Height, 400));
            typeof(EdgePeek.PeekForm).GetMethod("UpdateMargins", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(form, null);
            Application.DoEvents();
            compactFirst = FindCell(compactHost, 0);
            compactSecond = FindCell(compactHost, 1);
            Ok(minW <= Math.Round(120 * compactScale) + 1 && form.Width == minW,
                "单列可缩到 120 设计像素（实际 " + form.Width + "）");
            Ok(compactFirst != null && compactSecond != null && compactFirst.Top < compactSecond.Top,
                "最小宽度下图标仍为单列");
            if (compactFirst != null)
            {
                int leftGap = compactFirst.Left;
                int rightGap = compactHost.ClientSize.Width - compactFirst.Right;
                Ok(Math.Abs(leftGap - rightGap) <= 1 && leftGap <= Math.Round(20 * compactScale) + 1,
                    "单列两侧留白收紧且居中（左 " + leftGap + "，右 " + rightGap + "）");
            }
        }

        Mark("content-fit solid background and native corners test");
        {
            string fitDir = Path.Combine(dir, "content-fit");
            Directory.CreateDirectory(fitDir);
            EdgePeek.Config fitCfg = new EdgePeek.Config();
            fitCfg.w = 240;
            fitCfg.h = 900;
            fitCfg.density = 5;
            fitCfg.items.Add(new EdgePeek.Entry { p = folder });
            fitCfg.items.Add(new EdgePeek.Entry { p = file });
            fitCfg.items.Add(new EdgePeek.Entry { p = url });
            fitCfg.items.Add(new EdgePeek.Entry { p = bat });
            fitCfg.items.Add(new EdgePeek.Entry { p = Path.Combine(root, "assets") });
            string fitJson;
            using (MemoryStream ms = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(EdgePeek.Config)).WriteObject(ms, fitCfg);
                fitJson = Encoding.UTF8.GetString(ms.ToArray());
            }
            File.WriteAllText(Path.Combine(fitDir, "config.json"), fitJson, new UTF8Encoding(false));
            EdgePeek.PeekForm fitForm = new EdgePeek.PeekForm(fitDir);
            Control fitHost = FindHost(fitForm);
            int fitBottom = 0;
            foreach (Control c in fitHost.Controls)
                fitBottom = Math.Max(fitBottom, c.Bottom + c.Margin.Bottom);
            Control fitGrip = (Control)typeof(EdgePeek.PeekForm).GetField("_grip",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(fitForm);
            int fitAvailable = fitForm.Height - fitGrip.Height;
            Ok(fitForm.Height < 900 && fitAvailable >= fitHost.Padding.Top + fitBottom &&
                fitAvailable <= fitHost.Padding.Top + fitBottom + fitHost.Padding.Bottom + 2,
                "启动时面板高度贴合内容且没有大片空白背景（实际 " + fitForm.Height + "）");
            int fiveHeight = fitForm.Height;
            fitForm.Settings.items.RemoveAt(4);
            fitForm.Settings.items.RemoveAt(3);
            typeof(EdgePeek.PeekForm).GetMethod("Rebuild", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(fitForm, null);
            Ok(fitForm.Height < fiveHeight, "删除图标后面板高度随内容同步收缩");

            using (Bitmap bmp = new Bitmap(200, 120))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                typeof(EdgePeek.PeekForm).GetMethod("PaintBody", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(fitForm, new object[] { g, new Rectangle(0, 0, bmp.Width, bmp.Height) });
                Color first = bmp.GetPixel(20, 20);
                Color second = bmp.GetPixel(180, 100);
                Ok(first.Equals(second), "容器背景恢复为无渐变的纯色背景");
            }
            fitForm.Show();
            Application.DoEvents();
            object fitPalette = typeof(EdgePeek.PeekForm).GetField("_pal",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(fitForm);
            Color expectedBody = (Color)fitPalette.GetType().GetField("Bottom").GetValue(fitPalette);
            double renderOpacity = fitForm.Opacity;
            fitForm.Opacity = 1.0;
            Color beforeDrop;
            using (Bitmap before = new Bitmap(fitForm.Width, fitForm.Height))
            {
                fitForm.DrawToBitmap(before, fitForm.ClientRectangle);
                beforeDrop = before.GetPixel(fitHost.Left + 4, fitHost.Top + 4);
            }
            DataObject fitDropData = new DataObject();
            fitDropData.SetData(DataFormats.FileDrop, new string[] { bat });
            SimDrop(fitForm, fitDropData, "content-fit-color");
            Application.DoEvents();
            Color afterDrop;
            using (Bitmap after = new Bitmap(fitForm.Width, fitForm.Height))
            {
                fitForm.DrawToBitmap(after, fitForm.ClientRectangle);
                afterDrop = after.GetPixel(fitHost.Left + 4, fitHost.Top + 4);
            }
            Ok(beforeDrop.Equals(expectedBody) && afterDrop.Equals(expectedBody),
                "拖入文件后容器背景保持同一纯色且不会变暗");
            Ok(fitForm.Settings.opacity == 98 && fitForm.Opacity == 1.0,
                "拖入文件不会改变持久化不透明度或当前渲染状态");
            fitForm.Opacity = renderOpacity;
            bool dwmRounded = (bool)typeof(EdgePeek.PeekForm).GetField("_dwmRounded",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(fitForm);
            Ok(dwmRounded && fitForm.Region == null,
                "使用 Windows 原生平滑圆角并移除锯齿 Region");
            Ok(typeof(EdgePeek.PeekForm).GetField("_shadow",
                BindingFlags.Instance | BindingFlags.NonPublic) == null,
                "不再创建自定义阴影窗口");
            fitForm.Dispose();
        }

        Mark("icon drag sorting, stable insertion line and confirmed outside removal test");
        {
            string dragDir = Path.Combine(dir, "drag-sort");
            Directory.CreateDirectory(dragDir);
            EdgePeek.PeekForm dragForm = new EdgePeek.PeekForm(dragDir);
            dragForm.Settings.items.Add(new EdgePeek.Entry { p = file });
            dragForm.Settings.items.Add(new EdgePeek.Entry { p = url });
            dragForm.Settings.items.Add(new EdgePeek.Entry { p = bat });
            MethodInfo saveDrag = typeof(EdgePeek.PeekForm).GetMethod("Save",
                BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo rebuildDrag = typeof(EdgePeek.PeekForm).GetMethod("Rebuild",
                BindingFlags.Instance | BindingFlags.NonPublic);
            saveDrag.Invoke(dragForm, null);
            rebuildDrag.Invoke(dragForm, null);
            if (!dragForm.IsHandleCreated) dragForm.CreateControl();
            dragForm.Bounds = new Rectangle(120, 120, 620, 320);
            rebuildDrag.Invoke(dragForm, null);
            Control dragHost = FindHost(dragForm);
            string internalFormat = (string)typeof(EdgePeek.PeekForm).GetField("InternalDragFormat",
                BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            DataObject sortData = new DataObject();
            sortData.SetData(internalFormat, bat);
            Control dropCell = FindCell(dragHost, 0);
            Ok(dropCell != null, "排序测试找到落点图标");
            SimDropAt(dragForm, dropCell, sortData, "group");
            object groupedCfg = GetCfg(dragForm);
            Ok(ItemCount(groupedCfg) == 3 && dragForm.Settings.groups.Count == 1 &&
                dragForm.Settings.items[0].g == dragForm.Settings.items[1].g &&
                !string.IsNullOrEmpty(dragForm.Settings.items[0].g),
                "拖动图标叠到另一图标上创建分组且不会重复新增");
            int groupCells = 0, entryCells = 0;
            foreach (Control control in dragHost.Controls)
            {
                if (control.Tag is string) groupCells++;
                else if (control.Tag is int) entryCells++;
            }
            Ok(groupCells == 1 && dragHost.Controls.Count == 2,
                "根面板用一个折叠组图标显示分组，组内项目不单独占位");
            Ok(groupCells == 1 && entryCells == 1,
                "组格 Tag 是分组 ID 字符串、普通格 Tag 是条目索引整数（拖动/排序定位依赖）");

            // ---- 一键运行组：分组内全部快捷方式一次执行 ----
            string runDir = Path.Combine(dir, "run-group");
            Directory.CreateDirectory(runDir);
            string runBatA = Path.Combine(runDir, "runA.bat");
            string runBatB = Path.Combine(runDir, "runB.bat");
            string runResultA = Path.Combine(runDir, "runA.result");
            string runResultB = Path.Combine(runDir, "runB.result");
            File.WriteAllText(runBatA, "@echo off\r\necho A>\"" + runResultA + "\"\r\n");
            File.WriteAllText(runBatB, "@echo off\r\necho B>\"" + runResultB + "\"\r\n");
            if (File.Exists(runResultA)) File.Delete(runResultA);
            if (File.Exists(runResultB)) File.Delete(runResultB);
            EdgePeek.PeekForm runForm = new EdgePeek.PeekForm(runDir);
            runForm.Settings.items.Add(new EdgePeek.Entry { p = runBatA });
            runForm.Settings.items.Add(new EdgePeek.Entry { p = runBatB });
            runForm.Settings.groups.Add(new EdgePeek.Group { id = "run-group", name = "运行" });
            runForm.Settings.items[0].g = "run-group";
            runForm.Settings.items[1].g = "run-group";
            MethodInfo saveRun = typeof(EdgePeek.PeekForm).GetMethod("Save",
                BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo rebuildRun = typeof(EdgePeek.PeekForm).GetMethod("Rebuild",
                BindingFlags.Instance | BindingFlags.NonPublic);
            saveRun.Invoke(runForm, null);
            rebuildRun.Invoke(runForm, null);
            MethodInfo groupMenuMethod = typeof(EdgePeek.PeekForm).GetMethod("GroupMenu",
                BindingFlags.Instance | BindingFlags.NonPublic);
            ContextMenuStrip runMenu = (ContextMenuStrip)groupMenuMethod.Invoke(runForm,
                new object[] { "run-group" });
            bool runItemFound = false;
            foreach (ToolStripItem runItem in runMenu.Items)
                if (runItem.Text == "一键运行组") { runItemFound = true; runItem.PerformClick(); break; }
            Ok(runItemFound, "组右键菜单提供一键运行组");
            bool runA = false, runB = false;
            for (int i = 0; i < 40 && !(runA && runB); i++)
            {
                System.Threading.Thread.Sleep(250);
                runA = File.Exists(runResultA);
                runB = File.Exists(runResultB);
            }
            Ok(runA && runB, "点击一键运行组会执行组内全部快捷方式（A=" + runA + " B=" + runB + "）");
            if (!runForm.IsHandleCreated) runForm.CreateControl();
            MethodInfo onMouseDown = typeof(Control).GetMethod("OnMouseDown",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Control runGroupCell = null;
            Control runHost = FindHost(runForm);
            foreach (Control c in runHost.Controls)
                if (string.Equals(c.Tag as string, "run-group", StringComparison.OrdinalIgnoreCase))
                { runGroupCell = c; break; }
            if (File.Exists(runResultA)) File.Delete(runResultA);
            if (File.Exists(runResultB)) File.Delete(runResultB);
            bool dblRun = false;
            if (runGroupCell != null && onMouseDown != null)
            {
                onMouseDown.Invoke(runGroupCell, new object[] {
                    new MouseEventArgs(MouseButtons.Right, 1, 10, 10, 0) });
                onMouseDown.Invoke(runGroupCell, new object[] {
                    new MouseEventArgs(MouseButtons.Right, 2, 10, 10, 0) });
                for (int i = 0; i < 40 && !dblRun; i++)
                {
                    System.Threading.Thread.Sleep(250);
                    dblRun = File.Exists(runResultA) && File.Exists(runResultB);
                }
            }
            Ok(dblRun, "右键双击分组图标同样一键运行组内全部快捷方式");
            MethodInfo menuFontMethod = typeof(EdgePeek.PeekForm).GetMethod("MenuFont",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Font menuFont = menuFontMethod == null ? null : (Font)menuFontMethod.Invoke(runForm, null);
            Ok(menuFont != null && Math.Abs(menuFont.SizeInPoints - 9f) < 0.01f,
                "右键菜单固定 9pt，不随面板 DPI 放大");
            if (File.Exists(runResultA)) File.Delete(runResultA);
            if (File.Exists(runResultB)) File.Delete(runResultB);
            runForm.Dispose();

            dragForm.Settings.items.Clear();
            dragForm.Settings.groups.Clear();
            dragForm.Settings.items.Add(new EdgePeek.Entry { p = file });
            dragForm.Settings.items.Add(new EdgePeek.Entry { p = url });
            dragForm.Settings.items.Add(new EdgePeek.Entry { p = bat });
            saveDrag.Invoke(dragForm, null);
            rebuildDrag.Invoke(dragForm, null);
            dragForm.Bounds = new Rectangle(120, 120, 620, 320);
            rebuildDrag.Invoke(dragForm, null);
            dropCell = FindCell(dragHost, 0);
            sortData.SetData(internalFormat, bat);
            FieldInfo sortGoal = typeof(EdgePeek.PeekForm).GetField("_dragLineGoal",
                BindingFlags.Instance | BindingFlags.NonPublic);
            sortGoal.SetValue(dragForm, new Rectangle(dragHost.Left + dropCell.Left - 2,
                dragHost.Top + dropCell.Top + dropCell.Height / 2, 1, dropCell.Height - 24));
            SimDropAt(dragForm, dragHost, sortData, "sort-gap");
            object sortedCfg = GetCfg(dragForm);
            Ok(ItemCount(sortedCfg) == 3 && ItemAt(sortedCfg, 0) == bat &&
                ItemAt(sortedCfg, 1) == file && ItemAt(sortedCfg, 2) == url && dragForm.Settings.groups.Count == 0,
                "拖到图标间隙仍可排序且不会误建分组");

            FieldInfo dragActive = typeof(EdgePeek.PeekForm).GetField("_cellDragActive",
                BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo dragIndex = typeof(EdgePeek.PeekForm).GetField("_cellDragIndex",
                BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo dragPath = typeof(EdgePeek.PeekForm).GetField("_cellDragPath",
                BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo dragLine = typeof(EdgePeek.PeekForm).GetField("_dragLine",
                BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo dragLineGoal = typeof(EdgePeek.PeekForm).GetField("_dragLineGoal",
                BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo dragLineFrom = typeof(EdgePeek.PeekForm).GetField("_dragLineFrom",
                BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo dragLineMoveStarted = typeof(EdgePeek.PeekForm).GetField("_dragLineMoveStarted",
                BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo dragLineShownAt = typeof(EdgePeek.PeekForm).GetField("_dragLineShownAt",
                BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo dragLineTimer = typeof(EdgePeek.PeekForm).GetField("_dragLineTimer",
                BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo dragOver = typeof(EdgePeek.PeekForm).GetMethod("OnDragOver",
                BindingFlags.Instance | BindingFlags.NonPublic, null,
                new Type[] { typeof(object), typeof(DragEventArgs) }, null);
            MethodInfo queryDrag = typeof(EdgePeek.PeekForm).GetMethod("OnCellQueryContinueDrag",
                BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo dragFeedback = typeof(EdgePeek.PeekForm).GetMethod("OnCellGiveFeedback",
                BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo completeDrag = typeof(EdgePeek.PeekForm).GetMethod("CompleteCellDrag",
                BindingFlags.Instance | BindingFlags.NonPublic, null, new Type[] { typeof(bool) }, null);
            MethodInfo confirmDragRemoval = typeof(EdgePeek.PeekForm).GetMethod("ConfirmDraggedRemoval",
                BindingFlags.Instance | BindingFlags.NonPublic, null,
                new Type[] { typeof(string), typeof(int), typeof(DialogResult) }, null);
            MethodInfo showDragRemovalConfirmation = typeof(EdgePeek.PeekForm).GetMethod("ShowDragRemovalConfirmation",
                BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo commitAnimatedRemove = typeof(EdgePeek.PeekForm).GetMethod("CommitAnimatedRemove",
                BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo deleteHint = typeof(EdgePeek.PeekForm).GetField("_dragLineDeleteHint",
                BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo dragLineHint = typeof(EdgePeek.PeekForm).GetField("_dragLineHint",
                BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo suppressCellClick = typeof(EdgePeek.PeekForm).GetField("_suppressCellClick",
                BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo dragRemovalConfirming = typeof(EdgePeek.PeekForm).GetField("_dragRemovalConfirming",
                BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo removeTimer = typeof(EdgePeek.PeekForm).GetField("_removeTimer",
                BindingFlags.Instance | BindingFlags.NonPublic);

            Control animationTarget = FindCell(dragHost, 2);
            dragActive.SetValue(dragForm, true);
            dragIndex.SetValue(dragForm, 1);
            dragPath.SetValue(dragForm, file);
            Point animationPoint = new Point(dragForm.Left + animationTarget.Parent.Left + animationTarget.Left + animationTarget.Width / 2,
                dragForm.Top + animationTarget.Parent.Top + animationTarget.Top + animationTarget.Height / 2);
            sortData.SetData(internalFormat, file);
            object dragPanel = typeof(EdgePeek.PeekForm).GetField("_panel",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(dragForm);
            FieldInfo dragPanelGroup = dragPanel.GetType().GetField("groupId");
            object previousDragPanelGroup = dragPanelGroup.GetValue(dragPanel);
            dragPanelGroup.SetValue(dragPanel, "line-test");
            DragEventArgs animationArgs = new DragEventArgs(sortData, 0, animationPoint.X, animationPoint.Y,
                DragDropEffects.All, DragDropEffects.None);
            dragOver.Invoke(dragForm, new object[] { animationTarget, animationArgs });
            Control insertionLine = (Control)dragLine.GetValue(dragForm);
            FieldInfo deleteHintPulse = insertionLine == null ? null :
                insertionLine.GetType().GetField("_pulse", BindingFlags.Instance | BindingFlags.NonPublic);
            Timer runningAnimation = (Timer)dragLineTimer.GetValue(dragForm);
            Ok(insertionLine != null && IsOwnVisible(insertionLine),
                "拖动经过目标图标时显示发光插入线");
            FieldInfo overlaySurface = insertionLine == null ? null :
                insertionLine.GetType().GetField("_surface", BindingFlags.Instance | BindingFlags.NonPublic);
            object firstSurface = overlaySurface == null ? null : overlaySurface.GetValue(insertionLine);
            if (insertionLine != null)
            {
                FieldInfo overlayLine = insertionLine.GetType().GetField("_line", BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo overlayHorizontal = insertionLine.GetType().GetField("_horizontal", BindingFlags.Instance | BindingFlags.NonPublic);
                insertionLine.GetType().GetMethod("Render").Invoke(insertionLine, new object[] {
                    overlayLine.GetValue(insertionLine), overlayHorizontal.GetValue(insertionLine), 0.5f
                });
            }
            Ok(firstSurface != null && ReferenceEquals(firstSurface, overlaySurface.GetValue(insertionLine)),
                "拖放动画复用位图与 GDI 绘图表面而不是每帧重建");
            Ok(insertionLine != null && insertionLine.Font.Name == SystemFonts.MessageBoxFont.Name &&
                Math.Abs(insertionLine.Font.Size - SystemFonts.MessageBoxFont.Size * (dropCell.Width / 88f)) < 0.01f,
                "拖出删除提示使用 Windows 标准界面字体");
            Form insertionForm = insertionLine as Form;
            PropertyInfo overlayUpdate = insertionLine == null ? null :
                insertionLine.GetType().GetProperty("LastUpdateSucceeded");
            Ok(insertionForm != null && insertionForm.Owner == dragForm &&
                !insertionLine.Enabled && !insertionForm.ShowInTaskbar &&
                overlayUpdate != null && (bool)overlayUpdate.GetValue(insertionLine, null),
                "插入线使用不激活、不接收入口且直接更新像素的分层覆盖窗，避免干扰 OLE 拖动");
            Rectangle lineGoal = (Rectangle)dragLineGoal.GetValue(dragForm);
            Ok(!lineGoal.IsEmpty, "发光插入线已定位到目标插入位置");
            Ok(lineGoal.X >= 0 && lineGoal.Y >= 0 &&
                lineGoal.Right <= insertionLine.Width && lineGoal.Bottom <= insertionLine.Height,
                "插入线位于透明图层的可见坐标范围内");
            int gap = animationTarget.Margin.Right;
            int expectedScreenX = dragForm.Left + dragHost.Left + animationTarget.Left +
                animationTarget.Width + gap;
            int expectedScreenCenterY = dragForm.Top + dragHost.Top + animationTarget.Top +
                animationTarget.Height / 2;
            Point expectedClient = dragForm.PointToClient(new Point(expectedScreenX, expectedScreenCenterY));
            Ok(Math.Abs(lineGoal.X - expectedClient.X) <= 1 &&
                Math.Abs(lineGoal.Y + lineGoal.Height / 2 - expectedClient.Y) <= 1,
                "插入线与目标格之间的真实间距中线精确对齐");
            Control dragSourceCell = FindCell(dragHost, 1);
            dragOver.Invoke(dragForm, new object[] { dragSourceCell, animationArgs });
            Ok(insertionLine != null && IsOwnVisible(insertionLine) &&
                (Rectangle)dragLineGoal.GetValue(dragForm) == lineGoal,
                "光标经过源格时插入线保持不闪退");
            dragOver.Invoke(dragForm, new object[] { dragHost, animationArgs });
            Ok(insertionLine != null && IsOwnVisible(insertionLine) &&
                (Rectangle)dragLineGoal.GetValue(dragForm) == lineGoal,
                "光标经过格间空隙时插入线保持不闪退");
            Ok((int)dragLineMoveStarted.GetValue(dragForm) > 0 &&
                (int)dragLineShownAt.GetValue(dragForm) > 0 &&
                (RectangleF)dragLineFrom.GetValue(dragForm) == (RectangleF)lineGoal,
                "插入线使用基于时间的淡入与缓动滑动");
            Ok(runningAnimation != null && runningAnimation.Enabled,
                "插入线滑动与呼吸动画定时器在拖动期间运行");
            completeDrag.Invoke(dragForm, new object[] { false });
            dragPanelGroup.SetValue(dragPanel, previousDragPanelGroup);
            Ok(insertionLine != null && !IsOwnVisible(insertionLine) && runningAnimation != null && !runningAnimation.Enabled,
                "拖动结束后插入线动画停止并清理");
            Ok(!(bool)suppressCellClick.GetValue(dragForm),
                "拖动结束后立即解除点击抑制，不等待后续消息");

            // ---- 主面板未分组图标：边缘插入排序，中央停留后才叠放建组 ----
            FieldInfo groupHint = typeof(EdgePeek.PeekForm).GetField("_dragLineGroupHint",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Control edgeTarget = FindCell(dragHost, 2);
            Ok(edgeTarget != null && dragForm.Settings.items.Count == 3 &&
                dragForm.Settings.groups.Count == 0,
                "根面板插入排序测试准备就绪");
            if (edgeTarget != null)
            {
                Point savedCursor = Cursor.Position;
                try
                {
                    string edgePath = dragForm.Settings.items[0].p;
                    dragActive.SetValue(dragForm, true);
                    dragIndex.SetValue(dragForm, 0);
                    dragPath.SetValue(dragForm, edgePath);
                    sortData.SetData(internalFormat, edgePath);

                    Cursor.Position = edgeTarget.PointToScreen(new Point(
                        edgeTarget.Width / 2, edgeTarget.Height / 2));
                    Application.DoEvents();
                    DragEventArgs centerArgs = new DragEventArgs(sortData, 0,
                        Cursor.Position.X, Cursor.Position.Y,
                        DragDropEffects.All, DragDropEffects.None);
                    dragOver.Invoke(dragForm, new object[] { edgeTarget, centerArgs });
                    Ok(!(bool)groupHint.GetValue(dragForm) &&
                        !((Rectangle)dragLineGoal.GetValue(dragForm)).IsEmpty,
                        "拖到未分组图标中央先显示插入线（停留前不建组）");
                    // 停留确认建组：计时器需消息循环推进，超过阈值后应切换为建组提示
                    for (int wait = 0; wait < 60 && !(bool)groupHint.GetValue(dragForm); wait++)
                    {
                        System.Threading.Thread.Sleep(20);
                        Application.DoEvents();
                    }
                    Ok((bool)groupHint.GetValue(dragForm) &&
                        ((Rectangle)dragLineGoal.GetValue(dragForm)).IsEmpty,
                        "在图标中央停留超过阈值后切换为建组提示");

                    Cursor.Position = edgeTarget.PointToScreen(new Point(
                        edgeTarget.Width - 3, edgeTarget.Height / 2));
                    Application.DoEvents();
                    DragEventArgs edgeArgs = new DragEventArgs(sortData, 0,
                        Cursor.Position.X, Cursor.Position.Y,
                        DragDropEffects.All, DragDropEffects.None);
                    dragOver.Invoke(dragForm, new object[] { edgeTarget, edgeArgs });
                    Ok(!(bool)groupHint.GetValue(dragForm) &&
                        !((Rectangle)dragLineGoal.GetValue(dragForm)).IsEmpty,
                        "拖到未分组图标边缘时改为显示插入线");

                    SimDropAt(dragForm, edgeTarget, sortData, "edge-insert");
                    object edgeCfg = GetCfg(dragForm);
                    Ok(ItemCount(edgeCfg) == 3 && ItemAt(edgeCfg, 0) == file &&
                        ItemAt(edgeCfg, 1) == url && ItemAt(edgeCfg, 2) == edgePath &&
                        dragForm.Settings.groups.Count == 0,
                        "在图标边缘松手按插入位置调整顺序且不会误建分组");

                    // 复原为测试后续步骤期望的顺序
                    EdgePeek.Entry edgeMoved = dragForm.Settings.items[2];
                    dragForm.Settings.items.RemoveAt(2);
                    dragForm.Settings.items.Insert(0, edgeMoved);
                    saveDrag.Invoke(dragForm, null);
                    rebuildDrag.Invoke(dragForm, null);
                    Application.DoEvents();
                }
                finally
                {
                    completeDrag.Invoke(dragForm, new object[] { false });
                    Cursor.Position = savedCursor;
                    Application.DoEvents();
                }
            }

            // ---- 折叠分组前后插入：插槽含分组格，插入线不会被整体跳过 ----
            Func<string, EdgePeek.PeekForm> buildMidPanel = delegate (string suffix)
            {
                string midDir = Path.Combine(dir, "mid-insert-" + suffix);
                Directory.CreateDirectory(midDir);
                EdgePeek.PeekForm midPanel = new EdgePeek.PeekForm(midDir);
                EdgePeek.Group midGroup = new EdgePeek.Group { id = "mid-group", name = "中间组" };
                midPanel.Settings.groups.Add(midGroup);
                midPanel.Settings.items.Add(new EdgePeek.Entry { p = file });
                midPanel.Settings.items.Add(new EdgePeek.Entry { p = folder, g = midGroup.id });
                midPanel.Settings.items.Add(new EdgePeek.Entry { p = bat, g = midGroup.id });
                midPanel.Settings.items.Add(new EdgePeek.Entry { p = url });
                midPanel.CreateControl();
                midPanel.Bounds = new Rectangle(260, 200, 380, 220);
                rebuildDrag.Invoke(midPanel, null);
                Application.DoEvents();
                return midPanel;
            };

            Point midSavedCursor = Cursor.Position;
            EdgePeek.PeekForm midBefore = buildMidPanel("before");
            try
            {
                Control midHost = FindHost(midBefore);
                Control midFirst = null, midLast = null;
                foreach (Control control in midHost.Controls)
                {
                    if (!(control.Tag is int)) continue;
                    if ((int)control.Tag == 0) midFirst = control;
                    if ((int)control.Tag == 3) midLast = control;
                }
                Ok(midFirst != null && midLast != null && midHost.Controls.Count == 3,
                    "折叠分组位于两个图标之间的面板准备就绪");
                if (midFirst != null && midLast != null)
                {
                    dragActive.SetValue(midBefore, true);
                    dragIndex.SetValue(midBefore, 3);
                    dragPath.SetValue(midBefore, url);
                    sortData.SetData(internalFormat, url);
                    Point edgePoint = CellEdgePoint(midBefore, midFirst, true);
                    Cursor.Position = edgePoint;
                    Application.DoEvents();
                    DragEventArgs midArgs = new DragEventArgs(sortData, 0, edgePoint.X, edgePoint.Y,
                        DragDropEffects.All, DragDropEffects.None);
                    dragOver.Invoke(midBefore, new object[] { midFirst, midArgs });
                    Ok(!((Rectangle)dragLineGoal.GetValue(midBefore)).IsEmpty,
                        "悬停在组前图标的右边缘时显示插入线");
                    SimDropAtPoint(midBefore, midFirst, sortData, edgePoint, "before-group");
                    object midCfg = GetCfg(midBefore);
                    Ok(ItemCount(midCfg) == 4 && ItemAt(midCfg, 0) == file &&
                        ItemAt(midCfg, 1) == url && ItemGroupByPath(midCfg, url) == null &&
                        ItemGroupByPath(midCfg, folder) == "mid-group" &&
                        midBefore.Settings.groups.Count == 1,
                        "拖到组前一个图标的边缘时插入到分组之前，而不是被组吞到后面");
                    completeDrag.Invoke(midBefore, new object[] { false });
                }
            }
            finally
            {
                Cursor.Position = midSavedCursor;
                Application.DoEvents();
                midBefore.Dispose();
            }

            EdgePeek.PeekForm midAfter = buildMidPanel("after");
            try
            {
                Control midHost = FindHost(midAfter);
                Control midFirst = null, midLast = null;
                foreach (Control control in midHost.Controls)
                {
                    if (!(control.Tag is int)) continue;
                    if ((int)control.Tag == 0) midFirst = control;
                    if ((int)control.Tag == 3) midLast = control;
                }
                if (midFirst != null && midLast != null)
                {
                    dragActive.SetValue(midAfter, true);
                    dragIndex.SetValue(midAfter, 0);
                    dragPath.SetValue(midAfter, file);
                    sortData.SetData(internalFormat, file);
                    Point edgePoint = CellEdgePoint(midAfter, midLast, false);
                    Cursor.Position = edgePoint;
                    Application.DoEvents();
                    DragEventArgs midArgs = new DragEventArgs(sortData, 0, edgePoint.X, edgePoint.Y,
                        DragDropEffects.All, DragDropEffects.None);
                    dragOver.Invoke(midAfter, new object[] { midLast, midArgs });
                    SimDropAtPoint(midAfter, midLast, sortData, edgePoint, "after-group");
                    object midCfg = GetCfg(midAfter);
                    Ok(ItemCount(midCfg) == 4 && ItemAt(midCfg, 2) == file &&
                        ItemAt(midCfg, 3) == url && ItemGroupByPath(midCfg, file) == null &&
                        midAfter.Settings.groups.Count == 1,
                        "拖到组后一个图标的边缘时插入到分组之后");
                    completeDrag.Invoke(midAfter, new object[] { false });
                }
            }
            finally
            {
                Cursor.Position = midSavedCursor;
                Application.DoEvents();
                midAfter.Dispose();
            }

            // ---- 整组拖动：分组格整体换位置，不与落点图标合并 ----
            string groupFormat = (string)typeof(EdgePeek.PeekForm).GetField("InternalGroupFormat",
                BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            DataObject groupDragData = new DataObject();
            groupDragData.SetData(groupFormat, "mid-group");

            EdgePeek.PeekForm groupMoveRight = buildMidPanel("group-right");
            try
            {
                Control groupHost = FindHost(groupMoveRight);
                Control firstCell = null, lastCell = null;
                foreach (Control control in groupHost.Controls)
                {
                    if (!(control.Tag is int)) continue;
                    if ((int)control.Tag == 0) firstCell = control;
                    if ((int)control.Tag == 3) lastCell = control;
                }
                if (firstCell != null && lastCell != null)
                {
                    Point edgePoint = CellEdgePoint(groupMoveRight, lastCell, true);
                    Cursor.Position = edgePoint;
                    Application.DoEvents();
                    DragEventArgs groupArgs = new DragEventArgs(groupDragData, 0, edgePoint.X, edgePoint.Y,
                        DragDropEffects.All, DragDropEffects.None);
                    dragOver.Invoke(groupMoveRight, new object[] { lastCell, groupArgs });
                    Ok(!((Rectangle)dragLineGoal.GetValue(groupMoveRight)).IsEmpty,
                        "拖动分组格时同样显示插入线");
                    SimDropAtPoint(groupMoveRight, lastCell, groupDragData, edgePoint, "group-right");
                    object groupCfg = GetCfg(groupMoveRight);
                    Ok(ItemCount(groupCfg) == 4 && ItemAt(groupCfg, 0) == file &&
                        ItemAt(groupCfg, 1) == url &&
                        ItemGroupByPath(groupCfg, url) == null &&
                        ItemGroupByPath(groupCfg, folder) == "mid-group" &&
                        ItemGroupByPath(groupCfg, bat) == "mid-group" &&
                        groupMoveRight.Settings.groups.Count == 1,
                        "把分组拖到图标右侧会整组移到它之后且不会合并成新组");
                    completeDrag.Invoke(groupMoveRight, new object[] { false });
                }
            }
            finally
            {
                Cursor.Position = midSavedCursor;
                Application.DoEvents();
                groupMoveRight.Dispose();
            }

            EdgePeek.PeekForm groupMoveLeft = buildMidPanel("group-left");
            try
            {
                Control groupHost = FindHost(groupMoveLeft);
                Control firstCell = null;
                foreach (Control control in groupHost.Controls)
                    if (control.Tag is int && (int)control.Tag == 0) firstCell = control;
                if (firstCell != null)
                {
                    Point edgePoint = CellEdgePoint(groupMoveLeft, firstCell, false);
                    Cursor.Position = edgePoint;
                    Application.DoEvents();
                    DragEventArgs groupArgs = new DragEventArgs(groupDragData, 0, edgePoint.X, edgePoint.Y,
                        DragDropEffects.All, DragDropEffects.None);
                    dragOver.Invoke(groupMoveLeft, new object[] { firstCell, groupArgs });
                    SimDropAtPoint(groupMoveLeft, firstCell, groupDragData, edgePoint, "group-left");
                    object groupCfg = GetCfg(groupMoveLeft);
                    Ok(ItemCount(groupCfg) == 4 &&
                        ItemGroupByPath(groupCfg, folder) == "mid-group" &&
                        ItemGroupByPath(groupCfg, bat) == "mid-group" &&
                        ItemAt(groupCfg, 2) == file && ItemAt(groupCfg, 3) == url &&
                        groupMoveLeft.Settings.groups.Count == 1,
                        "把分组拖到图标左侧会整组移到它之前");
                    completeDrag.Invoke(groupMoveLeft, new object[] { false });
                }
            }
            finally
            {
                Cursor.Position = midSavedCursor;
                Application.DoEvents();
                groupMoveLeft.Dispose();
            }

            // ---- 组内只剩一个图标时自动取消该组 ----
            string autoDir = Path.Combine(dir, "auto-ungroup");
            Directory.CreateDirectory(autoDir);
            EdgePeek.PeekForm autoRoot = new EdgePeek.PeekForm(autoDir);
            EdgePeek.Group autoGroup = new EdgePeek.Group { id = "auto-group", name = "自动" };
            autoRoot.Settings.groups.Add(autoGroup);
            autoRoot.Settings.items.Add(new EdgePeek.Entry { p = file, g = autoGroup.id });
            autoRoot.Settings.items.Add(new EdgePeek.Entry { p = url, g = autoGroup.id });
            autoRoot.Settings.items.Add(new EdgePeek.Entry
                { p = Path.Combine(Environment.SystemDirectory, "calc.exe") });
            autoRoot.CreateControl();
            autoRoot.Bounds = new Rectangle(200, 160, 360, 220);
            typeof(EdgePeek.PeekForm).GetMethod("Rebuild", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(autoRoot, null);
            Control autoHost = FindHost(autoRoot);
            Control autoGroupCell = null;
            foreach (Control control in autoHost.Controls)
                if (string.Equals(control.Tag as string, autoGroup.id, StringComparison.OrdinalIgnoreCase))
                    autoGroupCell = control;
            Ok(autoGroupCell != null && autoRoot.Settings.items.Count == 3,
                "两个图标的组正常折叠显示");
            MethodInfo requestRemoveMethod = typeof(EdgePeek.PeekForm).GetMethod("RequestRemove",
                BindingFlags.Instance | BindingFlags.NonPublic);
            requestRemoveMethod.Invoke(autoRoot, new object[] { 0 });
            Application.DoEvents();
            Ok(autoRoot.Settings.groups.Count == 0 &&
                ItemGroupByPath(autoRoot.Settings, url) == null &&
                ItemCount(GetCfg(autoRoot)) == 2,
                "移除组内倒数第二个图标后自动解散该组");
            int autoGroupCells = 0;
            foreach (Control control in FindHost(autoRoot).Controls)
                if (control.Tag is string) autoGroupCells++;
            Ok(autoGroupCells == 0 && FindHost(autoRoot).Controls.Count == 2,
                "解散后组成员回到主面板按普通图标显示");
            typeof(EdgePeek.PeekForm).GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(autoRoot, null);
            autoRoot.Dispose();
            EdgePeek.PeekForm autoReload = new EdgePeek.PeekForm(autoDir);
            Ok(autoReload.Settings.groups.Count == 0 &&
                autoReload.Settings.items.Count == 2 &&
                ItemGroupByPath(autoReload.Settings, url) == null,
                "自动解散后的分组不会在重新加载时恢复");
            autoReload.Dispose();

            // ---- 加载含单个图标的旧分组配置时同样自动取消该组 ----
            autoDir = Path.Combine(dir, "auto-ungroup-load");
            Directory.CreateDirectory(autoDir);
            EdgePeek.PeekForm loadRoot = new EdgePeek.PeekForm(autoDir);
            EdgePeek.Group loadGroup = new EdgePeek.Group { id = "load-group", name = "旧组" };
            loadRoot.Settings.groups.Add(loadGroup);
            loadRoot.Settings.items.Add(new EdgePeek.Entry { p = file, g = loadGroup.id });
            EdgePeek.PanelState loadPanel = new EdgePeek.PanelState();
            loadPanel.id = "load-panel";
            loadPanel.groupId = loadGroup.id;
            loadRoot.Settings.panels.Add(loadPanel);
            typeof(EdgePeek.PeekForm).GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(loadRoot, null);
            loadRoot.Dispose();
            EdgePeek.PeekForm loadReload = new EdgePeek.PeekForm(autoDir);
            Ok(loadReload.Settings.groups.Count == 0 &&
                ItemGroupByPath(loadReload.Settings, file) == null &&
                loadReload.Settings.panels.Count == 1,
                "旧配置里只剩一个图标的分组在加载时自动取消并清理遗留组面板");
            loadReload.Dispose();

            int narrowDragWidth = (int)minimumWidthMethod.Invoke(dragForm, null);
            float dragScale = dropCell.Width / 88f;
            dragForm.Width = narrowDragWidth;
            Application.DoEvents();
            Point dragCursor = Cursor.Position;
            Cursor dragCursorShape = Cursor.Current;
            try
            {
                Cursor.Position = new Point(dragForm.Right + 40, dragForm.Top + 40);
                dragActive.SetValue(dragForm, true);
                dragIndex.SetValue(dragForm, 1);
                dragPath.SetValue(dragForm, file);
                dragOver.Invoke(dragForm, new object[] { animationTarget, animationArgs });
                GiveFeedbackEventArgs feedbackArgs = new GiveFeedbackEventArgs(DragDropEffects.Move, true);
                dragFeedback.Invoke(dragForm, new object[] { dragForm, feedbackArgs });
                Ok(!feedbackArgs.UseDefaultCursors && Cursor.Current.Handle == Cursors.Hand.Handle,
                    "拖出面板时保持手型光标而不是禁止符号");
                QueryContinueDragEventArgs continueArgs = MakeQueryArgs(DragAction.Continue, false);
                queryDrag.Invoke(dragForm, new object[] { dragForm, continueArgs });
                Ok((bool)deleteHint.GetValue(dragForm) && insertionLine != null && IsOwnVisible(insertionLine),
                    "拖出面板时显示动态删除提示");
                RectangleF narrowHint = (RectangleF)dragLineHint.GetValue(dragForm);
                Ok(narrowHint.Left >= 0 && narrowHint.Right <= insertionLine.Width &&
                    narrowHint.Width >= insertionLine.Width - Math.Round(17 * dragScale) &&
                    narrowHint.Top >= 0 && narrowHint.Bottom <= insertionLine.Height,
                    "最窄面板下删除提示完整收进图层且文字空间不被裁切");
                Type hintLocalization = typeof(EdgePeek.PeekForm).Assembly.GetType("EdgePeek.L");
                MethodInfo hintTranslate = hintLocalization.GetMethod("T", BindingFlags.Public | BindingFlags.Static);
                string hintText = (string)hintTranslate.Invoke(null, new object[] { "DragOutRemoveHint" });
                bool hintCompact = narrowHint.Width < insertionLine.Font.Size * 14f;
                int hintTextWidth = Math.Max((int)Math.Round(20 * dragScale),
                    (int)Math.Round(narrowHint.Width) -
                    (int)Math.Round((hintCompact ? 14 : 36) * dragScale));
                using (Graphics hintGraphics = insertionLine.CreateGraphics())
                using (StringFormat hintFormat = new StringFormat())
                {
                    hintFormat.Alignment = StringAlignment.Near;
                    hintFormat.LineAlignment = StringAlignment.Center;
                    SizeF hintSize = hintGraphics.MeasureString(hintText,
                        insertionLine.Font, hintTextWidth, hintFormat);
                    Ok(hintSize.Height <= narrowHint.Height + 1f,
                        "删除提示高度按标准字体实际换行结果自适应，长文本不会被裁切");
                }
                int hintShownAt = (int)dragLineShownAt.GetValue(dragForm);
                float hintPulse = deleteHintPulse == null ? 0f : (float)deleteHintPulse.GetValue(insertionLine);
                for (int i = 0; i < 8; i++)
                    queryDrag.Invoke(dragForm, new object[] { dragForm, MakeQueryArgs(DragAction.Continue, false) });
                Ok((int)dragLineShownAt.GetValue(dragForm) == hintShownAt &&
                    deleteHintPulse != null && (float)deleteHintPulse.GetValue(insertionLine) == hintPulse,
                    "连续拖动查询不会反复重置删除提示透明度");
                QueryContinueDragEventArgs dropArgs = MakeQueryArgs(DragAction.Drop, false);
                queryDrag.Invoke(dragForm, new object[] { dragForm, dropArgs });
                Ok(dropArgs.Action == DragAction.Drop,
                    "拖到面板外松手进入删除确认而不是直接删除");
                Ok(insertionLine != null && !IsOwnVisible(insertionLine),
                    "拖出面板时发光插入线立即隐藏");
                completeDrag.Invoke(dragForm, new object[] { false });
                object pendingCfg = GetCfg(dragForm);
                Ok(ItemCount(pendingCfg) == 3 && ItemAt(pendingCfg, 1) == file,
                    "拖出松开后等待确认，图标仍然保留");
                confirmDragRemoval.Invoke(dragForm, new object[] { file, -1, DialogResult.No });
                Ok(ItemCount(GetCfg(dragForm)) == 3,
                    "取消拖出删除确认时保留快捷方式");
                bool standardDialogSeen = false;
                bool confirmationHiddenImmediately = false;
                Timer closeConfirmation = new Timer();
                closeConfirmation.Interval = 80;
                closeConfirmation.Tick += delegate
                {
                    IntPtr confirmation = FindStandardConfirmation(Process.GetCurrentProcess().Id);
                    if (confirmation == IntPtr.Zero) return;
                    closeConfirmation.Stop();
                    standardDialogSeen = true;
                    IntPtr noButton = FindStandardNoButton(confirmation);
                    SendMessage(confirmation, 0x0111, new IntPtr(7), noButton);
                    confirmationHiddenImmediately = !IsWindowVisible(confirmation);
                };
                closeConfirmation.Start();
                DialogResult confirmationResult;
                dragRemovalConfirming.SetValue(dragForm, true);
                try { confirmationResult = (DialogResult)showDragRemovalConfirmation.Invoke(dragForm, null); }
                finally { dragRemovalConfirming.SetValue(dragForm, false); }
                closeConfirmation.Dispose();
                Ok(standardDialogSeen && confirmationResult == DialogResult.No && confirmationHiddenImmediately,
                    "使用 Windows 标准确认框，点击否后立即关闭");
                dragRemovalConfirming.SetValue(dragForm, true);
                confirmDragRemoval.Invoke(dragForm, new object[] { file, -1, DialogResult.None });
                dragRemovalConfirming.SetValue(dragForm, false);
                Timer duplicateRemoval = (Timer)removeTimer.GetValue(dragForm);
                Ok(ItemCount(GetCfg(dragForm)) == 3 &&
                    (duplicateRemoval == null || !duplicateRemoval.Enabled),
                    "确认框显示期间不会重复弹出或启动移除");
                confirmDragRemoval.Invoke(dragForm, new object[] { file, -1, DialogResult.Yes });
                Timer removalAnimation = (Timer)removeTimer.GetValue(dragForm);
                Ok(removalAnimation != null && removalAnimation.Enabled && ItemCount(GetCfg(dragForm)) == 3,
                    "确认后先播放移除动画，动画结束后才更新配置");
                commitAnimatedRemove.Invoke(dragForm, null);
                object removedCfg = GetCfg(dragForm);
                Ok(ItemCount(removedCfg) == 2 && ItemAt(removedCfg, 0) == bat &&
                    ItemAt(removedCfg, 1) == url,
                    "拖出确认后仅移除快捷方式并保留其他图标");
                Ok(File.Exists(file), "拖出确认移除不会删除原文件");

                dragActive.SetValue(dragForm, true);
                dragIndex.SetValue(dragForm, 0);
                dragPath.SetValue(dragForm, bat);
                QueryContinueDragEventArgs cancelArgs = MakeQueryArgs(DragAction.Cancel, true);
                queryDrag.Invoke(dragForm, new object[] { dragForm, cancelArgs });
                completeDrag.Invoke(dragForm, new object[] { false });
                object keptCfg = GetCfg(dragForm);
                Ok(cancelArgs.Action == DragAction.Cancel && ItemCount(keptCfg) == 2 &&
                    ItemAt(keptCfg, 0) == bat,
                    "按 Esc 或主动取消拖动时不会进入删除确认");
            }
            finally { Cursor.Position = dragCursor; Cursor.Current = dragCursorShape; }
            dragForm.Dispose();
        }

        Mark("group panels, folded previews and cross-panel drag test");
        {
            string groupDir = Path.Combine(dir, "groups");
            Directory.CreateDirectory(groupDir);
            EdgePeek.PeekForm groupRoot = new EdgePeek.PeekForm(groupDir);
            EdgePeek.Group firstGroup = new EdgePeek.Group { id = "group-a", name = "工作" };
            EdgePeek.Group secondGroup = new EdgePeek.Group { id = "group-b", name = "工具" };
            groupRoot.Settings.groups.Add(firstGroup);
            groupRoot.Settings.groups.Add(secondGroup);
            groupRoot.Settings.items.Add(new EdgePeek.Entry
                { p = file, n = "Counter-Strike Global Offensive - 快捷方式", g = firstGroup.id });
            groupRoot.Settings.items.Add(new EdgePeek.Entry { p = url, g = firstGroup.id });
            groupRoot.Settings.items.Add(new EdgePeek.Entry { p = folder, g = secondGroup.id });
            groupRoot.Settings.items.Add(new EdgePeek.Entry
                { p = Path.Combine(Environment.SystemDirectory, "calc.exe"), g = secondGroup.id });
            groupRoot.Settings.items.Add(new EdgePeek.Entry
                { p = Path.Combine(Environment.SystemDirectory, "mspaint.exe"), g = secondGroup.id });
            groupRoot.Settings.items.Add(new EdgePeek.Entry
                { p = Path.Combine(Environment.SystemDirectory, "cmd.exe"), g = secondGroup.id });
            groupRoot.Settings.items.Add(new EdgePeek.Entry
                { p = Path.Combine(Environment.SystemDirectory, "control.exe"), g = secondGroup.id });
            groupRoot.Settings.items.Add(new EdgePeek.Entry { p = bat });
            typeof(EdgePeek.PeekForm).GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(groupRoot, null);
            typeof(EdgePeek.PeekForm).GetMethod("Rebuild", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(groupRoot, null);
            groupRoot.CreateControl();
            groupRoot.Bounds = new Rectangle(180, 140, 360, 240);
            typeof(EdgePeek.PeekForm).GetMethod("Rebuild", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(groupRoot, null);
            Control groupRootHost = FindHost(groupRoot);
            int foldedGroups = 0;
            foreach (Control control in groupRootHost.Controls)
                if (control.Tag is string) foldedGroups++;
            Ok(foldedGroups == 2 && groupRootHost.Controls.Count == 3,
                "根面板把每个分组折叠为一个图标并保留未分组图标");

            Type runtimeType = typeof(EdgePeek.PeekForm).Assembly.GetType("EdgePeek.AppRuntime");
            object runtime = Activator.CreateInstance(runtimeType,
                BindingFlags.Instance | BindingFlags.NonPublic, null,
                new object[] { groupRoot, groupDir }, null);
            runtimeType.GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(runtime, null);
            System.Collections.IList runtimeForms =
                (System.Collections.IList)runtimeType.GetField("_forms", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(runtime);
            Ok(runtimeForms.Count == 1, "启动时只恢复配置中实际存在的组面板");

            System.Collections.IList runtimeFlyouts =
                (System.Collections.IList)runtimeType.GetField("_flyouts", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(runtime);
            Control firstGroupCell = null;
            foreach (Control control in groupRootHost.Controls)
                if (string.Equals(control.Tag as string, firstGroup.id, StringComparison.OrdinalIgnoreCase))
                    firstGroupCell = control;
            SimClick(firstGroupCell);
            Application.DoEvents();
            Ok(runtimeForms.Count == 1 && runtimeFlyouts.Count == 1 && groupRoot.Settings.panels.Count == 1,
                "点击折叠分组只打开临时弹出层且不创建或保存独立容器");
            EdgePeek.PeekForm firstGroupForm = runtimeFlyouts.Count == 1
                ? (EdgePeek.PeekForm)runtimeFlyouts[0] : null;
            if (firstGroupForm != null)
            {
                MethodInfo getIcon = typeof(EdgePeek.PeekForm).GetMethod("GetIcon",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                object rootIcon = getIcon.Invoke(groupRoot, new object[] { url });
                object flyoutIcon = getIcon.Invoke(firstGroupForm, new object[] { url });
                Ok(ReferenceEquals(rootIcon, flyoutIcon) && rootIcon != null,
                    "主面板与分组弹出层共享同一系统图标缓存");
            }
            Ok(firstGroupForm != null && (bool)GetProperty(firstGroupForm, "IsGroupFlyout") &&
                (string)GetProperty(firstGroupForm, "GroupId") == firstGroup.id &&
                (string)GetProperty(firstGroupForm, "PanelTitle") == firstGroup.name,
                "分组弹出层使用分组名称且属于临时浮层");
            Control rootGrip = (Control)typeof(EdgePeek.PeekForm).GetField("_grip",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(groupRoot);
            Control flyoutGrip = firstGroupForm == null ? null : (Control)typeof(EdgePeek.PeekForm)
                .GetField("_grip", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(firstGroupForm);
            Ok(flyoutGrip != null && flyoutGrip.Height == rootGrip.Height,
                "分组弹出层头部高度与主面板一致");
            Ok(firstGroupForm != null && Math.Abs(firstGroupForm.Opacity - groupRoot.Opacity) < 0.001,
                "分组弹出层不透明度与主面板一致");
            Control firstGroupHost = firstGroupForm == null ? null : FindHost(firstGroupForm);
            Ok(firstGroupForm != null && firstGroupHost != null && flyoutGrip.BackColor == firstGroupHost.BackColor,
                "分组弹出层头部背景与内容区一致");
            bool firstGroupNormalCells = firstGroupHost != null && firstGroupHost.Controls.Count == 2;
            if (firstGroupHost != null)
                foreach (Control control in firstGroupHost.Controls)
                    if (!(control.Tag is int)) firstGroupNormalCells = false;
            Ok(firstGroupNormalCells, "分组弹出层显示组员的正常大小图标而不是嵌套分组");
            int flyoutCellWidth = firstGroupForm == null ? 0
                : (int)typeof(EdgePeek.PeekForm).GetMethod("S", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(firstGroupForm, new object[] { 88 });
            int flyoutCellHeight = firstGroupForm == null ? 0
                : (int)typeof(EdgePeek.PeekForm).GetMethod("S", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(firstGroupForm, new object[] { 54 });
            bool flyoutMatchingCells = firstGroupHost != null && firstGroupHost.Controls.Count == 2;
            if (firstGroupHost != null)
                foreach (Control control in firstGroupHost.Controls)
                    if (control.Width != flyoutCellWidth || control.Height != flyoutCellHeight)
                        flyoutMatchingCells = false;
            Ok(flyoutMatchingCells && firstGroupCell != null &&
                flyoutCellWidth == firstGroupCell.Width && flyoutCellHeight == firstGroupCell.Height,
                "分组弹出层格子尺寸与主面板一致");

            MethodInfo runtimeOpenFlyout = runtimeType.GetMethod("OpenGroupFlyout", BindingFlags.Instance | BindingFlags.NonPublic);
            runtimeOpenFlyout.Invoke(runtime, new object[] { firstGroup.id, firstGroupCell });
            Application.DoEvents();
            Ok(runtimeFlyouts.Count == 1 && ReferenceEquals(runtimeFlyouts[0], firstGroupForm),
                "重复打开同一分组会复用已有弹出层");
            runtimeOpenFlyout.Invoke(runtime, new object[] { secondGroup.id, firstGroupCell });
            Application.DoEvents();
            Ok(runtimeFlyouts.Count == 1 && runtimeForms.Count == 1 &&
                (string)GetProperty(runtimeFlyouts[0], "GroupId") == secondGroup.id,
                "打开另一分组会替换当前弹出层且不产生额外容器");
            EdgePeek.PeekForm secondFlyout = runtimeFlyouts.Count == 1
                ? (EdgePeek.PeekForm)runtimeFlyouts[0] : null;
            Control secondFlyoutHost = secondFlyout == null ? null : FindHost(secondFlyout);
            Dictionary<int, int> flyoutRows = new Dictionary<int, int>();
            bool flyoutThreeColumnLimit = secondFlyoutHost != null && secondFlyoutHost.Controls.Count == 5;
            if (secondFlyoutHost != null)
                foreach (Control control in secondFlyoutHost.Controls)
                {
                    int row;
                    if (!flyoutRows.TryGetValue(control.Top, out row)) row = 0;
                    flyoutRows[control.Top] = row + 1;
                }
            foreach (int count in flyoutRows.Values)
                if (count > 3) flyoutThreeColumnLimit = false;
            Ok(flyoutThreeColumnLimit && flyoutRows.Count == 2,
                "分组弹出层最多每行三个图标并自动换行");
            runtimeType.GetMethod("CloseGroupFlyouts", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(runtime, null);
            Ok(runtimeFlyouts.Count == 0 && runtimeForms.Count == 1,
                "关闭分组弹出层不会关闭主面板或删除分组数据");

            MethodInfo runtimeOpenGroup = runtimeType.GetMethod("OpenGroup", BindingFlags.Instance | BindingFlags.NonPublic);
            runtimeOpenGroup.Invoke(runtime, new object[] { firstGroup.id });
            Ok(runtimeForms.Count == 2, "仍可通过独立面板入口打开持久化组面板");
            runtimeOpenGroup.Invoke(runtime, new object[] { secondGroup.id });
            Application.DoEvents();
            EdgePeek.PeekForm secondGroupForm = null;
            foreach (object candidate in runtimeForms)
            {
                EdgePeek.PeekForm candidateForm = (EdgePeek.PeekForm)candidate;
                if ((string)GetProperty(candidateForm, "GroupId") == secondGroup.id) secondGroupForm = candidateForm;
            }
            Ok(secondGroupForm != null && runtimeForms.Count == 3,
                "不同分组可以按需打开为多个独立容器");

            string internalGroupFormat = (string)typeof(EdgePeek.PeekForm).GetField("InternalDragFormat",
                BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            DataObject crossGroupData = new DataObject();
            crossGroupData.SetData(internalGroupFormat, bat);
            SimDropAt(secondGroupForm, FindHost(secondGroupForm), crossGroupData, "cross-panel-empty");
            Ok(ItemGroupByPath(groupRoot.Settings, bat) == secondGroup.id,
                "跨面板拖到组面板空白处会归入目标分组");
            Control secondGroupCell = null;
            foreach (Control control in groupRootHost.Controls)
                if (string.Equals(control.Tag as string, secondGroup.id, StringComparison.OrdinalIgnoreCase))
                    secondGroupCell = control;
            crossGroupData.SetData(internalGroupFormat, file);
            SimDropAt(groupRoot, secondGroupCell, crossGroupData, "cross-panel-group");
            Ok(ItemGroupByPath(groupRoot.Settings, file) == secondGroup.id &&
                FindHost(secondGroupForm).Controls.Count == 7,
                "跨面板拖到折叠分组图标会加入该分组");
            Ok(ItemGroupByPath(groupRoot.Settings, url) == null && groupRoot.Settings.groups.Count == 1,
                "组内只剩一个图标时自动取消该组并把它退回未分组");

            SetProperty(secondGroupForm, "PanelPinned", true);
            SetProperty(groupRoot, "PanelPinned", false);
            typeof(EdgePeek.PeekForm).GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(groupRoot, null);
            Ok((bool)GetProperty(secondGroupForm, "PanelPinned") && !(bool)GetProperty(groupRoot, "PanelPinned") &&
                !groupRoot.Settings.pinned && groupRoot.Settings.panels[2].pinned,
                "不同面板的置顶状态互不影响并分别持久化");

            SetProperty(secondGroupForm, "ExitConfirmed", true);
            secondGroupForm.Close();
            Application.DoEvents();
            Ok(runtimeForms.Count == 1 && groupRoot.Settings.panels.Count == 1,
                "关闭组面板只移除容器状态并保留图标和分组");
            runtimeOpenGroup.Invoke(runtime, new object[] { secondGroup.id });
            Ok(runtimeForms.Count == 2 && groupRoot.Settings.panels.Count == 2,
                "已关闭的组面板可以从菜单重新打开");

            runtimeType.GetMethod("Shutdown", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(runtime, null);
            ((IDisposable)runtime).Dispose();
            EdgePeek.PeekForm groupReload = new EdgePeek.PeekForm(groupDir);
            Ok(groupReload.Settings.groups.Count == 1 && groupReload.Settings.items.Count == 8 &&
                groupReload.Settings.panels.Count == 2 &&
                ItemGroupByPath(groupReload.Settings, file) == secondGroup.id &&
                ItemGroupByPath(groupReload.Settings, url) == null &&
                ItemGroupByPath(groupReload.Settings, folder) == secondGroup.id &&
                ItemGroupByPath(groupReload.Settings, bat) == secondGroup.id,
                "分组、组员和多面板状态保存后重新加载不丢失");
            groupReload.Dispose();

            // ---- 外部拖放到折叠分组图标直接加入该组（独立目录，不影响前面的持久化校验） ----
            string extDir = Path.Combine(dir, "external-group");
            Directory.CreateDirectory(extDir);
            EdgePeek.PeekForm extRoot = new EdgePeek.PeekForm(extDir);
            EdgePeek.Group extGroup = new EdgePeek.Group { id = "ext-group", name = "外部" };
            extRoot.Settings.groups.Add(extGroup);
            extRoot.Settings.items.Add(new EdgePeek.Entry { p = file, g = extGroup.id });
            string extExisting = Path.Combine(extDir, "existing.txt");
            File.WriteAllText(extExisting, "existing");
            extRoot.Settings.items.Add(new EdgePeek.Entry { p = extExisting });
            string extUngrouped = Path.Combine(extDir, "ungrouped.txt");
            File.WriteAllText(extUngrouped, "ungrouped");
            extRoot.Settings.items.Add(new EdgePeek.Entry { p = extUngrouped });
            typeof(EdgePeek.PeekForm).GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(extRoot, null);
            typeof(EdgePeek.PeekForm).GetMethod("Rebuild", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(extRoot, null);
            extRoot.CreateControl();
            extRoot.Bounds = new Rectangle(180, 140, 360, 240);
            typeof(EdgePeek.PeekForm).GetMethod("Rebuild", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(extRoot, null);
            Control extHost = FindHost(extRoot);
            Control extCell = null;
            for (int i = 0; i < extHost.Controls.Count; i++)
            {
                Control c = extHost.Controls[i];
                if (c.Tag is string && (string)c.Tag == extGroup.id) { extCell = c; break; }
            }
            string extPath = Path.Combine(extDir, "external.txt");
            File.WriteAllText(extPath, "external");
            DataObject extData = new DataObject();
            extData.SetData(DataFormats.FileDrop, new string[] { extPath });
            SimDropAt(extRoot, extCell, extData, "external group");
            bool extInGroup = false;
            foreach (EdgePeek.Entry entry in extRoot.Settings.items)
                if (entry.p == extPath && entry.g == extGroup.id) extInGroup = true;
            Ok(extInGroup, "外部文件拖到分组图标直接加入该组");

            DataObject extExistingData = new DataObject();
            extExistingData.SetData(DataFormats.FileDrop, new string[] { extExisting });
            Control extCell2 = null;
            foreach (Control control in extHost.Controls)
                if (string.Equals(control.Tag as string, extGroup.id, StringComparison.OrdinalIgnoreCase))
                    extCell2 = control;
            SimDropAt(extRoot, extCell2, extExistingData, "existing group");
            Ok(ItemGroupByPath(extRoot.Settings, extExisting) == extGroup.id,
                "容器内已有条目拖到分组图标会移入该组");

            Control extNormalCell = null;
            foreach (Control control in extHost.Controls)
            {
                if (!(control.Tag is int)) continue;
                int idx = (int)control.Tag;
                if (idx >= 0 && idx < extRoot.Settings.items.Count &&
                    extRoot.Settings.items[idx].p == extUngrouped)
                {
                    extNormalCell = control;
                    break;
                }
            }
            string extNew = Path.Combine(extDir, "combine.txt");
            File.WriteAllText(extNew, "combine");
            DataObject extCombineData = new DataObject();
            extCombineData.SetData(DataFormats.FileDrop, new string[] { extNew });
            SimDropAt(extRoot, extNormalCell, extCombineData, "external combine");
            Ok(extRoot.Settings.groups.Count == 2 &&
                !string.IsNullOrEmpty(ItemGroupByPath(extRoot.Settings, extUngrouped)) &&
                ItemGroupByPath(extRoot.Settings, extUngrouped) == ItemGroupByPath(extRoot.Settings, extNew) &&
                ItemGroupByPath(extRoot.Settings, extUngrouped) != extGroup.id,
                "外部内容拖到未分组图标会与该图标合成新分组");
            extRoot.Dispose();

            // ---- 可添加重复图标开关（独立目录） ----
            string dupDir = Path.Combine(dir, "duplicates");
            Directory.CreateDirectory(dupDir);
            EdgePeek.PeekForm dupRoot = new EdgePeek.PeekForm(dupDir);
            Ok(!dupRoot.Settings.allowDuplicates, "默认不添加重复图标");
            string dupFile = Path.Combine(dupDir, "dup.txt");
            File.WriteAllText(dupFile, "dup");
            dupRoot.CreateControl();
            dupRoot.Bounds = new Rectangle(200, 160, 320, 220);
            typeof(EdgePeek.PeekForm).GetMethod("Rebuild", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(dupRoot, null);
            Control dupHost = FindHost(dupRoot);
            DataObject dupData = new DataObject();
            dupData.SetData(DataFormats.FileDrop, new string[] { dupFile });
            SimDropAt(dupRoot, dupHost, dupData, "dup first");
            Ok(ItemCount(GetCfg(dupRoot)) == 1, "默认去重：拖入同一内容只保留一个图标");
            SimDropAt(dupRoot, dupHost, dupData, "dup blocked");
            Ok(ItemCount(GetCfg(dupRoot)) == 1, "默认去重：重复拖入不新增");
            dupRoot.Settings.allowDuplicates = true;
            SimDropAt(dupRoot, dupHost, dupData, "dup allowed");
            Ok(ItemCount(GetCfg(dupRoot)) == 2, "开启可添加重复图标后重复拖入会新增");
            typeof(EdgePeek.PeekForm).GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(dupRoot, null);
            dupRoot.Dispose();
            EdgePeek.PeekForm dupReload = new EdgePeek.PeekForm(dupDir);
            Ok(dupReload.Settings.allowDuplicates && ItemCount(GetCfg(dupReload)) == 2,
                "重复图标开关与重复条目保存后重新加载不丢失");
            DataObject dupData2 = new DataObject();
            dupData2.SetData(DataFormats.FileDrop, new string[] { dupFile });
            dupReload.Settings.allowDuplicates = false;
            SimDropAt(dupReload, FindHost(dupReload), dupData2, "dup blocked again");
            Ok(ItemCount(GetCfg(dupReload)) == 2, "再次关闭后重复拖入恢复去重");

            // ---- 重复条目索引精确性：每个格子 Tag 指向自己的条目，移除命中鼠标所在副本 ----
            EdgePeek.Config dupCfg = dupReload.Settings;
            dupCfg.items[1].n = "第二副本";
            typeof(EdgePeek.PeekForm).GetMethod("Rebuild", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(dupReload, null);
            Control dupCell0 = FindCell(FindHost(dupReload), 0);
            Control dupCell1 = FindCell(FindHost(dupReload), 1);
            Ok(dupCell0 != null && dupCell1 != null && (int)dupCell0.Tag == 0 && (int)dupCell1.Tag == 1,
                "重复条目各自的格子 Tag 指向自己的真实索引");
            if (dupCell1 != null && dupCell1.Controls.Count > 0)
            {
                SimClick(dupCell1.Controls[0]);
                Ok(ItemCount(dupCfg) == 1 && !string.Equals(dupCfg.items[0].n, "第二副本", StringComparison.Ordinal),
                    "移除第二个重复图标时删除的是鼠标所在副本");
            }
            dupReload.Dispose();
        }

        Mark("tray minimize test");
        {
            Type ft = typeof(EdgePeek.PeekForm);
            NotifyIcon tray = (NotifyIcon)ft.GetField("_tray", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
            form.Show();
            Application.DoEvents();
            long taskbarStyle = GetWindowLongPtr(form.Handle, -20).ToInt64();
            Ok(!form.ShowInTaskbar && (taskbarStyle & 0x80) != 0 && (taskbarStyle & 0x40000) == 0,
                "运行窗口不显示任务栏按钮且保持工具窗口样式");
            Ok(form.Visible && tray.Visible, "运行时托盘图标常驻");
            Timer desktopWatch = (Timer)ft.GetField("_desktopWatch", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
            Ok(desktopWatch != null && desktopWatch.Enabled, "桌面层级监听已启动");
            MethodInfo isDesktopClass = ft.GetMethod("IsDesktopWindowClass", BindingFlags.Static | BindingFlags.NonPublic);
            Ok((bool)isDesktopClass.Invoke(null, new object[] { "Progman" }) &&
                (bool)isDesktopClass.Invoke(null, new object[] { "WorkerW" }) &&
                !(bool)isDesktopClass.Invoke(null, new object[] { "CabinetWClass" }),
                "只识别桌面与任务栏，不误判普通应用窗口");
            EdgePeek.Config desktopCfg = (EdgePeek.Config)GetCfg(form);
            bool oldPinned = desktopCfg.pinned;
            desktopCfg.pinned = false;
            form.TopMost = false;
            MethodInfo applyDesktop = ft.GetMethod("ApplyDesktopTopMost", BindingFlags.Instance | BindingFlags.NonPublic);
            applyDesktop.Invoke(form, new object[] { true });
            long desktopStyle = GetWindowLongPtr(form.Handle, -20).ToInt64();
            Ok(form.TopMost && (desktopStyle & 0x8) != 0 && !desktopCfg.pinned,
                "Win+D 桌面状态临时置顶且不改写图钉设置");
            applyDesktop.Invoke(form, new object[] { false });
            desktopStyle = GetWindowLongPtr(form.Handle, -20).ToInt64();
            Ok(!form.TopMost && (desktopStyle & 0x8) == 0 && !desktopCfg.pinned,
                "离开桌面后恢复未置顶窗口层级");
            desktopCfg.pinned = oldPinned;
            form.TopMost = oldPinned;
            SendMessage(form.Handle, 0x0112, new IntPtr(0xF020), IntPtr.Zero);
            Ok(form.Visible && form.WindowState != FormWindowState.Minimized,
                "Win+D 等系统最小化命令不会隐藏面板");
            form.WindowState = FormWindowState.Minimized;
            Application.DoEvents();
            Ok(form.Visible && form.WindowState == FormWindowState.Normal,
                "系统直接最小化时也会立即恢复桌面显示");
            ft.GetMethod("MinimizeToTray", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, null);
            Ok(!form.Visible && tray.Visible, "最小化后面板隐藏并显示托盘图标");
            ft.GetMethod("RestoreFromTray", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, null);
            taskbarStyle = GetWindowLongPtr(form.Handle, -20).ToInt64();
            Ok(form.Visible && tray.Visible && !form.ShowInTaskbar &&
                (taskbarStyle & 0x80) != 0 && (taskbarStyle & 0x40000) == 0,
                "从托盘恢复后托盘图标仍常驻且不显示任务栏按钮");
            FieldInfo f10OwnerField = ft.GetField("_f10HotkeyOwner", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo showFromHotkey = ft.GetMethod("ShowFromHotkey", BindingFlags.Instance | BindingFlags.NonPublic);
            f10OwnerField.SetValue(form, true);
            ft.GetMethod("MinimizeToTray", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, null);
            Ok(!form.Visible, "F10 热键测试前面板已隐藏");
            showFromHotkey.Invoke(form, null);
            Ok(form.Visible && form.WindowState == FormWindowState.Normal,
                "按 F10 热键后隐藏的面板重新显示");
            showFromHotkey.Invoke(form, null);
            Ok(form.Visible && form.WindowState == FormWindowState.Normal,
                "面板可见时按 F10 热键仍保持在桌面显示");
            f10OwnerField.SetValue(form, false);
        }

        Mark("DPI, negative coordinates and working-area recovery test");
        {
            Type formType = typeof(EdgePeek.PeekForm);
            MethodInfo clampMethod = formType.GetMethod("ClampToWorkingArea",
                BindingFlags.Static | BindingFlags.NonPublic);
            Rectangle negativeArea = new Rectangle(-1920, -200, 1280, 900);
            Rectangle negativeClamped = (Rectangle)clampMethod.Invoke(null,
                new object[] { new Rectangle(-5000, 5000, 2000, 1200), negativeArea });
            Rectangle negativeNearEdge = (Rectangle)clampMethod.Invoke(null,
                new object[] { new Rectangle(1000, 800, 200, 120), negativeArea });
            Ok(negativeClamped == negativeArea && negativeNearEdge == new Rectangle(-840, 580, 200, 120),
                "窗口约束支持负坐标显示器并把越界位置移回工作区");

            string compatDir = Path.Combine(dir, "compatibility");
            Directory.CreateDirectory(compatDir);
            EdgePeek.Config compatCfg = new EdgePeek.Config();
            compatCfg.density = 5;
            compatCfg.cx = -10000;
            compatCfg.cy = -1;
            compatCfg.w = 260;
            compatCfg.h = 180;
            compatCfg.items.Add(new EdgePeek.Entry { p = file });
            compatCfg.items.Add(new EdgePeek.Entry { p = url });
            string compatJson;
            using (MemoryStream ms = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(EdgePeek.Config)).WriteObject(ms, compatCfg);
                compatJson = Encoding.UTF8.GetString(ms.ToArray());
            }
            File.WriteAllText(Path.Combine(compatDir, "config.json"), compatJson, new UTF8Encoding(false));
            EdgePeek.PeekForm compatForm = new EdgePeek.PeekForm(compatDir);
            Rectangle recoveredArea = Screen.FromPoint(new Point(compatForm.Left + compatForm.Width / 2,
                compatForm.Top + compatForm.Height / 2)).WorkingArea;
            Ok((bool)GetProperty(compatForm, "HasSavedPosition") &&
                compatForm.Settings.cx != -10000 && compatForm.Left >= recoveredArea.Left &&
                compatForm.Top >= recoveredArea.Top && compatForm.Right <= recoveredArea.Right &&
                compatForm.Bottom <= recoveredArea.Bottom,
                "负坐标保存位置不会被当成未设置，启动时会拉回可见工作区");
            Ok(compatForm.AutoScaleMode == AutoScaleMode.None,
                "关闭 WinForms 自动缩放，避免与手动 DPI 缩放重复");
            compatForm.Settings.cx = -1800;
            compatForm.Settings.cy = -100;
            Point negativeSavedPoint = (Point)formType.GetMethod("SavedPositionPoint",
                BindingFlags.Instance | BindingFlags.NonPublic).Invoke(compatForm, null);
            Ok(negativeSavedPoint == new Point(compatForm.Settings.cx + Math.Max(1, compatForm.Settings.w) / 2,
                compatForm.Settings.cy + Math.Max(1, compatForm.Settings.h) / 2),
                "负坐标保存位置按其真实中心选择显示器，不会误判为未设置");

            compatForm.Settings.cx = recoveredArea.Right + 500;
            compatForm.Settings.cy = recoveredArea.Bottom + 500;
            compatForm.Settings.w = recoveredArea.Width + 800;
            compatForm.Settings.h = recoveredArea.Height + 800;
            Rectangle offscreenTargetArea = Screen.FromPoint(new Point(
                compatForm.Settings.cx + compatForm.Settings.w / 2,
                compatForm.Settings.cy + compatForm.Settings.h / 2)).WorkingArea;
            formType.GetMethod("Position", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(compatForm, null);
            Ok(compatForm.Left >= offscreenTargetArea.Left && compatForm.Top >= offscreenTargetArea.Top &&
                compatForm.Right <= offscreenTargetArea.Right && compatForm.Bottom <= offscreenTargetArea.Bottom &&
                compatForm.Width <= offscreenTargetArea.Width && compatForm.Height <= offscreenTargetArea.Height,
                "分辨率缩小或显示器断开后，超大窗口会同时收敛宽高与位置");

            FieldInfo scaleField = formType.GetField("_s", BindingFlags.Instance | BindingFlags.NonPublic);
            float originalScale = (float)scaleField.GetValue(compatForm);
            Rectangle originalBounds = compatForm.Bounds;
            int originalCx = compatForm.Settings.cx, originalCy = compatForm.Settings.cy;
            int originalW = compatForm.Settings.w, originalH = compatForm.Settings.h;
            string originalConfigText = File.ReadAllText(Path.Combine(compatDir, "config.json"), Encoding.UTF8);
            MethodInfo handleDpi = formType.GetMethod("HandleDpiChanged", BindingFlags.Instance | BindingFlags.NonPublic);
            handleDpi.Invoke(compatForm, new object[] { (int)Math.Round(originalScale * 96),
                new Rectangle(originalBounds.X + 40, originalBounds.Y + 40, 84, 713) });
            Ok(compatForm.Bounds == originalBounds && compatForm.Settings.cx == originalCx &&
                compatForm.Settings.cy == originalCy && compatForm.Settings.w == originalW &&
                compatForm.Settings.h == originalH &&
                File.ReadAllText(Path.Combine(compatDir, "config.json"), Encoding.UTF8) == originalConfigText,
                "启动时相同 DPI 的通知不会重建布局或改写已保存几何");
            int targetDpi = Math.Abs(originalScale - 1.5f) > 0.01f ? 144 : 192;
            float targetScale = targetDpi / 96f;
            Rectangle available = Screen.FromControl(compatForm).WorkingArea;
            Rectangle suggested = new Rectangle(available.Left + 40, available.Top + 40,
                Math.Max(1, Math.Min((int)(260 * targetScale), available.Width - 80)),
                Math.Max(1, Math.Min((int)(180 * targetScale), available.Height - 80)));
            handleDpi.Invoke(compatForm, new object[] { targetDpi, suggested });
            Control dpiHost = FindHost(compatForm);
            Control dpiGrip = (Control)formType.GetField("_grip", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(compatForm);
            Control dpiPin = (Control)formType.GetField("_pin", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(compatForm);
            MethodInfo scaleMethod = formType.GetMethod("S", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo cellWidthMethod = formType.GetMethod("CellWidth", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo cellFontMethod = formType.GetMethod("CellFont", BindingFlags.Instance | BindingFlags.NonPublic);
            int scaledHeader = (int)scaleMethod.Invoke(compatForm, new object[] { 28 });
            int scaledCell = (int)scaleMethod.Invoke(compatForm, new object[] { 88 });
            int scaledButton = (int)scaleMethod.Invoke(compatForm, new object[] { 22 });
            Font dpiFont = (Font)cellFontMethod.Invoke(compatForm, null);
            Ok(Math.Abs((float)scaleField.GetValue(compatForm) - targetScale) < 0.001f &&
                dpiGrip.Height == scaledHeader && dpiPin.Width == scaledButton &&
                (int)cellWidthMethod.Invoke(compatForm, null) == scaledCell &&
                dpiHost.Padding.Top == (int)scaleMethod.Invoke(compatForm, new object[] { 8 }) &&
                Math.Abs(dpiFont.Size - 9.5f * targetScale) < 0.01f,
                "WM_DPICHANGED 会同步更新头部、按钮、格子、内距与字体");
            Ok(compatForm.Settings.w == compatForm.Width && compatForm.Settings.h == compatForm.Height &&
                compatForm.Settings.cx == compatForm.Left && compatForm.Settings.cy == compatForm.Top &&
                compatForm.Settings.dpi == targetDpi &&
                (int)GetProperty(compatForm, "Panel").GetType().GetField("dpi").GetValue(GetProperty(compatForm, "Panel")) == targetDpi,
                "DPI 切换后的新几何会持久化，重启后不会跳回旧尺寸");
            handleDpi.Invoke(compatForm, new object[] { (int)Math.Round(originalScale * 96), originalBounds });
            Ok(Math.Abs((float)scaleField.GetValue(compatForm) - originalScale) < 0.001f,
                "切回原显示器 DPI 后布局与字体比例同步恢复");
            compatForm.Settings.w = 240; compatForm.Settings.h = 160;
            object compatPanel = GetProperty(compatForm, "Panel");
            compatPanel.GetType().GetField("w").SetValue(compatPanel, 240);
            compatPanel.GetType().GetField("h").SetValue(compatPanel, 160);
            formType.GetMethod("MigrateLegacyGeometry", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(compatForm, new object[] { 120, 192 });
            Ok(compatForm.Settings.w == 384 && compatForm.Settings.h == 256 &&
                (int)compatPanel.GetType().GetField("w").GetValue(compatPanel) == 384 &&
                (int)compatPanel.GetType().GetField("h").GetValue(compatPanel) == 256 &&
                compatForm.Settings.dpi == 192,
                "旧版按系统 DPI 保存的几何会按显示器 DPI 比例迁移");
            compatForm.Dispose();
        }

        Mark("browser URL and taskbar Shell drag formats");
        {
            string dropDir = Path.Combine(dir, "external-drop-formats");
            Directory.CreateDirectory(dropDir);
            EdgePeek.PeekForm dropForm = new EdgePeek.PeekForm(dropDir);
            object dropCfg = GetCfg(dropForm);
            Type formType = typeof(EdgePeek.PeekForm);
            MethodInfo hasExternal = formType.GetMethod("HasExternalDropData",
                BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo getExternalEffect = formType.GetMethod("GetExternalDropEffect",
                BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo parseShell = formType.GetMethod("ParseShellIdList",
                BindingFlags.Static | BindingFlags.NonPublic);
            string browserUrl = "https://www.microsoft.com/edge";
            DataObject uriData = new DataObject();
            uriData.SetData(format: "text/uri-list", data: "# dragged link\r\n" + browserUrl + "\r\n", autoConvert: false);
            Ok((bool)hasExternal.Invoke(null, new object[] { uriData }),
                "浏览器 text/uri-list 拖放会被识别为可新增数据");
            Ok((DragDropEffects)getExternalEffect.Invoke(null,
                new object[] { uriData, DragDropEffects.Link }) == DragDropEffects.Link,
                "开始菜单和任务栏仅允许 Link 时仍可接收");
            Ok((DragDropEffects)getExternalEffect.Invoke(null,
                new object[] { uriData, DragDropEffects.Copy | DragDropEffects.Link }) == DragDropEffects.Copy,
                "同时允许 Copy 和 Link 时优先使用 Copy");
            Ok((DragDropEffects)getExternalEffect.Invoke(null,
                new object[] { uriData, DragDropEffects.Move }) == DragDropEffects.None,
                "不会把外部拖放误接收为可能移动源文件的 Move");
            SimDrop(dropForm, uriData, "uri-list");
            Ok(ItemCount(dropCfg) == 1 && ItemAt(dropCfg, 0) == browserUrl,
                "浏览器 URI 列表会跳过注释并保存网址");

            string uniformUrl = "https://www.example.org/browser-drag";
            DataObject uniformData = new DataObject();
            uniformData.SetData(format: "UniformResourceLocator", data: uniformUrl, autoConvert: false);
            SimDrop(dropForm, uniformData, "uniform-url");
            Ok(ItemCount(dropCfg) == 2 && ItemAt(dropCfg, 1) == uniformUrl,
                "UniformResourceLocator 格式的浏览器链接可以拖入");

            Mark("constructing real Shell CIDA");
            byte[] shellData = MakeShellIdList(root, file);
            Mark("parsing real Shell CIDA");
            string[] parsed = shellData == null ? new string[0] :
                (string[])parseShell.Invoke(null, new object[] { shellData });
            Ok(parsed.Length == 1 && parsed[0] == file,
                "任务栏 Shell IDList 会解析出真实文件路径");
            if (shellData != null)
            {
                DataObject shellDrop = new DataObject();
                shellDrop.SetData(format: "Shell IDList Array", data: shellData, autoConvert: false);
                Ok((bool)hasExternal.Invoke(null, new object[] { shellDrop }),
                    "任务栏 Shell IDList 拖放会被识别为可新增数据");
                SimDrop(dropForm, shellDrop, "shell-idlist");
                Ok(ItemCount(dropCfg) == 3 && ItemAt(dropCfg, 2) == file,
                    "任务栏图标可通过 Shell IDList 新增到容器");
            }
            string mozillaUrl = "https://www.mozilla.org/firefox";
            DataObject mozillaData = new DataObject();
            mozillaData.SetData(format: "text/x-moz-url", data: mozillaUrl + "\r\nFirefox page title", autoConvert: false);
            SimDrop(dropForm, mozillaData, "mozilla-url");
            Ok(ItemCount(dropCfg) == 4 && ItemAt(dropCfg, 3) == mozillaUrl,
                "Firefox text/x-moz-url 链接可以拖入且不会保存标题行");

            byte[] uriBytes = Encoding.UTF8.GetBytes("# browser stream\r\nhttps://example.org/one\r\nhttps://example.org/two\r\n");
            DataObject uriStream = new DataObject();
            uriStream.SetData(format: "text/uri-list", data: new MemoryStream(uriBytes), autoConvert: false);
            SimDrop(dropForm, uriStream, "uri-stream");
            Ok(ItemCount(dropCfg) == 6 && ItemAt(dropCfg, 4) == "https://example.org/one" &&
                ItemAt(dropCfg, 5) == "https://example.org/two",
                "浏览器字节流 URI 列表可一次保存多个网址");

            byte[] appsFolderData = MakeShellIdListZero("shell:AppsFolder");
            string[] appsFolderPaths = appsFolderData == null ? new string[0] :
                (string[])parseShell.Invoke(null, new object[] { appsFolderData });
            Ok(appsFolderPaths.Length == 1 && ShellTestNative.CanParse(appsFolderPaths[0]),
                "开始菜单应用目录的虚拟 Shell PIDL 会解析为可启动命名空间路径");

            string shellAppPath = @"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App";
            if (ShellTestNative.CanParse(shellAppPath))
            {
                MethodInfo getShellName = formType.GetMethod("GetShellDisplayName",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                string shellDisplayName = (string)getShellName.Invoke(dropForm, new object[] { shellAppPath });
                Ok(!string.IsNullOrEmpty(shellDisplayName) &&
                    !string.Equals(shellDisplayName, Path.GetFileName(shellAppPath), StringComparison.OrdinalIgnoreCase),
                    "AppsFolder 条目显示系统友好名称而不是 AUMID");
                MethodInfo getIcon = formType.GetMethod("GetIcon",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                using (Bitmap shellIcon = (Bitmap)getIcon.Invoke(dropForm, new object[] { shellAppPath }))
                    Ok(shellIcon != null && shellIcon.Width >= 32 && shellIcon.Height >= 32,
                        "AppsFolder 条目能提取非空系统图标");
            }

            string assetsPath = Path.Combine(root, "assets");
            byte[] combinedShellData = MakeShellIdList(root, assetsPath);
            if (combinedShellData != null)
            {
                DataObject combinedDrop = new DataObject();
                combinedDrop.SetData(format: DataFormats.FileDrop, data: new string[0], autoConvert: false);
                combinedDrop.SetData(format: "Shell IDList Array", data: combinedShellData, autoConvert: false);
                SimDrop(dropForm, combinedDrop, "empty-filedrop-with-shell-idlist");
                Ok(ItemCount(dropCfg) == 7 && ItemAt(dropCfg, 6) == assetsPath,
                    "开始菜单 FileDrop 为空时仍回退解析 Shell IDList");
            }

            string[] malformed = (string[])parseShell.Invoke(null, new object[] { new byte[] { 1, 0, 0, 0 } });
            Ok(malformed.Length == 0, "损坏的 Shell IDList 不会导致异常或无效条目");

            // ---- 开启重复后，同一拖放的 FileDrop 与 Shell IDList 不得各加一份 ----
            int beforeDupDrop = ItemCount(dropCfg);
            dropForm.Settings.allowDuplicates = true;
            DataObject dupDrop = new DataObject();
            dupDrop.SetData(format: DataFormats.FileDrop, data: new string[] { file }, autoConvert: false);
            if (shellData != null)
                dupDrop.SetData(format: "Shell IDList Array", data: shellData, autoConvert: false);
            SimDrop(dropForm, dupDrop, "filedrop-with-same-shell-idlist");
            Ok(ItemCount(dropCfg) == beforeDupDrop + 1,
                "开启重复后同一拖放的双格式内容也只新增一个图标");
            dropForm.Settings.allowDuplicates = false;
            dropForm.Dispose();
        }

        // ---- 已修复 bug 的回归测试（对应 AGENTS「已踩过的坑」） ----
        Mark("regression: fixed-bug invariants");

        MethodInfo entryPoint = typeof(EdgePeek.PeekForm).Assembly.EntryPoint;
        Ok(entryPoint != null && entryPoint.GetCustomAttributes(typeof(STAThreadAttribute), false).Length > 0,
            "拖放入口 Main 标注 [STAThread]（否则 OLE 拖放注册失败、文件拖不进）");

        MethodInfo mutexName = typeof(EdgePeek.PeekForm).GetMethod("InstanceMutexName",
            BindingFlags.Static | BindingFlags.NonPublic);
        string m1 = (string)mutexName.Invoke(null, new object[] { @"C:\Data\EdgePeek" });
        string m2 = (string)mutexName.Invoke(null, new object[] { @"C:\Data\EdgePeek\" });
        string m3 = (string)mutexName.Invoke(null, new object[] { @"c:\data\edgepeek" });
        string m4 = (string)mutexName.Invoke(null, new object[] { @"C:\Data\Other" });
        Ok(m1 == m2 && m1 == m3 && m1 != m4,
            "单实例 Mutex 名按目录归一化（忽略大小写/尾斜杠）并区分不同目录");

        Control regHost = FindHost(form);
        bool everyDropTarget = regHost != null && regHost.AllowDrop;
        if (regHost != null)
        {
            foreach (Control c in regHost.Controls)
            {
                if (c is Panel && (c.Tag is int || c.Tag is string) && !c.AllowDrop)
                    everyDropTarget = false;
            }
        }
        Ok(everyDropTarget, "背板与每个图标格子都显式 AllowDrop=true（否则收不到 OLE 拖放）");

        Control regCell = regHost != null ? FindCell(regHost, 0) : null;
        if (regCell != null)
        {
            MethodInfo showLine = typeof(EdgePeek.PeekForm).GetMethod("ShowInsertLine",
                BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo horiz = typeof(EdgePeek.PeekForm).GetField("_dragLineHorizontal",
                BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo goal = typeof(EdgePeek.PeekForm).GetField("_dragLineGoal",
                BindingFlags.Instance | BindingFlags.NonPublic);
            showLine.Invoke(form, new object[] { regCell, true });
            Ok((bool)horiz.GetValue(form) && !((Rectangle)goal.GetValue(form)).IsEmpty,
                "插入提示始终为竖向虚线（横排竖排一致）");
            typeof(EdgePeek.PeekForm).GetMethod("ClearDragLine",
                BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, null);
        }

        FieldInfo groupDragId = typeof(EdgePeek.PeekForm).GetField("_cellDragGroupId",
            BindingFlags.Instance | BindingFlags.NonPublic);
        groupDragId.SetValue(form, "gid-regression");
        typeof(EdgePeek.PeekForm).GetMethod("CompleteCellDrag",
            BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, new object[] { false });
        Ok(groupDragId.GetValue(form) == null,
            "整组拖动结束后清空 _cellDragGroupId（否则下次图标拖动被误判为组拖并禁用拖出删除）");
        Application.DoEvents();

        form.Dispose();
        form2.Dispose();
        try { if (File.Exists(bat)) File.Delete(bat); } catch { }

        Console.WriteLine(_fail == 0 ? "\nALL TESTS PASSED" : "\n" + _fail + " TEST(S) FAILED");
        Environment.Exit(_fail == 0 ? 0 : 1);
    }
}
