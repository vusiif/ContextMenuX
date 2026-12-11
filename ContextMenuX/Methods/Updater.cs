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
                AppConfig.LastCheckUpdateTime = DateTime.Today;
                string directory = AppConfig.LangsDir;
                string url = AppConfig.RequestUseGithub ? AppConfig.GithubLangsRawDir : AppConfig.GiteeLangsRawDir;
                var result = await Task.Run(() => UpdateLanguages(directory, url));
                if(!isManual) return;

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

        private static (List<string> Updated, List<string> Failed) UpdateLanguages(string directory, string url)
        {
            var updated = new List<string>();
            var failed = new List<string>();
            foreach(string path in Directory.EnumerateFiles(directory, "*.ini"))
            {
                string name = Path.GetFileName(path);
                using(var client = new UAWebClient())
                {
                    bool success = client.DownloadLanguage(path, $"{url}/{Uri.EscapeDataString(name)}");
                    (success ? updated : failed).Add(name);
                }
            }
            return (updated, failed);
        }
    }
}
