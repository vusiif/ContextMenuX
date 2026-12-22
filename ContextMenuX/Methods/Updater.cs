using ContextMenuX.Controls;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ContextMenuX.Methods
{
    static class Updater
    {
        private static readonly SemaphoreSlim UpdateLock = new SemaphoreSlim(1);

        public static void PeriodicUpdate()
        {
            int days = AppConfig.UpdateFrequency;
            if(days != -1 && AppConfig.LastCheckUpdateTime.AddDays(days) <= DateTime.Today)
                _ = UpdateAsync(false);
        }

        public static async Task UpdateAsync(bool isManual)
        {
            await UpdateLock.WaitAsync();
            try
            {
                string directory = AppConfig.LangsDir;
                var result = await UpdateLanguagesAsync(directory, AppConfig.RequestUseGithub);
                // Reading the catalog completes the check. One failing file must not repeat every download at each start.
                if(result.CatalogRead) AppConfig.LastCheckUpdateTime = DateTime.Today;
                if(!isManual) return;

                if(result.Updated.Count == 0 && result.Failed.Count == 0 && result.Skipped.Count == 0)
                    AppMessageBox.Show("没有已安装的语言文件，请先在语言页下载语言包。");
                if(result.Failed.Count > 0)
                    AppMessageBox.Show(AppString.Message.WebDataReadFailed + "\r\n\r\n" + string.Join("\r\n", result.Failed));
                if(result.Skipped.Count > 0)
                    AppMessageBox.Show("更新源没有提供以下语言文件，已跳过并保留本地内容：\r\n\r\n" + string.Join("\r\n", result.Skipped),
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                if(result.Updated.Count > 0)
                    AppMessageBox.Show(AppString.Message.DicUpdateSucceeded + "\r\n\r\n" + string.Join("\r\n", result.Updated)
                        + "\r\n\r\n内容有变化的文件已先备份，可从文件操作历史恢复。", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch(Exception exception)
            {
                Trace.WriteLine(exception);
                if(isManual) AppMessageBox.Show(AppString.Message.WebDataReadFailed);
            }
            finally { UpdateLock.Release(); }
        }

        private static async Task<(List<string> Updated, List<string> Failed, List<string> Skipped, bool CatalogRead)> UpdateLanguagesAsync(
            string directory, bool useGithub, HttpClient client = null)
        {
            var updated = new List<string>();
            var failed = new List<string>();
            var skipped = new List<string>();
            string url = useGithub ? AppConfig.GithubLangsRawDir : AppConfig.GiteeLangsRawDir;
            string api = useGithub ? AppConfig.GithubLangsApi : AppConfig.GiteeLangsApi;
            FileOperations.CheckSafePath(directory);
            string[] paths = Directory.GetFiles(directory, "*.ini");
            if(paths.Length == 0) return (updated, failed, skipped, false);
            var sources = await UAWebClient.GetLanguageSourcesAsync(api, client).ConfigureAwait(false);
            foreach(string path in paths)
            {
                string name = Path.GetFileName(path);
                if(!sources.TryGetValue(Path.GetFileNameWithoutExtension(name), out var source))
                {
                    // An unavailable catalog is a failure; a custom language file simply has no upstream copy.
                    (sources.Count == 0 ? failed : skipped).Add(name);
                    continue;
                }
                bool success = await UAWebClient.DownloadLanguageAsync(path, api, url, source, client).ConfigureAwait(false);
                (success ? updated : failed).Add(name);
            }
            return (updated, failed, skipped, sources.Count > 0);
        }
    }
}
