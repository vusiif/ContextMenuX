using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ContextMenuX.Methods;

internal static class LanguageDownloadSmoke
{
    internal static void Run(string scratch, Action<bool, string> check)
    {
        string folder = Path.Combine(scratch, "language-download");
        Directory.CreateDirectory(folder);
        FieldInfo backupDir = typeof(IniWriter).Assembly.GetType("ContextMenuX.Methods.AppConfig", true)!.GetField("BackupDir")!;
        object? previousBackup = backupDir.GetValue(null);
        string backups = Path.Combine(scratch, "language-backups");
        backupDir.SetValue(null, backups);
        try
        {
            TestDownloads(scratch, folder, check);
            TestPeriodicUpdate(folder, Path.Combine(backups, "FileOperations"), check);
            TestTranslation(folder, Path.Combine(backups, "FileOperations"), check);
        }
        finally
        {
            backupDir.SetValue(null, previousBackup);
            if(Directory.Exists(backups)) Directory.Delete(backups, true);
            Directory.Delete(folder, true);
        }
    }

    private static string[] Backups(string directory, string operation) => !Directory.Exists(directory) ? Array.Empty<string>()
        : Directory.GetFiles(directory, "*.files.json").Where(file => FileOperations.Inspect(file).Operation == operation).ToArray();

    private static void TestPeriodicUpdate(string folder, string backups, Action<bool, string> check)
    {
        foreach(string file in Directory.GetFiles(folder)) File.Delete(file);
        string english = Path.Combine(folder, "en-US.ini"), custom = Path.Combine(folder, "my-own.ini");
        const string edited = "[General]\nLanguage=Edited locally", own = "[General]\nLanguage=Mine";
        File.WriteAllText(english, edited);
        File.WriteAllText(custom, own);
        byte[] bytes = Encoding.UTF8.GetBytes("[General]\nLanguage=English");
        MethodInfo update = typeof(IniWriter).Assembly.GetType("ContextMenuX.Methods.Updater", true)!
            .GetMethod("UpdateLanguagesAsync", BindingFlags.Static | BindingFlags.NonPublic)!;
        (List<string> Updated, List<string> Failed, List<string> Skipped, bool CatalogRead) Update(byte[] body)
        {
            using var client = new HttpClient(new ResponseHandler(uri => uri.AbsolutePath.Contains("/contents/")
                ? JsonResponse(new[] { new { name = "en-US.ini", type = "file", size = bytes.Length, sha = Id(bytes) } }) : Body(body)));
            return ((Task<(List<string>, List<string>, List<string>, bool)>)update.Invoke(null, new object[] { folder, true, client })!)
                .GetAwaiter().GetResult();
        }

        int before = Backups(backups, "Language.Update").Length;
        var result = Update(bytes);
        string[] saved = Backups(backups, "Language.Update");
        check(result.Updated.SequenceEqual(new[] { "en-US.ini" }) && result.Failed.Count == 0 && result.CatalogRead
            && result.Skipped.SequenceEqual(new[] { "my-own.ini" }) && File.ReadAllText(custom) == own,
            "A language file without an upstream copy is skipped and does not fail the check");
        check(saved.Length == before + 1 && new IniWriter(english).GetValue("General", "Language") == "English",
            "Replacing an installed language creates one file snapshot");
        DateTime modified = File.GetLastWriteTimeUtc(english);
        Update(bytes);
        check(Backups(backups, "Language.Update").Length == saved.Length && File.GetLastWriteTimeUtc(english) == modified,
            "An unchanged language is neither rewritten nor snapshotted");
        string latest = saved.OrderBy(file => file, StringComparer.Ordinal).Last();
        new FileOperations(backups).Restore(latest);
        check(File.ReadAllText(english) == edited, "File history restores the locally edited translation");
        result = Update(bytes[..^1]);
        check(result.CatalogRead && result.Failed.SequenceEqual(new[] { "en-US.ini" }) && File.ReadAllText(english) == edited,
            "A failing download still completes the check and keeps the local file");
    }

