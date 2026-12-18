using System.Drawing;
using System.Windows.Forms;

namespace ContextMenuX.Methods
{
    public static class TextBoxExtension
    {
        /// <summary>TextBox仿RichTextBox按住Ctrl加鼠标滚轮放缩字体</summary>
        public static void CanResizeFont(this TextBox box)
        {
            Font owned = null;
            box.Disposed += (_, _) => owned?.Dispose();
            box.MouseWheel += (sender, e) =>
            {
                if(Control.ModifierKeys != Keys.Control) return;
                float size = box.Font.Size;
                if(size < 8F && e.Delta < 0) return;
                if(size > 40F && e.Delta > 0) return;
                var next = new Font(box.Font.FontFamily, size + (e.Delta > 0 ? 1F : -1F));
                box.Font = next;
                owned?.Dispose();
                owned = next;
            };
        }

        /// <summary>TextBox在文字未超出边界时隐藏滚动条，超出时显示</summary>
        public static void SetAutoShowScroll(this TextBox box, ScrollBars scrollBars)
        {

            void SetScrollVisible()
            {
                Size szBox = box.ClientSize;
                Size szText = TextRenderer.MeasureText(box.Text, box.Font);
                ScrollBars visible = ScrollBars.None;
                if(szText.Height > szBox.Height) visible |= ScrollBars.Vertical;
                if(szText.Width > szBox.Width) visible |= ScrollBars.Horizontal;
                if(box.ScrollBars != (visible & scrollBars)) box.ScrollBars = visible & scrollBars;
            };
            box.TextChanged += (sender, e) => SetScrollVisible();
            box.FontChanged += (sender, e) => SetScrollVisible();
            box.ClientSizeChanged += (sender, e) => SetScrollVisible();
            SetScrollVisible();
        }

        /// <summary>TextBox只读时可以使用Ctrl+A全选快捷键</summary>
        public static void CanSelectAllWhenReadOnly(this TextBox box)
        {
            box.KeyDown += (sender, e) =>
            {
                if(box.ReadOnly && e.Control && e.KeyCode == Keys.A) box.SelectAll();
            };
        }
    }
}
