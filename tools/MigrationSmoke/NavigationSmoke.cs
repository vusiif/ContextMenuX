using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Security;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using Microsoft.Win32;
using ContextMenuX.Controls;
using ContextMenuX.Methods;

internal static class NavigationSmoke
{
    internal static void Run(bool preview = false, string? renderDirectory = null)
    {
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
        InvokeStatic(assembly, "ContextMenuX.Methods.XmlDicHelper", "ReloadDics");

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
        _ = form.Handle;
        MethodInfo jump = mainType.GetMethod("JumpItem")!;
        int pages = 0;
        foreach(var group in new[] { (0, "GeneralItems"), (1, "TypeItems"), (2, "OtherRuleItems"), (4, "AboutItems") })
        {
            var names = (string?[])mainType.GetField(group.Item2, BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
            for(int i = 0; i < names.Length; i++)
            {
                if(names[i] == null) continue;
                Console.WriteLine($"Loading page {group.Item1}/{i}: {names[i]}");
                jump.Invoke(form, new object[] { group.Item1, i });
                if(form.ToolBar.SelectedIndex != group.Item1 || form.SideBar.SelectedIndex != i)
                    throw new InvalidOperationException("Navigation selection did not update.");
                if(group.Item1 == 0 && i == 12) AssertShortcutCount(mainType, form, "sendToList", "SendToItem", 2);
                if(group.Item1 == 0 && i == 15) AssertShortcutCount(mainType, form, "winXList", "WinXItem", 2);
                pages++;
            }
        }
        if(renderDirectory != null)
        {
            Directory.CreateDirectory(renderDirectory);
            form.Text = "ContextMenuX .NET 10 — 测试目录预览";
            form.Show();
            foreach(var page in new[] { (0, 12, "sendto"), (0, 15, "winx"), (4, 0, "settings") })
            {
                jump.Invoke(form, new object[] { page.Item1, page.Item2 });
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
