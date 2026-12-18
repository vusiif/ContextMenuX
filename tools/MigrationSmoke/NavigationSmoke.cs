using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Security;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using System.Xml;
using Microsoft.Win32;
using ContextMenuX.Controls;
using ContextMenuX.Methods;

internal static class NavigationSmoke
{
    internal static void Run(bool preview = false, string? renderDirectory = null)
    {
        CheckRapidScroll();
        // Only process-local profile variables are changed. No updater or menu action is invoked.
        string profile = Path.Combine(AppContext.BaseDirectory, "navigation-profile");
        string roaming = Path.Combine(profile, "Roaming");
        string local = Path.Combine(profile, "Local");
        string sendTo = Path.Combine(roaming, "Microsoft", "Windows", "SendTo");
        string winx = Path.Combine(local, "Microsoft", "Windows", "WinX");
        Directory.CreateDirectory(sendTo);
        Directory.CreateDirectory(Path.Combine(winx, "Group1"));
        string target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "notepad.exe");
        CreateShortcut(Path.Combine(sendTo, "中文 快捷方式.lnk"), target, "SendTo 中文");
        string readOnly = Path.Combine(sendTo, "只读 快捷方式.lnk");
        CreateShortcut(readOnly, target, "SendTo 只读");
        File.SetAttributes(readOnly, File.GetAttributes(readOnly) | FileAttributes.ReadOnly);
        CreateShortcut(Path.Combine(winx, "Group1", "01 - 中文 工具.lnk"), target, "WinX 中文");
        CreateShortcut(Path.Combine(winx, "Group1", "02 - 第二项.lnk"), target, "WinX 第二项");
        string sendToBefore = Snapshot(sendTo);
        string winxBefore = Snapshot(winx);
        Environment.SetEnvironmentVariable("APPDATA", roaming);
        Environment.SetEnvironmentVariable("LOCALAPPDATA", local);
        Assembly assembly = typeof(HighDpi).Assembly;
        InvokeStatic(assembly, "ContextMenuX.Methods.AppString", "LoadStrings");
        CheckControlBoundaries(assembly);
        InvokeStatic(assembly, "ContextMenuX.Methods.XmlDicHelper", "ReloadDics");
        CheckDetailedEdit(assembly, profile);
        CheckShellNewOrder(assembly);

        // Invalid or duplicate prefixes cannot use the old filename-swap implementation.
        Type winxType = assembly.GetType("ContextMenuX.Controls.WinXList", true)!;
        MethodInfo canSort = winxType.GetMethod("CanSortPaths", BindingFlags.Static | BindingFlags.NonPublic)!;
        AssertSort(canSort, new[] { "01 - First.lnk", "02 - Second.lnk" }, true);
        AssertSort(canSort, new[] { "First.lnk", "Second.lnk" }, false);
        AssertSort(canSort, new[] { "01 - First.lnk", "01 - Second.lnk" }, false);

        string fixture = Path.Combine(profile, "WinX-enumeration");
        Directory.CreateDirectory(fixture);
        string shortcut = Path.Combine(fixture, "Unnumbered.lnk");
        string desktopIni = Path.Combine(fixture, "desktop.ini");
        File.WriteAllText(shortcut, "Enumeration must not load or rewrite this fixture.");
        File.WriteAllText(desktopIni, "[LocalizedFileNames]\nUnnumbered.lnk=Fixture\n");
        string before = Snapshot(fixture);
        MethodInfo enumerate = winxType.GetMethod("GetDisplayPaths", BindingFlags.Static | BindingFlags.NonPublic)!;
        _ = enumerate.Invoke(null, new object[] { fixture });
        if(before != Snapshot(fixture)) throw new InvalidOperationException("WinX enumeration changed files.");
        Console.WriteLine("WinX enumeration OK: names and file contents unchanged; prefix guards passed.");

        string[] registryPaths = { @"HKCR\*\shell", @"HKCR\Directory\shell", @"HKCR\Directory\Background\shell",
            @"HKCR\Folder\shellex", @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell",
            @"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Discardable\PostSetup\ShellNew" };
        var registryBefore = registryPaths.ToDictionary(p => p, RegistrySnapshot);

