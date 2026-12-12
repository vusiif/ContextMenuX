using System;
using System.Collections;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Resources;
using System.Runtime.Versioning;
using System.Text;
using System.Windows.Forms;
using ContextMenuX.Controls;
using ContextMenuX.Methods;

[assembly: SupportedOSPlatform("windows")]

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // Exercise the migrated runtime without loading menu pages or the updater.
        try
        {
            Application.SetHighDpiMode(HighDpiMode.SystemAware);
            Application.SetDefaultFont(new Font("Microsoft Sans Serif", 8.25F));
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            if(typeof(HighDpi).Assembly.GetName().Version != new Version(10, 0, 0, 0))
                throw new InvalidOperationException("ContextMenuX version is not 10.0.0.0.");

            string? language = Array.Find(args, value => value.StartsWith("--language=", StringComparison.Ordinal))?.Substring(11);
            if(language != null)
            {
                Environment.SetEnvironmentVariable("APPDATA", Path.Combine(AppContext.BaseDirectory, "language-profile"));
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
                string home = language switch { "ar-DZ" => "الرئيسية", "en-US" => "Home", _ => throw new ArgumentException(language) };
                var appStrings = typeof(HighDpi).Assembly.GetType("ContextMenuX.Methods.AppString", true)!;
                appStrings.GetMethod("LoadStrings")!.Invoke(null, null);
                var toolbar = appStrings.GetNestedType("ToolBar")!;
                if((string?)toolbar.GetProperty("Home")!.GetValue(null) != home)
                    throw new InvalidOperationException("Incorrect language or fallback: " + language);
                Console.WriteLine($"Language OK: {language} loaded through AppConfig and AppString.");
                return 0;
            }

            string encodingProbe = Path.Combine(AppContext.BaseDirectory, "encoding-probe.tmp");
            try
            {
                File.WriteAllBytes(encodingProbe, new byte[] { 0xFF });
                if(EncodingType.GetType(encodingProbe).CodePage != Encoding.GetEncoding(0).CodePage)
                    throw new InvalidOperationException("Legacy ANSI fallback changed.");
                File.WriteAllText(encodingProbe, "中文 / English", new UTF8Encoding(false));
                if(EncodingType.GetType(encodingProbe).CodePage != Encoding.UTF8.CodePage)
                    throw new InvalidOperationException("UTF-8 detection changed.");
                File.WriteAllBytes(encodingProbe, new byte[] { 0xE4, 0xB8 });
                if(EncodingType.GetType(encodingProbe).CodePage != Encoding.GetEncoding(0).CodePage)
                    throw new InvalidOperationException("Truncated UTF-8 was accepted as UTF-8.");
            }
            finally { if(File.Exists(encodingProbe)) File.Delete(encodingProbe); }
            Console.WriteLine("Encoding OK: Windows ANSI fallback and UTF-8 detection.");

            var manager = new ResourceManager("ContextMenuX.Properties.Resources", typeof(HighDpi).Assembly);
            using var resources = manager.GetResourceSet(CultureInfo.InvariantCulture, true, true)
                ?? throw new InvalidOperationException("Embedded resources are missing.");
            int count = 0, images = 0, strings = 0;
            foreach(DictionaryEntry entry in resources)
            {
                object value = manager.GetObject((string)entry.Key, CultureInfo.InvariantCulture)
                    ?? throw new InvalidOperationException($"Null resource: {entry.Key}");
                switch(value)
                {
                    case Image image when image.Width > 0 && image.Height > 0: images++; break;
                    case string text when text.Length > 0: strings++; break;
                    default: throw new InvalidOperationException($"Invalid resource: {entry.Key}");
                }
                count++;
            }
            if(images == 0 || strings == 0)
                throw new InvalidOperationException("One or more resource categories are missing.");
            Console.WriteLine($"Resources OK: {count} ({images} images, {strings} strings).");

            if(HighDpi.DpiScale <= 0 || double.IsNaN(HighDpi.DpiScale))
                throw new InvalidOperationException("Invalid DPI scale.");
            using(var form = new MyMainForm())
            {
                // Creating a real HWND exercises WinForms initialization and native interop.
                _ = form.Handle;
                if(form.ClientSize.Width <= 0 || form.Controls.Count != 4)
                    throw new InvalidOperationException("Base window layout is incomplete.");
            }
            Console.WriteLine($"Base window OK; system DPI scale: {HighDpi.DpiScale}.");

            string directory = Path.GetDirectoryName(typeof(HighDpi).Assembly.Location)!;
            string[] required = { "ContextMenuX.ShellLauncher.exe", "ContextMenuX.ShellLauncher.dll",
                "ContextMenuX.ShellLauncher.runtimeconfig.json", "Config/Languages/zh-CN.ini", "Config/Languages/en-US.ini", "Config/Languages/ar-DZ.ini",
                "Config/Dictionaries/Web/GuidInfosDic.ini", "Config/Dictionaries/Web/DetailedEditDic.xml",
                "Config/Dictionaries/Web/EnhanceMenusDic.xml", "Config/Dictionaries/Web/UwpModeItemsDic.xml", "LICENSE" };
            foreach(string path in required)
                if(!File.Exists(Path.Combine(directory, path)))
                    throw new FileNotFoundException($"Missing output content: {path}");
            Console.WriteLine("Output content OK. No menu scan, registry write, updater or Explorer restart invoked.");
            if(Array.IndexOf(args, "--commands") >= 0)
                CommandSmoke.Run(Array.Find(args, value => value.StartsWith("--render-dir=", StringComparison.Ordinal))?.Substring(13));
            if(Array.IndexOf(args, "--ini") >= 0)
                IniWriteSmoke.Run();
            if(Array.IndexOf(args, "--files") >= 0)
                FileSmoke.Run(Array.Find(args, value => value.StartsWith("--render-dir=", StringComparison.Ordinal))?.Substring(13));
            if(Array.IndexOf(args, "--directories") >= 0 || Array.IndexOf(args, "--config-migration") >= 0)
                ConfigMigrationSmoke.Run();
            if(Array.IndexOf(args, "--directories") >= 0)
                DirectorySmoke.Run(Array.Find(args, value => value.StartsWith("--render-dir=", StringComparison.Ordinal))?.Substring(13));
            if(Array.IndexOf(args, "--history") >= 0)
                HistorySmoke.Run(Array.Find(args, value => value.StartsWith("--render-dir=", StringComparison.Ordinal))?.Substring(13));
            if(Array.IndexOf(args, "--navigation") >= 0)
                NavigationSmoke.Run(Array.IndexOf(args, "--preview") >= 0,
                    Array.Find(args, value => value.StartsWith("--render-dir=", StringComparison.Ordinal))?.Substring(13));
            return 0;
        }
        catch(Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }
}
