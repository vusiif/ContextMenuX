using System;
using System.Drawing;
using System.Windows.Forms;

namespace ContextMenuX.Controls
{
    public class PictureButton : PictureBox
    {
        public PictureButton(Image image)
        {
            this.BaseImage = image;
            this.SizeMode = PictureBoxSizeMode.AutoSize;
            this.Cursor = Cursors.Hand;
        }

        private Image baseImage;
        private Image disabledImage;
        public Image BaseImage
        {
            get => baseImage;
            set
            {
                if(ReferenceEquals(baseImage, value)) return;
                Image replacement = value == null ? null : ToolStripRenderer.CreateDisabledImage(value);
                Image previous = disabledImage;
                baseImage = value;
                disabledImage = replacement;
                this.Image = replacement;
                previous?.Dispose();
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e); this.Image = BaseImage;
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            this.Image = disabledImage;
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if(e.Button == MouseButtons.Left) base.OnMouseDown(e);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if(disposing)
            {
                disabledImage?.Dispose();
                disabledImage = null;
            }
        }
    }
}