        Type mainType = assembly.GetType("ContextMenuX.MainForm", true)!;
        using var form = (MyMainForm)Activator.CreateInstance(mainType, true)!;
        Exception? pageFailure = null;
        mainType.GetProperty("ReportPageError", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(form, new Action<Exception>(error => pageFailure = error));
        _ = form.Handle;
        string? timingMode = Environment.GetEnvironmentVariable("CONTEXTMENUX_NAV_TIMINGS");
        int.TryParse(Environment.GetEnvironmentVariable("CONTEXTMENUX_NAV_CYCLES"), out int cycles);
        bool measure = timingMode is "1" or "sidebar" || cycles > 0;
        if(measure)
        {
            var culture = CultureInfo.CurrentUICulture;
            try { CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-CN"); form.Show(); Application.DoEvents(); }
            finally { CultureInfo.CurrentUICulture = culture; }
        }
        MethodInfo jump = mainType.GetMethod("JumpItem")!;
        var loading = mainType.GetProperty("IsPageLoading", BindingFlags.Instance | BindingFlags.NonPublic)!;
        bool IsLoading() => (bool)loading.GetValue(form)!;
        void WaitForPage()
        {
            var timeout = Stopwatch.StartNew();
            while(IsLoading() && timeout.Elapsed < TimeSpan.FromSeconds(40))
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(1);
            }
            if(pageFailure != null) throw new InvalidOperationException("Page loading failed.", pageFailure);
            if(IsLoading()) throw new TimeoutException("Page loading did not complete.");
        }
        Control List(string name) => (Control)mainType.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
        jump.Invoke(form, new object[] { 2, 1 });
        if(!IsLoading()) throw new InvalidOperationException("Expected incremental rule loading.");
        var detailed = List("detailedEditList");
        var started = Stopwatch.StartNew();
        while(detailed.Controls.Count == 0 && IsLoading() && started.Elapsed < TimeSpan.FromSeconds(5))
        {
            Application.DoEvents();
            System.Threading.Thread.Sleep(1);
        }
        if(detailed.Controls.Count == 0) throw new InvalidOperationException("No rule rows were loaded.");
        mainType.GetMethod("RefreshApp", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, null);
        jump.Invoke(form, new object[] { 0, 11 });
        var batch = mainType.GetMethod("LoadNextBatch", BindingFlags.Instance | BindingFlags.NonPublic)!;
        // Start real work before refreshing and cancelling. A queued timer alone starts no scan.
        batch.Invoke(form, new object[] { form, EventArgs.Empty });
        if(List("shellNewList").Controls.Count < 3) throw new InvalidOperationException("ShellNew scan did not start.");
        mainType.GetMethod("ReloadCurrentPage", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, null);
        batch.Invoke(form, new object[] { form, EventArgs.Empty });
        if(List("shellNewList").Controls.Count < 3) throw new InvalidOperationException("ShellNew scan did not restart.");
        jump.Invoke(form, new object[] { 2, 0 });
        WaitForPage();
        if(detailed.Controls.Count != 0 || List("shellNewList").Controls.Count != 0 ||
            !List("enhanceMenusList").Enabled || List("enhanceMenusList").Controls.Count < 2)
            throw new InvalidOperationException("A cancelled page retained rows or the destination did not finish.");
        Console.WriteLine("Incremental navigation OK: refresh and rapid page changes discard pending work.");
        int pages = 0;
        foreach(var group in new[] { (0, "GeneralItems"), (1, "TypeItems"), (2, "OtherRuleItems"), (4, "AboutItems") })
        {
            var names = (string?[])mainType.GetField(group.Item2, BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
            for(int i = 0; i < names.Length; i++)
            {
                if(names[i] == null) continue;
                Console.WriteLine($"Loading page {group.Item1}/{i}: {names[i]}");
                var elapsed = measure ? Stopwatch.StartNew() : null;
                if(timingMode == "sidebar" && form.ToolBar.SelectedIndex == group.Item1 && form.SideBar.SelectedIndex != i)
                    form.SideBar.SelectedIndex = i;
                else jump.Invoke(form, new object[] { group.Item1, i });
                double dispatch = elapsed?.Elapsed.TotalMilliseconds ?? 0;
                WaitForPage();
                if(group.Item1 == 2 && i < 2)
                {
                    var list = List(i == 0 ? "enhanceMenusList" : "detailedEditList");
                    if(list.Controls.Count < 2 || !list.Enabled) throw new InvalidOperationException("Rule page is incomplete.");
                }
                if(elapsed != null)
                {
                    double load = elapsed.Elapsed.TotalMilliseconds;
                    Application.DoEvents();
                    Console.WriteLine(FormattableString.Invariant($"Navigation timing {group.Item1}/{i}: {dispatch:F1} ms dispatch, {load:F1} ms load, {elapsed.Elapsed.TotalMilliseconds:F1} ms including paint"));
                }
                if(form.ToolBar.SelectedIndex != group.Item1 || form.SideBar.SelectedIndex != i)
                    throw new InvalidOperationException("Navigation selection did not update.");
                if(measure && group.Item1 == 2 && i < 2)
                    CheckGroupLayout((MyList)List(i == 0 ? "enhanceMenusList" : "detailedEditList"));
                if(measure && group.Item1 == 0 && i == 0)
                {
                    CheckDeferredMenu(List("shellList"), "ShellItem", 9, 8);
                    CheckDeferredMenu(List("shellList"), "ShellExItem", 5, 6);
                }
                if(measure && group.Item1 == 0 && i == 11) CheckDeferredMenu(List("shellNewList"), "ShellNewItem", 11);
                if(measure && group.Item1 == 0 && i == 13) CheckDeferredMenu(List("openWithList"), "OpenWithItem", 5);
                if(group.Item1 == 0 && i == 12) AssertShortcutCount(mainType, form, "sendToList", "SendToItem", 2);
                if(group.Item1 == 0 && i == 15) AssertShortcutCount(mainType, form, "winXList", "WinXItem", 2);
                pages++;
            }
        }
        if(cycles > 0)
            MeasureCycles(cycles, (group, page) => jump.Invoke(form, new object[] { group, page }), WaitForPage, List);

        if(renderDirectory != null)
        {
            Directory.CreateDirectory(renderDirectory);
            form.Text = "ContextMenuX .NET 10 — 测试目录预览";
            form.Show();
            foreach(var page in new[] { (0, 12, "sendto"), (0, 15, "winx"), (4, 0, "settings") })
            {
                jump.Invoke(form, new object[] { page.Item1, page.Item2 });
                WaitForPage();
                Application.DoEvents();
                using var bitmap = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
                string output = Path.Combine(renderDirectory, page.Item3 + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png");
                bitmap.Save(output, ImageFormat.Png);
                Console.WriteLine("Control render (not WGC capture): " + output);
            }
        }
        mainType.GetMethod("RefreshApp", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, null);
        foreach(string path in registryPaths)
            if(registryBefore[path] != RegistrySnapshot(path))
                throw new InvalidOperationException($"Registry changed during navigation: {path}");
        Console.WriteLine($"Registry samples OK: {registryPaths.Length} trees retain Owner, DACL and raw values.");
        if(sendToBefore != Snapshot(sendTo) || winxBefore != Snapshot(winx))
            throw new InvalidOperationException("Loading file pages modified the shortcut fixtures.");
        Console.WriteLine("Shortcut pages OK: 2 SendTo items (including read-only) and 2 WinX items; all files unchanged.");
        Console.WriteLine($"MainForm navigation OK: {pages} pages and refresh; no menu edit or updater invoked.");
        if(preview)
        {
            jump.Invoke(form, new object[] { 0, 15 });
            form.Text = "ContextMenuX .NET 10 — 测试目录预览";
            using var timer = new System.Windows.Forms.Timer { Interval = 120000 };
            timer.Tick += (_, _) => Application.ExitThread();
            timer.Start();
            Console.WriteLine($"Preview HWND: {form.Handle.ToInt64()}; exits in 120 seconds.");
            Application.Run(form);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetGuiResources(IntPtr process, uint flags);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr wParam, IntPtr lParam);

    private static void MeasureCycles(int count, Action<int, int> jump, Action wait, Func<string, Control> list)
    {
        using var process = Process.GetCurrentProcess();
        using var heartbeat = new Timer { Interval = 15 };
        var clock = new Stopwatch();
        double previous = 0, longest = 0;
        void Sample()
        {
            double now = clock.Elapsed.TotalMilliseconds;
            longest = Math.Max(longest, now - previous);
            previous = now;
        }
        heartbeat.Tick += (_, _) => Sample();
        var pages = new[] { (0, 0, "shellList"), (0, 11, "shellNewList"), (0, 13, "openWithList"),
            (2, 0, "enhanceMenusList"), (2, 1, "detailedEditList") };
        var expected = new Dictionary<string, string>();
        for(int cycle = 1; cycle <= count; cycle++)
        {
            foreach(var (group, page, field) in pages)
            {
                longest = previous = 0;
                clock.Restart();
                heartbeat.Start();
                jump(group, page);
                wait();
                Application.DoEvents();
                Sample();
                heartbeat.Stop();
                clock.Stop();
                var rows = list(field);
                if(!rows.Visible || !rows.Enabled || rows.Controls.Count == 0)
                    throw new InvalidOperationException($"Incomplete list: {field}");
                CheckViewport((MyList)rows);
                var captions = rows.Controls.OfType<MyListItem>().Select(row => new { Type = row.GetType().Name, row.Text, row.Visible });
                string digest = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(captions)));
                if(expected.TryGetValue(field, out string? old) && old != digest)
                    throw new InvalidOperationException($"Rows, order or visibility changed for {field}.");
                expected[field] = digest;
                if(cycle == 1) Console.WriteLine($"Rows {field} SHA256 {digest}");
                Console.WriteLine(FormattableString.Invariant($"Cycle {cycle} {field}: {rows.Controls.Count} rows, {clock.Elapsed.TotalMilliseconds:F1} ms total, {longest:F1} ms max timer gap"));
            }
            // Sample the same lightweight page with no previous list attached.
            jump(4, 3);
            wait();
            Application.DoEvents();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Application.DoEvents();
            process.Refresh();
            Console.WriteLine(FormattableString.Invariant($"Cycle {cycle} memory: {GC.GetTotalMemory(false) / 1048576.0:F2} MiB managed, {process.PrivateMemorySize64 / 1048576.0:F2} MiB private"));
            Console.WriteLine($"Cycle {cycle} handles: GDI {GetGuiResources(process.Handle, 0)}, USER {GetGuiResources(process.Handle, 1)}");
        }
    }

    private static void CheckDetailedEdit(Assembly assembly, string profile)
    {
        string path = Path.Combine(profile, $"DetailedEdit-{Guid.NewGuid():N}.ini");
        var config = (IniReader)assembly.GetType("ContextMenuX.Methods.AppConfig", true)!
            .GetField("ConfigReader", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        bool hadShowFilePath = config.GetSectionKeys("General")?.Contains("ShowFilePath", StringComparer.OrdinalIgnoreCase) == true;
        string previousShowFilePath = config.GetValue("General", "ShowFilePath");
        var dictionaries = (List<XmlDocument?>)assembly.GetType("ContextMenuX.Methods.XmlDicHelper", true)!
            .GetField("DetailedEditDic")!.GetValue(null)!;
        XmlDocument? previousDictionary = dictionaries[1];
        var document = new XmlDocument();
        document.LoadXml($$"""
            <Data><Group><IsIniGroup/><FilePath>{{SecurityElement.Escape(path)}}</FilePath>
            <Item><Text Value="Fixture value"/><IsNumberItem/>
            <Rule Section="Fixture" KeyName="Value" Min="4" Max="20" Default="10"/>
            </Item></Group></Data>
            """);

        try
        {
            File.WriteAllText(path, "[Fixture]\r\nValue = 12\r\n", Encoding.ASCII);
            byte[] original = File.ReadAllBytes(path);
            config.AddValue("General", "ShowFilePath", "1");
            dictionaries[1] = document;

            Type formType = assembly.GetType("ContextMenuX.Controls.SubItemsForm", true)!;
            Type listType = assembly.GetType("ContextMenuX.Controls.DetailedEditList", true)!;
            using var form = (Form)Activator.CreateInstance(formType, true)!;
            using var list = (MyList)Activator.CreateInstance(listType, true)!;
            formType.GetMethod("AddList")!.Invoke(form, new object[] { list });
            listType.GetProperty("UseUserDic")!.SetValue(list, true);
            listType.GetMethod("LoadItems")!.Invoke(list, null);

            var row = list.Controls.OfType<MyListItem>().Single(item => item.GetType().Name == "NumberIniRuleItem");
            var editor = row.Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<NumericUpDown>().Single();
            if(editor.Minimum != 4 || editor.Maximum != 20 || editor.Value != 12 || !original.SequenceEqual(File.ReadAllBytes(path)))
                throw new InvalidOperationException("Loading a bounded INI number changed the value, its bounds or the file.");
            editor.Value = 13;
            if(new IniWriter(path).GetValue("Fixture", "Value") != "13")
                throw new InvalidOperationException("Editing the INI number did not write the new value.");

            var statusBar = form.Controls.OfType<MyStatusBar>().Single();
            list.HoveredItem = row;
            if(statusBar.Text != row.Text) throw new InvalidOperationException("The sub-list did not display the hovered row.");
            list.Controls.Remove(row);
            row.Dispose();
            if(list.HoveredItem != null || statusBar.Text != MyStatusBar.DefaultText)
                throw new InvalidOperationException("Removing the hovered row did not clear the sub-list status.");
        }
        finally
        {
            dictionaries[1] = previousDictionary;
            if(hadShowFilePath) config.AddValue("General", "ShowFilePath", previousShowFilePath);
            else config.RemoveKey("General", "ShowFilePath");
            File.Delete(path);
        }
        Console.WriteLine("Detailed edit OK: bounded INI value loads without a write, explicit edits save, and hover removal resets status.");
    }

    private static void CheckControlBoundaries(Assembly assembly)
    {
        string literal = new string('A', 2048);
        if(ResourceString.GetDirectString(literal) != literal) throw new InvalidOperationException("Long literal was truncated.");
        using var form = new Form { ShowInTaskbar = false };
        form.AddEscapeButton();
        using var editor = new TextBox { Multiline = true, WordWrap = false, Size = new Size(120, 50) };
        form.Controls.Add(editor);
        editor.SetAutoShowScroll(ScrollBars.Both);
        editor.Text = string.Join("\r\n", Enumerable.Repeat(new string('x', 100), 12));
        if(editor.ScrollBars != ScrollBars.Both) throw new InvalidOperationException("One overflow axis was dropped.");
        editor.Text = "short";
        if(editor.ScrollBars != ScrollBars.None) throw new InvalidOperationException("Unused scroll bars were retained.");
        var type = assembly.GetType("ContextMenuX.Controls.DictionariesBox", true)!;
        using var tabs = (TabControl)Activator.CreateInstance(type)!;
        form.Controls.Add(tabs);
        _ = tabs.Handle;
        var load = type.GetMethod("LoadText")!;
        load.Invoke(tabs, null);
        load.Invoke(tabs, null);
        Application.DoEvents();
        var page = tabs.TabPages[0].Controls.OfType<RichTextBox>().Single();
        string initial = page.Text;
        load.Invoke(tabs, null);
        Application.DoEvents();
        if(initial.Length == 0 || page.Text != initial) throw new InvalidOperationException("Duplicate or missing dictionary text.");
        form.DialogResult = DialogResult.OK;
        typeof(Form).GetMethod("OnFormClosing", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(form, new object[] { new FormClosingEventArgs(CloseReason.UserClosing, false) });
        if(form.DialogResult != DialogResult.OK) throw new InvalidOperationException("Escape helper replaced a successful result.");
        Console.WriteLine("Control boundaries OK: resource text, scroll bars, dictionary load and form result.");
    }

    private static void CheckGroupLayout(MyList list)
    {
        var group = list.Controls.OfType<MyListItem>().FirstOrDefault(row => row.Visible && row.GetType().Name == "FoldGroupItem");
        if(group == null)
        {
            Console.WriteLine($"SKIP group layout: no visible group in {list.GetType().Name}.");
            return;
        }
        var fold = group.GetType().GetProperty("IsFold")!;
        bool initial = (bool)fold.GetValue(group)!;
        foreach(bool value in new[] { !initial, initial })
        {
            list.SuspendLayout();
            try { fold.SetValue(group, value); }
            finally { list.ResumeLayout(); }
            CheckViewport(list);
        }
        list.Owner.AutoScrollPosition = new Point(0, list.Owner.VerticalScroll.Maximum);
        CheckViewport(list);
        list.Owner.AutoScrollPosition = Point.Empty;
        CheckViewport(list);
        Console.WriteLine($"Group layout OK: {list.GetType().Name} fold, unfold, bottom and top.");
    }

    private static void CheckShellNewOrder(Assembly assembly)
    {
        var method = assembly.GetType("ContextMenuX.Controls.ShellNewList", true)!
            .GetMethod("GetExtensions", BindingFlags.Static | BindingFlags.NonPublic)!;
        int calls = 0;
        string[] Enumerate()
        {
            calls++;
            return new[] { ".b", ".LIBRARY-MS", "Folder", "Other", ".a" };
        }
        IEnumerable<string> Order(string[]? cached) =>
            (IEnumerable<string>)method.Invoke(null, new object?[] { cached, (Func<string[]>)Enumerate })!;
        if(Order(Array.Empty<string>()).Any() || !Order(new[] { ".b", "folder", ".a" }).SequenceEqual(new[] { "Folder", ".b", ".a" })
            || !Order(null).Take(2).SequenceEqual(new[] { ".library-ms", "Folder" }) || calls != 0)
            throw new InvalidOperationException("ShellNew ignored locked membership or delayed its fixed entries.");
        if(!Order(null).Take(4).SequenceEqual(new[] { ".library-ms", "Folder", ".b", ".a" }) || calls != 1)
            throw new InvalidOperationException("ShellNew duplicated fixed entries or reordered extensions.");
        Console.WriteLine("ShellNew order OK: locked, empty, early fixed entries and mixed case.");
    }

    private static void CheckDeferredMenu(Control list, string type, int count, int detailCount = 7)
    {
        var row = list.Controls.OfType<MyListItem>().FirstOrDefault(item => item.Visible && item.GetType().Name == type);
        if(row == null)
        {
            Console.WriteLine($"SKIP deferred menu: no visible {type} on this machine.");
            return;
        }
        var menu = row.ContextMenuStrip!;
        if(menu.Items.Count != 0) throw new InvalidOperationException($"Eager menu on {type}.");
        for(int attempt = 0; attempt < 2; attempt++)
        {
            menu.Show(row, 0, row.Height);
            try
            {
                if(!menu.Visible || menu.Items.Count != count || menu.Items[count - 3] is not ToolStripMenuItem details
                    || details.DropDownItems.Count != detailCount || !details.DropDownItems.OfType<ToolStripMenuItem>()
                        .Any(item => item.GetType().Name == "RegLocationMenuItem" && item.Available))
                    throw new InvalidOperationException($"Incomplete menu on {type}, attempt {attempt + 1}.");
            }
            finally { menu.Close(); }
        }
        Console.WriteLine($"Deferred menu OK: {type} first and repeat opening.");
    }

    private static void CheckViewport(MyList list)
    {
        int seen = 0;
        foreach(MyListItem row in list.Controls)
        {
            if(!row.Visible || row.Bottom + list.Top <= 0 || row.Top + list.Top >= list.Owner.ClientSize.Height) continue;
            seen++;
            foreach(string name in new[] { "Text", "Controls" })
                if(row.Controls[name] is not Control child || !child.Visible || !child.IsHandleCreated)
                    throw new InvalidOperationException($"Missing {name} on visible row {list.GetItemIndex(row)} of {list.GetType().Name}.");
        }
        if(seen == 0) throw new InvalidOperationException("Empty viewport.");
    }

    private static void CheckRapidScroll()
    {
        using var form = new Form { ClientSize = new Size(560, 360), ShowInTaskbar = false };
        using var viewport = new ScrollProbe { Dock = DockStyle.Fill, TabStop = true };
        form.Controls.Add(viewport);
        var list = new MyList(viewport);
        var rows = Enumerable.Range(0, 64).Select(index => new MyListItem { Text = $"Scroll test {index}" }).ToArray();
        if(rows.Any(row => row.Controls["Text"]!.IsHandleCreated))
            throw new InvalidOperationException("A label created a window before its row was displayed.");
        typeof(MyList).GetProperty("DeferOffscreenContent", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(list, true);
        var editor = new NumericUpDown();
        rows[^2].AddCtr(editor);
        var action = new PictureBox { Size = new Size(16, 16) };
        rows[^1].AddCtr(action);
        rows[^1].HasImage = false;
        form.Show();
        list.SuspendLayout();
        list.AddItems(rows);
        list.ResumeLayout();
        if(rows[^1].Controls["Text"]!.IsHandleCreated || action.IsHandleCreated)
            throw new InvalidOperationException("Offscreen row content was created eagerly.");
        if(!editor.CanSelect || !editor.IsHandleCreated)
            throw new InvalidOperationException("Offscreen editor was removed from keyboard navigation.");
        CheckViewport(list);
        form.Update();
        list.Enabled = false;
        list.Enabled = true;
        if(SendMessage(rows[0].Controls["Text"]!.Handle, 0x0084, IntPtr.Zero, IntPtr.Zero) != (IntPtr)(-1))
            throw new InvalidOperationException("A row label intercepted input after incremental loading.");
        viewport.Focus();
        var focused = form.ActiveControl;
        list.HoveredItem = rows[0];
        if(form.ActiveControl != focused) throw new InvalidOperationException("Hover moved keyboard focus during scrolling.");

        int moves = 0, paints = 0;
        list.LocationChanged += (_, _) => moves++;
        foreach(var row in rows) row.Paint += (_, _) => paints++;
        var start = viewport.AutoScrollPosition;
        // Send one burst without pumping messages, as a backlog of native wheel messages can arrive.
        for(int index = 0; index < 48; index++) viewport.Wheel(-60);
        if(viewport.AutoScrollPosition != start) throw new InvalidOperationException("Wheel messages moved the viewport before the batch was applied.");
        WaitForScroll(() => viewport.AutoScrollPosition.Y == -24 * 50.DpiZoom());
        CheckViewport(list);
        if(moves != 1 || paints == 0) throw new InvalidOperationException($"A wheel burst should move once and repaint child rows. Moves: {moves}, paints: {paints}.");

        for(int index = 0; index < 24; index++) viewport.Wheel(120);
        WaitForScroll(() => viewport.AutoScrollPosition.Y == 0);
        if(viewport.AutoScrollPosition.Y != 0 || !list.Controls.Cast<Control>().SequenceEqual(rows))
            throw new InvalidOperationException("Rapid scrolling changed row identity/order or did not return to the top.");
        for(int index = 0; index < 60; index++) viewport.Wheel(120);
        viewport.Wheel(-120);
        WaitForScroll(() => viewport.AutoScrollPosition.Y == -50.DpiZoom());
        viewport.AutoScrollPosition = new Point(0, viewport.VerticalScroll.Maximum);
        CheckViewport(list);
        var panel = action.Parent!;
        int gap = rows[^1].Width - panel.Left - action.Right;
        if(!action.IsHandleCreated || !action.Visible || panel.Bottom >= rows[^1].Height || rows[^1].Controls["Image"]!.Visible
            || gap != SystemInformation.VerticalScrollBarWidth + 20.DpiZoom())
            throw new InvalidOperationException($"Incorrect action position or visibility at the bottom. Gap {gap}, panel {panel.Bounds}, action {action.Bounds}.");
        viewport.AutoScrollPosition = Point.Empty;
        form.ClientSize = new Size(600, 560);
        CheckViewport(list);
        list.SetItemIndex(rows[44], 0);
        CheckViewport(list);
        list.SuspendLayout();
        foreach(var row in rows.Take(40)) row.Visible = false;
        list.ResumeLayout();
        CheckViewport(list);
        bool moved = form.SelectNextControl(viewport, true, true, true, true);
        // A background test window can select its active control without owning keyboard focus.
        bool selected = form.ActiveControl == editor || editor.Contains(form.ActiveControl);
        Console.WriteLine($"Tab probe: moved={moved}, selected={selected}, formFocus={form.ContainsFocus}, editorFocus={editor.ContainsFocus}");
        if(!moved || !selected || (form.ContainsFocus && !editor.ContainsFocus))
            throw new InvalidOperationException("Tab navigation skipped the offscreen editor.");
        if(!form.ContainsFocus) Console.WriteLine("SKIP keyboard focus assertion: background window, logical selection verified.");
        form.Close();
        Console.WriteLine("Viewport OK: deferred content, editor selection, button spacing, resize, reorder and hide.");
        Console.WriteLine("Rapid scroll OK: 48 native wheel messages batched into one move, child paint, reversal at boundary and row order.");
    }

    private static void WaitForScroll(Func<bool> reached)
    {
        var timeout = Stopwatch.StartNew();
        while(!reached() && timeout.Elapsed < TimeSpan.FromSeconds(2))
        {
            Application.DoEvents();
            System.Threading.Thread.Sleep(1);
        }
        if(!reached()) throw new InvalidOperationException("Wheel batch did not reach the expected scroll position.");
    }

    private sealed class ScrollProbe : MyListBox
    {
        internal void Wheel(int delta)
        {
            const int mouseWheel = 0x020A;
            Point point = PointToScreen(new Point(10, 10));
            var message = Message.Create(Handle, mouseWheel, (IntPtr)(delta << 16), (IntPtr)((point.Y << 16) | (point.X & 0xFFFF)));
            WndProc(ref message);
        }
    }

    private static void InvokeStatic(Assembly assembly, string type, string method) =>
        assembly.GetType(type, true)!.GetMethod(method, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.Invoke(null, null);

    private static void AssertSort(MethodInfo method, string[] paths, bool expected)
    {
        if((bool)method.Invoke(null, new object[] { paths })! != expected)
            throw new InvalidOperationException("WinX sorting guard failed.");
    }

    private static string Snapshot(string path) => string.Join("\n", Directory.GetFiles(path, "*", SearchOption.AllDirectories).OrderBy(p => p)
        .Select(p => Path.GetRelativePath(path, p) + ":" + File.GetLastWriteTimeUtc(p).Ticks + ":" + File.GetAttributes(p)
            + ":" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)))));

    private static void CreateShortcut(string path, string target, string description)
    {
        if(File.Exists(path)) File.SetAttributes(path, FileAttributes.Normal);
        using(var link = new ShellLink(path))
        {
            link.TargetPath = target;
            link.Arguments = "--fixture \"中文 空格\"";
            link.WorkingDirectory = Path.GetDirectoryName(path);
            link.Description = description;
            link.IconLocation = new ShellLink.ICONLOCATION { IconPath = target, IconIndex = 0 };
            link.Save();
        }
        using var loaded = new ShellLink(path);
        if(!string.Equals(loaded.TargetPath, target, StringComparison.OrdinalIgnoreCase)
            || loaded.Description != description || loaded.Arguments != "--fixture \"中文 空格\"")
            throw new InvalidOperationException($"ShellLink COM round trip changed properties: target={loaded.TargetPath}; description={loaded.Description}; arguments={loaded.Arguments}");
        loaded.Description = description + " updated";
        loaded.Save();
        using(var edited = new ShellLink(path))
            if(edited.Description != description + " updated")
                throw new InvalidOperationException("Read-mode loading prevented an explicit Save.");
        loaded.Description = description;
        loaded.Save();
    }

    private static void AssertShortcutCount(Type type, Form form, string field, string itemType, int count)
    {
        var list = (Control)type.GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
        if(list.Controls.Cast<Control>().Count(c => c.GetType().Name == itemType) != count)
            throw new InvalidOperationException($"Missing shortcut items: {field}");
    }

    private static string RegistrySnapshot(string path)
    {
        var lines = new List<string>();
        ReadRegistry(path, lines, 0);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", lines))));
    }

    private static void ReadRegistry(string path, List<string> lines, int depth)
    {
        if(depth > 16) throw new InvalidOperationException("Registry sample exceeded the test depth limit.");
        try
        {
            using RegistryKey? key = RegistryEx.GetRegistryKey(path);
            if(key == null) { lines.Add(path + ":missing"); return; }
            lines.Add(path + ":" + key.GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access)
                .GetSecurityDescriptorSddlForm(AccessControlSections.Owner | AccessControlSections.Access));
            foreach(string name in key.GetValueNames().OrderBy(n => n, StringComparer.Ordinal))
                lines.Add(name + ":" + key.GetValueKind(name) + ":"
                    + JsonSerializer.Serialize(key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames)));
            foreach(string name in key.GetSubKeyNames().OrderBy(n => n, StringComparer.Ordinal))
                ReadRegistry(path + "\\" + name, lines, depth + 1);
        }
        catch(Exception exception) when(exception is UnauthorizedAccessException || exception is SecurityException)
        {
            // A denied sample must not be confused with a completely verified subtree.
            throw new InvalidOperationException($"Cannot verify registry sample: {path}", exception);
        }
    }
}