    private static void TestTranslation(string folder, string backups, Action<bool, string> check)
    {
        Type type = typeof(IniWriter).Assembly.GetType("ContextMenuX.Methods.TranslationDraft", true)!;
        object draft = Activator.CreateInstance(type, new IniReader(new StringBuilder(
            "[General]\nLanguage=默认\n[Menu]\nEdit=编辑\nSave=保存\nTip=提示")))!;
        object? Call(string method, params object[] args) => type.GetMethod(method)!.Invoke(draft, args);
        IniReader Source(string text) => new(new StringBuilder(text));
        string target = Path.Combine(folder, "translated.ini");
        const string existing = "[General]\nLanguage=en-US English\n[Menu]\nEdit=Edit\nSave=Save\nTip=First\\r\\nSecond";
        File.WriteAllText(target, existing);

        Call("SetText", "Menu", "Edit", "Typed first");
        Call("LoadReference", new IniReader(target));
        Call("Save", target);
        var saved = new IniReader(target);
        check(saved.GetValue("Menu", "Save") == "Save" && saved.GetValue("Menu", "Tip") == "First\\r\\nSecond"
            && saved.GetValue("General", "Language") == "en-US English",
            "Saving a loaded translation keeps entries that were never viewed");
        check(saved.GetValue("Menu", "Edit") == "Typed first" && (string?)Call("GetReference", "Menu", "Edit") == "Edit",
            "Loading a translation does not replace text already entered");
        string backup = Backups(backups, "Language.Translate").Single();
        new FileOperations(backups).Restore(backup);
        check(File.ReadAllText(target) == existing, "An overwritten translation can be restored from file history");
        Call("SetText", "Menu", "Save", "");
        Call("LoadReference", Source("[Menu]\nSave=Other\nTip=Other tip"));
        check((string?)Call("GetText", "Menu", "Save") == "" && (string?)Call("GetText", "Menu", "Tip") == "Other tip",
            "Switching files keeps cleared entries and refreshes untouched ones");
        check(!Directory.EnumerateFiles(folder, "*.tmp").Any(), "Translation saves clean up temporary files");
    }

