using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ContextMenuX.Methods
{
    internal static class ShellNewTemplates
    {
        private const int MaxListBytes = 2 * 1024 * 1024;
        private const int MaxTemplateBytes = 16 * 1024 * 1024;
        private static readonly HttpClient Client = CreateClient();

        internal static async Task<byte[]> DownloadAsync(string extension, bool useGithub)
        {
            string listUrl = useGithub ? AppConfig.GithubShellNewApi : AppConfig.GiteeShellNewApi;
            string rawDirectory = useGithub ? AppConfig.GithubShellNewRawDir : AppConfig.GiteeShellNewRawDir;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            return await DownloadAsync(Client, listUrl, rawDirectory, extension, timeout.Token).ConfigureAwait(false);
        }

        internal static async Task<byte[]> DownloadAsync(HttpClient client, string listUrl, string rawDirectory, string extension,
            CancellationToken cancellationToken)
        {
            byte[] listing = await ReadBoundedAsync(client, listUrl, MaxListBytes, cancellationToken).ConfigureAwait(false);
            Template template = FindTemplate(listing, extension);
            if(template == null) return null;

            string url = rawDirectory.TrimEnd('/') + "/" + Uri.EscapeDataString(template.Name);
            byte[] content = await ReadBoundedAsync(client, url, template.Size, cancellationToken).ConfigureAwait(false);
            if(content.Length != template.Size || !RepositoryBlob.Matches(content, template.Sha))
                throw new IOException("在线模板与目录记录不一致，请重试。");
            return content;
        }

        private static Template FindTemplate(byte[] listing, string extension)
        {
            using var document = JsonDocument.Parse(listing);
            if(document.RootElement.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("在线模板目录格式无效。");

            Template match = null;
            foreach(JsonElement entry in document.RootElement.EnumerateArray())
            {
                if(entry.ValueKind != JsonValueKind.Object ||
                    !entry.TryGetProperty("name", out JsonElement nameValue) || nameValue.ValueKind != JsonValueKind.String ||
                    !entry.TryGetProperty("type", out JsonElement typeValue) || typeValue.ValueKind != JsonValueKind.String)
                    throw new InvalidDataException("在线模板目录包含无效记录。");

                string name = nameValue.GetString();
                if(string.IsNullOrEmpty(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    name.EndsWith('.') || name.EndsWith(' '))
                    throw new InvalidDataException("在线模板目录包含无效文件名。");
                if(!string.Equals(Path.GetExtension(name), extension, StringComparison.OrdinalIgnoreCase)) continue;
                if(typeValue.GetString() == "dir") continue;
                if(typeValue.GetString() != "file" || match != null)
                    throw new InvalidDataException("在线模板目录中存在不明确的文件记录。");
                if(!entry.TryGetProperty("size", out JsonElement sizeValue) || sizeValue.ValueKind != JsonValueKind.Number ||
                    !sizeValue.TryGetInt32(out int size) || size < 0 || size > MaxTemplateBytes)
                    throw new InvalidDataException("在线模板目录中的文件大小无效或超过上限。");

                if(!entry.TryGetProperty("sha", out JsonElement shaValue) || shaValue.ValueKind != JsonValueKind.String
                    || !RepositoryBlob.IsValidId(shaValue.GetString()))
                    throw new InvalidDataException("在线模板目录缺少有效的 Git 文件摘要。");
                string sha = shaValue.GetString();
                match = new Template(name, size, sha);
            }
            return match;
        }

        private static async Task<byte[]> ReadBoundedAsync(HttpClient client, string url, int limit, CancellationToken cancellationToken)
        {
            using HttpResponseMessage response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            if(response.Content.Headers.ContentLength > limit)
                throw new IOException("在线模板响应超过允许大小。");

            using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var result = new MemoryStream();
            var buffer = new byte[8192];
            int read;
            while((read = await stream.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false)) > 0)
            {
                if(result.Length + read > limit) throw new IOException("在线模板响应超过允许大小。");
                result.Write(buffer, 0, read);
            }
            return result.ToArray();
        }

        private static HttpClient CreateClient()
        {
            var client = new HttpClient();
            client.DefaultRequestHeaders.UserAgent.ParseAdd("ContextMenuX");
            return client;
        }

        private sealed record Template(string Name, int Size, string Sha);
    }
}
