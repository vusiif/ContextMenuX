using ContextMenuX.Methods;
using System;
using System.Windows.Forms;

namespace ContextMenuX.Controls.Interfaces
{
    interface ITsiWebSearchItem
    {
        string SearchText { get; }
        WebSearchMenuItem TsiSearch { get; set; }
    }

    sealed class WebSearchMenuItem : ToolStripMenuItem
    {
        public WebSearchMenuItem(ITsiWebSearchItem item) : base(AppString.Menu.WebSearch)
        {
            this.Click += (sender, e) =>
            {
                string url = AppConfig.EngineUrl.Replace("%s", Uri.EscapeDataString(item.SearchText ?? string.Empty));
                ExternalProgram.OpenWebUrl(url);
            };
        }
    }
}