    private static void TestDownloads(string scratch, string folder, Action<bool, string> check)
    {
        string target = Path.Combine(folder, "en-US.ini");
        const string previous = "[General]\nLanguage=Previous";
        File.WriteAllText(target, previous);
        const string catalogUrl = "https://example.invalid/catalog", rawDirectory = "https://example.invalid/raw";
        var assembly = typeof(IniWriter).Assembly;
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        Type web = assembly.GetType("ContextMenuX.Controls.UAWebClient", true)!;
        MethodInfo catalog = web.GetMethod("GetLanguageSourcesAsync", flags)!;
        MethodInfo download = web.GetMethod("DownloadLanguageAsync", flags)!;
        MethodInfo update = assembly.GetType("ContextMenuX.Methods.Updater", true)!.GetMethod("UpdateLanguagesAsync", flags)!;
        const string name = "en-US.ini";
        byte[] bytes = Encoding.UTF8.GetBytes("[General]\nLanguage=English");
        string id = Id(bytes);
        object Entry(string file, byte[] data, bool includeSize = true, string? digest = null, string type = "file") =>
            new { name = file, type, size = includeSize ? (int?)data.Length : null, sha = digest ?? Id(data) };
        IDictionary Sources(HttpClient client)
        {
            var task = (Task)catalog.Invoke(null, new object[] { catalogUrl, client })!;
            task.GetAwaiter().GetResult();
            return (IDictionary)task.GetType().GetProperty("Result")!.GetValue(task)!;
        }
        IDictionary Parse(params object[] entries)
        {
            using var client = new HttpClient(new ResponseHandler(_ => JsonResponse(entries)));
            return Sources(client);
        }
        string SourceName(IDictionary sources, string language) =>
            (string)sources[language]!.GetType().GetProperty("Name")!.GetValue(sources[language])!;
        bool Download(object entry, Func<string, HttpResponseMessage> response, string? path = null)
        {
            using var client = new HttpClient(new ResponseHandler(request => request.AbsolutePath == "/catalog"
                ? JsonResponse(new[] { entry }) : response(request.AbsolutePath)));
            object source = Sources(client)["en-US"] ?? throw new InvalidOperationException("Expected an English fixture source.");
            return ((Task<bool>)download.Invoke(null, new object[] { path ?? target, catalogUrl, rawDirectory, source, client })!).GetAwaiter().GetResult();
        }

        object arabic = Entry("ar-DZ عربية", bytes), canonical = Entry("ar-DZ.ini", bytes);
        var sources = Parse(arabic, Entry(name, bytes), Entry("en-US English", bytes),
            Entry("../fake.ini", bytes), Entry("fake.ini", bytes, type: "dir"), Entry("fr-FR.ini", bytes, digest: ""));
        check(sources.Count == 2 && SourceName(sources, "ar-DZ") == "ar-DZ عربية" && SourceName(sources, "en-US") == name,
            "Language catalog keeps only supported names with valid digest metadata");
        check(SourceName(Parse(arabic, canonical), "ar-DZ") == "ar-DZ.ini"
            && SourceName(Parse(canonical, arabic), "ar-DZ") == "ar-DZ.ini", "Canonical Arabic name takes precedence in either order");
        check(Parse(Entry(name, bytes), Entry("EN-us.INI", bytes), Entry(name, bytes)).Count == 0,
            "Duplicate language names stay excluded");

        foreach(bool github in new[] { true, false })
        {
            int rawRequests = 0;
            using var client = new HttpClient(new ResponseHandler(uri =>
            {
                if(uri.AbsolutePath.Contains("/contents/")) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                rawRequests++;
                return Body(bytes);
            }));
            var task = (Task<(List<string> Updated, List<string> Failed, List<string> Skipped, bool CatalogRead)>)update.Invoke(null, new object[] { folder, github, client })!;
            var result = task.GetAwaiter().GetResult();
            check(result.Updated.Count == 0 && result.Failed.SequenceEqual(new[] { name }) && !result.CatalogRead && rawRequests == 0
                && File.ReadAllText(target) == previous, "Catalog outage leaves installed languages untouched for either provider");
        }
        check(!Download(Entry(name, bytes), _ => Body(bytes[..^1])) && File.ReadAllText(target) == previous,
            "Length mismatch leaves the installed language untouched");
        byte[] changed = (byte[])bytes.Clone();
        changed[^1] ^= 1;
        check(!Download(Entry(name, bytes), _ => Body(changed)) && File.ReadAllText(target) == previous,
            "Digest mismatch leaves the installed language untouched");
        byte[] html = Encoding.UTF8.GetBytes("<html>Error</html>");
        check(!Download(Entry(name, html), _ => Body(html)) && File.ReadAllText(target) == previous,
            "Matching metadata does not bypass translation format checks");
        check(!Download(Entry(name, bytes, includeSize: false), path => path == "/catalog/en-US.ini"
            ? JsonResponse(Entry(name, changed)) : throw new InvalidOperationException("Raw download without verified metadata")),
            "A changed file detail cannot authorize a raw download");
        check(Download(Entry(name, bytes, includeSize: false), path => path == "/catalog/en-US.ini"
            ? JsonResponse(Entry(name, bytes)) : Body(bytes)) && new IniWriter(target).GetValue("General", "Language") == "English",
            "A missing size can be completed by matching file metadata");
        byte[] unicode = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("[General]\nLanguage=Русский")).ToArray();
        check(Download(Entry(name, unicode), _ => Body(unicode))
            && !Download(Entry(name, unicode[..^1]), _ => Body(unicode[..^1]))
            && new IniWriter(target).GetValue("General", "Language") == "Русский",
            "Verified UTF-16 loads and malformed UTF-16 preserves the existing language");
        check(!Download(Entry(name, bytes), _ => { File.WriteAllText(target, previous); return Body(bytes); })
            && File.ReadAllText(target) == previous, "A local edit during download wins over the downloaded copy");

        string link = Path.Combine(scratch, "language-link");
        bool linked = false;
        try
        {
            try { Directory.CreateSymbolicLink(link, folder); linked = true; }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException)
            { Console.WriteLine("SKIP language directory link: " + error.Message); }
            if(linked)
                check(!Download(Entry(name, bytes), _ => throw new InvalidOperationException("Download reached a linked destination"),
                    Path.Combine(link, name)), "Language download refuses a linked parent before fetching file bytes");
        }
        finally { if(linked) Directory.Delete(link); }
        check(!Directory.EnumerateFiles(folder, "*.tmp").Any(), "Language updates clean up owned temporary files");
        Console.WriteLine("Language downloads OK: catalog, detail, size, Git blob ID, formats and local conflicts.");
    }

    private static string Id(byte[] content) => Convert.ToHexString(SHA1.HashData(
        Encoding.ASCII.GetBytes(FormattableString.Invariant($"blob {content.Length}\0")).Concat(content).ToArray()));

    private static HttpResponseMessage JsonResponse(object json) => Body(JsonSerializer.SerializeToUtf8Bytes(json));
    private static HttpResponseMessage Body(byte[] bytes) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };

    private sealed class ResponseHandler(Func<Uri, HttpResponseMessage> response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(response(request.RequestUri!));
    }
}
