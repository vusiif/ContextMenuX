using ContextMenuX.Controls;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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
                if(result.Updated.Count > 0 && result.Failed.Count == 0)
                    AppConfig.LastCheckUpdateTime = DateTime.Today;
                if(!isManual) return;

                if(result.Updated.Count == 0 && result.Failed.Count == 0)
                    AppMessageBox.Show("没有已安装的语言文件，请先在语言页下载语言包。");
                if(result.Failed.Count > 0)
                    AppMessageBox.Show(AppString.Message.WebDataReadFailed + "\r\n\r\n" + string.Join("\r\n", result.Failed));
                if(result.Updated.Count > 0)
                    AppMessageBox.Show(AppString.Message.DicUpdateSucceeded + "\r\n\r\n" + string.Join("\r\n", result.Updated),
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch(Exception exception)
            {
                Trace.WriteLine(exception);
                if(isManual) AppMessageBox.Show(AppString.Message.WebDataReadFailed);
            }
            finally { UpdateLock.Release(); }
        }

        private static async Task<(List<string> Updated, List<string> Failed)> UpdateLanguagesAsync(string directory, bool useGithub)
        {
            var updated = new List<string>();
            var failed = new List<string>();
            string url = useGithub ? AppConfig.GithubLangsRawDir : AppConfig.GiteeLangsRawDir;
            string api = useGithub ? AppConfig.GithubLangsApi : AppConfig.GiteeLangsApi;
            string[] paths = Directory.GetFiles(directory, "*.ini");
            if(paths.Length == 0) return (updated, failed);
            var sources = UAWebClient.LanguageSources(await UAWebClient.GetWebJsonToXmlAsync(api).ConfigureAwait(false));
            foreach(string path in paths)
            {
                string name = Path.GetFileName(path);
                // Retain direct downloads when the catalog API is unavailable but the raw host works.
                string source = name;
                if(sources.Count != 0 && !sources.TryGetValue(Path.GetFileNameWithoutExtension(name), out source))
                {
                    failed.Add(name);
                    continue;
                }
                bool success = await UAWebClient.DownloadLanguageAsync(path, $"{url}/{Uri.EscapeDataString(source)}").ConfigureAwait(false);
                (success ? updated : failed).Add(name);
            }
            return (updated, failed);
        }
    }
}
