using ContextMenuX.Methods;
using Microsoft.Win32;
using System.Net;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Security;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

internal static class ShellNewSortingSmoke
{
    private const AccessControlSections AccessSection = AccessControlSections.Access;
    private static readonly SecurityIdentifier Everyone = new(WellKnownSidType.WorldSid, null);
    private static readonly RegistryAccessRule AppRule = new(Everyone,
        RegistryRights.SetValue | RegistryRights.CreateSubKey | RegistryRights.Delete, AccessControlType.Deny);

    internal static void Run(string root, string output, Action<bool, string> check)
    {
        string path = root + @"\ShellNewSorting";
        var operations = new RegistryTreeOperations(Path.Combine(output, "shellnew-sorting-backups"));
        Action<string[]> write = order => operations.SetValue(path, "Classes", order, RegistryValueKind.MultiString);
        string[] first = { ".alpha", ".beta" };
        string[] second = { ".beta", ".alpha" };
        using RegistryKey key = RegistryEx.GetRegistryKey(path, true, true);
        var original = key.GetAccessControl(AccessSection);
        var guests = new SecurityIdentifier(WellKnownSidType.BuiltinGuestsSid, null);
        original.AddAccessRule(new RegistryAccessRule(guests, RegistryRights.QueryValues, AccessControlType.Allow));
        key.SetAccessControl(original);
        string originalSddl = ReadAcl(key);
        key.SetValue("Classes", first, RegistryValueKind.MultiString);

        try
        {
            check(State(path) == "Unlocked", "ShellNew sorting recognizes the initial unlocked cache");
            using(var user = WindowsIdentity.GetCurrent())
            {
                var denied = key.GetAccessControl(AccessSection);
                denied.AddAccessRule(new RegistryAccessRule(user.User!, RegistryRights.SetValue, AccessControlType.Deny));
                key.SetAccessControl(denied);
                try { check(State(path) == "Unavailable", "A per-user deny prevents a misleading unlocked status"); }
                finally
                {
                    var restored = new RegistrySecurity();
                    restored.SetSecurityDescriptorSddlForm(originalSddl, AccessSection);
                    key.SetAccessControl(restored);
                }
            }
            var refused = Capture(() => Save(path, second, true, _ => throw new IOException("refused")));
            check(refused is IOException && State(path) == "Unlocked" && ReadAcl(key) == originalSddl &&
                key.GetValue("ContextMenuX.ShellNewSortLock") == null && ((string[])key.GetValue("Classes")!).SequenceEqual(first),
                "A failed initial lock write preserves the original order and removes the provisional marker");
            Save(path, second, true, write);
            var locked = key.GetAccessControl(AccessSection);
            string lockedSddl = locked.GetSecurityDescriptorSddlForm(AccessSection);
            locked.RemoveAccessRuleSpecific(AppRule);
            check(State(path) == "ManagedLock" && locked.GetSecurityDescriptorSddlForm(AccessSection) == originalSddl,
                "ShellNew sorting lock preserves the original DACL and adds only its owned rule");
            check(((string[])key.GetValue("Classes")!).SequenceEqual(second), "Locking stores the checked sorting order");

            var setOrder = typeof(RegistryTreeOperations).GetMethod("SetShellNewOrder", BindingFlags.Instance | BindingFlags.NonPublic)!;
            void GuardedWrite(string[]? expected, string[] values)
            {
                try { setOrder.Invoke(operations, new object?[] { path, expected, values }); }
                catch(TargetInvocationException error) when(error.InnerException != null)
                {
                    ExceptionDispatchInfo.Capture(error.InnerException).Throw();
                }
            }
            int history = Directory.GetFiles(operations.BackupDirectory, "*.registry.json").Length;
            Exception stale = Capture(() => Save(path, first, false, values => GuardedWrite(first, values)));
            check(stale is IOException && ReadAcl(key) == lockedSddl && ((string[])key.GetValue("Classes")!).SequenceEqual(second)
                && Directory.GetFiles(operations.BackupDirectory, "*.registry.json").Length == history,
                "Stale ShellNew order refuses overwrite and restores the exact lock");
            var merged = (string[])Invoke("ShellNewSorting", "MergeOrder",
                new[] { ".alpha", ".unavailable", ".beta" }, new[] { ".BETA", ".alpha", ".new" })!;
            check(merged.SequenceEqual(new[] { ".BETA", ".unavailable", ".alpha", ".new" }),
                "ShellNew reorder preserves unlisted registrations and appends new entries");
            var injected = new IOException("injected sorting write failure");
            Exception failed = Capture(() => Save(path, first, false, _ => throw injected));
            check(ReferenceEquals(failed, injected) && ReadAcl(key) == lockedSddl &&
                ((string[])key.GetValue("Classes")!).SequenceEqual(second),
                "A failed sorting write restores the exact locked DACL and preserves the prior order");

            Save(path, first, false, values => GuardedWrite(second, values));
            check(ReadAcl(key) == lockedSddl && ((string[])key.GetValue("Classes")!).SequenceEqual(first),
                "A successful reorder restores the exact locked DACL after the guarded write");
            Invoke("ShellNewSorting", "Unlock", path);
            check(State(path) == "Unlocked" && ReadAcl(key) == originalSddl, "Unlock removes only the application rule");

            key.SetValue("Classes", new byte[] { 0, 1, 2 }, RegistryValueKind.Binary);
            Exception changedKind = Capture(() => Save(path, first, true, values => GuardedWrite(null, values)));
            check(changedKind is IOException && key.GetValue("Classes") is byte[] bytes && bytes.SequenceEqual(new byte[] { 0, 1, 2 })
                && key.GetValue("ContextMenuX.ShellNewSortLock") == null && ReadAcl(key) == originalSddl,
                "Unexpected ShellNew cache type is preserved without leaving a provisional lock");
            key.SetValue("Classes", first, RegistryValueKind.MultiString);
            Save(path, first, true, write);
            string changedSddl = "";
            Exception conflict = Capture(() => Save(path, second, false, _ =>
            {
                var changed = key.GetAccessControl(AccessSection);
                changed.AddAccessRule(new RegistryAccessRule(guests, RegistryRights.EnumerateSubKeys, AccessControlType.Allow));
                key.SetAccessControl(changed);
                changedSddl = ReadAcl(key);
            }));
            check(conflict is IOException && ReadAcl(key) == changedSddl && changedSddl != originalSddl,
                "Concurrent DACL changes are reported and never overwritten by restoration");

            // Finish a clean enable/unlock cycle to clear the marker left after the simulated conflict.
            Save(path, first, true, write);
            Invoke("ShellNewSorting", "Unlock", path);
            var legacy = key.GetAccessControl(AccessSection);
            legacy.AddAccessRule(new RegistryAccessRule(Everyone, RegistryRights.Delete | RegistryRights.WriteKey,
                AccessControlType.Deny));
            key.SetAccessControl(legacy);
            string legacySddl = ReadAcl(key);
            Exception legacyUnlock = Capture(() => Invoke("ShellNewSorting", "Unlock", path));
            check(State(path) == "Unavailable" && ReadAcl(key) == legacySddl &&
                (legacyUnlock is IOException || legacyUnlock is UnauthorizedAccessException || legacyUnlock is SecurityException),
                "An unowned legacy deny is preserved and cannot be removed through the sorting UI");
        }
        finally
        {
            var restore = new RegistrySecurity();
            restore.SetSecurityDescriptorSddlForm(originalSddl, AccessSection);
            key.SetAccessControl(restore);
        }

        string missing = path + @"\Missing";
        Exception missingError = Capture(() => Save(missing, first, true, _ => throw new InvalidOperationException("unexpected order write")));
        using(RegistryKey missingKey = RegistryEx.GetRegistryKey(missing))
            check(missingError is IOException && missingKey == null, "Missing cache fails clearly without creating a tree");

        int[]? Move(string?[] rows, int index, bool up) =>
            (int[]?)Invoke("ShellNewSorting", "ReorderRows", rows, index, up);
        string?[] pairs = { null, ".A", ".a", ".b", ".B", null, ".c" };
        check(Move(pairs, 3, true)!.SequenceEqual(new[] { 0, 3, 4, 1, 2, 5, 6 })
            && Move(pairs, 1, false)!.SequenceEqual(Move(pairs, 4, true)!),
            "Sorting moves both registrations as one unit in either direction");
        check(Move(pairs, 2, true) == null && Move(pairs, 4, false) == null && Move(pairs, 6, true) == null,
            "An extension group cannot cross a fixed item or separator");
        check(Capture(() => Move(new[] { ".a", ".b", ".A" }, 1, true)) is IOException,
            "Split duplicate registrations cannot silently change the saved order");
        CheckTemplates(check);
    }

    private static void CheckTemplates(Action<bool, string> check)
    {
        byte[] template = { 3, 4, 5 };
        byte[] gitBlob = Encoding.ASCII.GetBytes("blob 3\0").Concat(template).ToArray();
        string digest = Convert.ToHexString(SHA1.HashData(gitBlob));
        string listing = $$"""[{"name":"New file.txt","type":"file","size":3,"sha":"{{digest}}"}]""";

        int requests = 0;
        byte[]? result = Download(request =>
        {
            requests++;
            return request.RequestUri!.AbsolutePath == "/list"
                ? Listed(listing)
                : new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = request.RequestUri.AbsolutePath == "/raw/New%20file.txt"
                        ? new ByteArrayContent(template) : throw new InvalidOperationException("Template path was not escaped"),
                };
        });
        check(requests == 2 && result != null && result.SequenceEqual(template),
            "A catalog match downloads the escaped, length-checked Git blob");

        requests = 0;
        result = Download(_ => { requests++; return Listed("[]"); });
        check(result == null && requests == 1, "A valid catalog with no matching file explicitly yields no template");
        check(Capture(() => Download(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable))) is HttpRequestException,
            "A provider outage is distinct from a successful catalog with no matching template");
        check(Capture(() => Download(_ => Listed("{}"))) is InvalidDataException,
            "An unexpected catalog does not silently produce an empty file");
        check(Capture(() => Download(request => request.RequestUri!.AbsolutePath == "/list"
            ? Listed("""[{"name":"New file.txt","type":"file","size":3}]""")
            : throw new InvalidOperationException("Template download started without a blob ID"))) is InvalidDataException,
            "Online templates require a catalog blob ID before download");
        check(Capture(() => Download(request => request.RequestUri!.AbsolutePath == "/list" ? Listed(listing)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[4]) })) is IOException,
            "Template download enforces the listed length before saving");
        check(Capture(() => Download(request => request.RequestUri!.AbsolutePath == "/list" ? Listed(listing)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[3]) })) is IOException,
            "A different blob with the same length is rejected");
    }

    private static HttpResponseMessage Listed(string listing) =>
        new(HttpStatusCode.OK) { Content = new StringContent(listing) };

    private static byte[]? Download(Func<HttpRequestMessage, HttpResponseMessage> answer)
    {
        using var client = new HttpClient(new StubHandler(answer));
        var task = (Task<byte[]?>)Invoke("ShellNewTemplates", "DownloadAsync", client,
            "https://example.invalid/list", "https://example.invalid/raw", ".txt", CancellationToken.None)!;
        return task.GetAwaiter().GetResult();
    }

    private static string ReadAcl(RegistryKey key) =>
        key.GetAccessControl(AccessSection).GetSecurityDescriptorSddlForm(AccessSection);

    private static string State(string path) => Invoke("ShellNewSorting", "ReadState", path)!.ToString()!;

    private static void Save(string path, string[] order, bool enable, Action<string[]> write) =>
        Invoke("ShellNewSorting", "Save", path, order, enable, write);

    private static object? Invoke(string type, string method, params object?[] arguments)
    {
        Type implementation = typeof(RegistryTreeOperations).Assembly.GetType("ContextMenuX.Methods." + type, true)!;
        MethodInfo entry = implementation.GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
            .Single(candidate => candidate.Name == method && candidate.GetParameters().Length == arguments.Length);
        try { return entry.Invoke(null, arguments); }
        catch(TargetInvocationException error) when(error.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }

    private static Exception Capture(Action action)
    {
        try { action(); }
        catch(Exception error) { return error; }
        throw new InvalidOperationException("Expected fixture operation to fail.");
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request));
    }
}
