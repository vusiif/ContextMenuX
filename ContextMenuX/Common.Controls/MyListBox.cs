using ContextMenuX.Methods;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ContextMenuX.Controls
{
    public class MyListBox : Panel
    {
        private const int WheelDelta = 120;
        private const uint RedrawInvalidate = 0x0001;
        private const uint RedrawErase = 0x0004;
        private const uint RedrawAllChildren = 0x0080;
        private const uint RedrawUpdateNow = 0x0100;
        private readonly Timer wheelTimer = new Timer { Interval = 16 };
        private double pendingWheelPixels;

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool RedrawWindow(IntPtr window, IntPtr rectangle, IntPtr region, uint flags);

        public MyListBox()
        {
            this.AutoScroll = true;
            this.BackColor = Color.FromArgb(250, 250, 250);
            wheelTimer.Tick += ApplyWheelScroll;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if(!VerticalScroll.Visible || e.Delta == 0)
            {
                base.OnMouseWheel(e);
                return;
            }
            if(e is HandledMouseEventArgs handled) handled.Handled = true;
            int current = -AutoScrollPosition.Y;
            int maximum = Math.Max(0, VerticalScroll.Maximum - VerticalScroll.LargeChange + 1);
            double target = current + pendingWheelPixels - (double)e.Delta * 50.DpiZoom() / WheelDelta;
            pendingWheelPixels = Math.Clamp(target, 0, maximum) - current;
            wheelTimer.Start();
        }

        private void ApplyWheelScroll(object sender, EventArgs e)
        {
            double pixels = pendingWheelPixels;
            CancelPendingWheel();
            if(!IsHandleCreated || !Visible || !VerticalScroll.Visible) return;

            Point previous = AutoScrollPosition;
            int maximum = Math.Max(0, VerticalScroll.Maximum - VerticalScroll.LargeChange + 1);
            int target = (int)Math.Clamp(Math.Round(-previous.Y + pixels), 0, maximum);
            if(target == -previous.Y) return;
            AutoScrollPosition = new Point(-previous.X, target);

            // Finish painting the child windows before applying another batch of wheel input.
            if(!RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero, RedrawInvalidate | RedrawErase | RedrawAllChildren | RedrawUpdateNow))
                Invalidate(true);
        }

        internal void CancelPendingWheel()
        {
            wheelTimer.Stop();
            pendingWheelPixels = 0;
        }

        protected override void OnScroll(ScrollEventArgs e)
        {
            base.OnScroll(e);
            if(e.ScrollOrientation == ScrollOrientation.VerticalScroll && e.OldValue != e.NewValue)
            {
                CancelPendingWheel();
                Invalidate(true);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing) wheelTimer.Dispose();
            base.Dispose(disposing);
        }
    }

    public class MyList : FlowLayoutPanel
    {
        public MyListBox Owner
        {
            get => (MyListBox)this.Parent;
            set => this.Parent = value;
        }

        public MyList(MyListBox owner) : this()
        {
            this.Owner = owner;
        }

        public MyList()
        {
            this.AutoSize = true;
            this.FlowDirection = FlowDirection.TopDown;
            this.WrapContents = false;
            this.Dock = DockStyle.Top;
            this.DoubleBuffered = true;
            this.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        }

        private MyListItem hoveredItem;
        public MyListItem HoveredItem
        {
            get => hoveredItem;
            set
            {
                if(hoveredItem == value) return;
                if(hoveredItem != null)
                {
                    hoveredItem.ForeColor = Color.FromArgb(90, 90, 90);
                    //hoveredItem.BackColor = Color.FromArgb(250, 250, 250);
                    //hoveredItem.Font = new Font(hoveredItem.Font, FontStyle.Regular);
                }
                hoveredItem = value;
                if(hoveredItem != null)
                {
                    value.ForeColor = Color.FromArgb(0, 138, 217);
                    //value.BackColor = Color.FromArgb(200, 230, 250);
                    //value.Font = new Font(hoveredItem.Font, FontStyle.Bold);
                }
                HoveredItemChanged?.Invoke(this, null);
            }
        }

        public event EventHandler HoveredItemChanged;

        private MyListBox resizeOwner;
        internal bool DeferOffscreenContent { get; set; }
        private bool hasDeferredRows;
        private bool revealingRows;

        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
            // Scrolling the outer panel moves this docked list without changing its layout.
            RevealRows();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            RevealRows();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            RevealRows();
        }

        private void RevealRows()
        {
            if(!hasDeferredRows || revealingRows || resizeOwner == null || !Visible || Disposing) return;
            revealingRows = true;
            try
            {
                int top = -Top;
                int bottom = top + resizeOwner.ClientSize.Height;
                hasDeferredRows = false;
                foreach(MyListItem row in Controls)
                {
                    if(!row.ContentDeferred) continue;
                    // Keep one extra row ready on either side for wheel scrolling.
                    if(row.Visible && row.Bottom + row.Height > top && row.Top - row.Height < bottom)
                        row.SetContentDeferred(false);
                    else hasDeferredRows = true;
                }
            }
            finally { revealingRows = false; }
        }

        protected override void OnParentChanged(EventArgs e)
        {
            if(resizeOwner != null) resizeOwner.Resize -= ResizeRows;
            resizeOwner = Parent as MyListBox;
            if(resizeOwner != null) resizeOwner.Resize += ResizeRows;
            base.OnParentChanged(e);
            ResizeRows(null, EventArgs.Empty);
        }

        private void ResizeRows(object sender, EventArgs e)
        {
            if(resizeOwner == null || Controls.Count == 0) return;
            SuspendLayout();
            try
            {
                foreach(Control row in Controls) SetRowWidth(row);
            }
            finally { ResumeLayout(); }
            RevealRows();
        }

        private void SetRowWidth(Control row)
        {
            if(resizeOwner != null) row.Width = resizeOwner.Width - row.Margin.Horizontal;
        }

        private void RowMouseEnter(object sender, EventArgs e) => HoveredItem = (MyListItem)sender;

        protected override void OnControlAdded(ControlEventArgs e)
        {
            base.OnControlAdded(e);
            if(e.Control is MyListItem row)
            {
                row.MouseEnter += RowMouseEnter;
                SetRowWidth(row);
            }
        }

        protected override void OnControlRemoved(ControlEventArgs e)
        {
            if(e.Control is MyListItem row)
            {
                row.MouseEnter -= RowMouseEnter;
                if(HoveredItem == row) HoveredItem = null;
            }
            base.OnControlRemoved(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            foreach(Control row in Controls)
                if(row.ContextMenuStrip?.Visible == true) row.ContextMenuStrip.Close();
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing && resizeOwner != null)
            {
                resizeOwner.Resize -= ResizeRows;
                resizeOwner = null;
            }
            base.Dispose(disposing);
        }

        public void AddItem(MyListItem item)
        {
            SuspendLayout();
            try
            {
                SetRowWidth(item);
                // This estimate avoids hiding the initial rows. Layout checks actual positions
                // again after sorting, filtering or folding.
                if(DeferOffscreenContent && resizeOwner != null
                    && Controls.Count * item.Height >= resizeOwner.ClientSize.Height + item.Height && item.CanDeferContent)
                {
                    item.SetContentDeferred(true);
                    hasDeferredRows = true;
                }
                Controls.Add(item);
            }
            finally { ResumeLayout(); }
        }

        public void AddItems(MyListItem[] items)
        {
            Array.ForEach(items, item => AddItem(item));
        }

        public void AddItems(List<MyListItem> items)
        {
            items.ForEach(item => AddItem(item));
        }

        public void SetItemIndex(MyListItem item, int newIndex)
        {
            this.Controls.SetChildIndex(item, newIndex);
        }

        public int GetItemIndex(MyListItem item)
        {
            return Controls.GetChildIndex(item);
        }

        public void InsertItem(MyListItem item, int index)
        {
            if(item == null) return;
            this.AddItem(item);
            this.SetItemIndex(item, index);
        }

        public virtual void ClearItems()
        {
            hasDeferredRows = false;
            if(this.Controls.Count == 0) return;
            this.SuspendLayout();
            for(int i = this.Controls.Count - 1; i >= 0; i--)
            {
                Control ctr = this.Controls[i];
                this.Controls.Remove(ctr);
                ctr.Dispose();
            }
            this.ResumeLayout();
        }

        public void SortItemByText()
        {
            List<MyListItem> items = new List<MyListItem>();
            foreach(MyListItem item in this.Controls) items.Add(item);
            items.Sort(new TextComparer());
            SuspendLayout();
            try
            {
                for(int index = 0; index < items.Count; index++) SetItemIndex(items[index], index);
            }
            finally { ResumeLayout(); }
        }

        public class TextComparer : IComparer<MyListItem>
        {
            public int Compare(MyListItem x, MyListItem y)
            {
                return StringComparer.CurrentCulture.Compare(x.Text, y.Text);
            }
        }
    }

    public class MyListItem : Panel
    {
        public MyListItem()
        {
            this.SuspendLayout();
            this.HasImage = true;
            this.DoubleBuffered = true;
            this.Height = 50.DpiZoom();
            this.Margin = new Padding(0);
            this.Font = SystemFonts.IconTitleFont;
            this.ForeColor = Color.FromArgb(80, 80, 80);
            this.BackColor = Color.FromArgb(250, 250, 250);
            this.Controls.AddRange(new Control[] { flpControls, lblText, picImage });
            flpControls.MouseClick += (sender, e) => this.OnMouseClick(e);
            flpControls.MouseEnter += (sender, e) => this.OnMouseEnter(e);
            flpControls.MouseDown += (sender, e) => this.OnMouseDown(e);
            CenterControl(lblText);
            CenterControl(picImage);
            this.ResumeLayout();
        }

        // Keep the row in the flow layout. Only its child windows wait for first use.
        internal bool ContentDeferred { get; private set; }

        internal bool CanDeferContent
        {
            get
            {
                // Editors must remain reachable via Tab even before the user scrolls.
                foreach(Control control in flpControls.Controls)
                    if(control.TabStop || control.HasChildren) return false;
                return true;
            }
        }

        internal void SetContentDeferred(bool deferred)
        {
            ContentDeferred = deferred;
            SuspendLayout();
            try
            {
                lblText.Visible = flpControls.Visible = !deferred;
                picImage.Visible = hasImage && !deferred;
            }
            finally { ResumeLayout(); }
        }

        private Image ownedImage;

        public Image Image
        {
            get => picImage.Image;
            set => SetRowImage(value, false);
        }

        internal void SetOwnedImage(Image value) => SetRowImage(value, true);

        internal void SetOwnedIcon(Icon icon, Image fallback = null)
        {
            using(icon)
            {
                if(icon == null) Image = fallback;
                else SetOwnedImage(icon.ToBitmap());
            }
        }

        private void SetRowImage(Image value, bool takeOwnership)
        {
            if(ReferenceEquals(picImage.Image, value))
            {
                if(takeOwnership) ownedImage = value;
                return;
            }

            Image previous = ownedImage;
            picImage.Image = value;
            ownedImage = takeOwnership ? value : null;
            previous?.Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            Image image = disposing ? ownedImage : null;
            if(disposing) ownedImage = null;
            try { base.Dispose(disposing); }
            finally { image?.Dispose(); }
        }
        public new string Text
        {
            get => lblText.Text;
            set => lblText.Text = value;
        }
        public new Font Font
        {
            get => lblText.Font;
            set => lblText.Font = value;
        }
        public new Color ForeColor
        {
            get => lblText.ForeColor;
            set => lblText.ForeColor = value;
        }

        private bool hasImage;
        public bool HasImage
        {
            get => hasImage;
            set
            {
                hasImage = value;
                picImage.Visible = value && !ContentDeferred;
                lblText.Left = (value ? 60 : 20).DpiZoom();
            }
        }

        // Let the row receive mouse input without forcing a native handle during construction.
        private sealed class RowLabel : Label
        {
            protected override void WndProc(ref Message message)
            {
                const int hitTest = 0x0084;
                const int transparent = -1;
                if(message.Msg == hitTest)
                {
                    message.Result = (IntPtr)transparent;
                    return;
                }
                base.WndProc(ref message);
            }
        }

        private readonly Label lblText = new RowLabel
        {
            AutoSize = true,
            Name = "Text"
        };
        private readonly PictureBox picImage = new PictureBox
        {
            SizeMode = PictureBoxSizeMode.AutoSize,
            Left = 20.DpiZoom(),
            Enabled = false,
            Name = "Image"
        };
        private readonly FlowLayoutPanel flpControls = new FlowLayoutPanel
        {
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            AutoSize = true,
            Padding = new Padding(0, 0, SystemInformation.VerticalScrollBarWidth, 0),
            Name = "Controls"
        };

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var pen = new Pen(Color.FromArgb(220, 220, 220));
            e.Graphics.DrawLine(pen, 0, ClientSize.Height - 1, ClientSize.Width - 1, ClientSize.Height - 1);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e); OnMouseEnter(null);
        }

        private void CenterControl(Control ctr)
        {
            void reSize()
            {
                if(ctr.Parent == null) return;
                int top = (this.ClientSize.Height - ctr.Height) / 2;
                ctr.Top = top;
                if(ctr.Parent == flpControls)
                {
                    // Leave the row's bottom pixel exposed for its separator.
                    int bottom = Math.Max(0, this.ClientSize.Height - 1 - ctr.Height - top);
                    ctr.Margin = new Padding(0, top, ctr.Margin.Right, bottom);
                }
            }
            ctr.Parent.Resize += (sender, e) => reSize();
            ctr.Resize += (sender, e) => reSize();
            reSize();
        }

        public void AddCtr(Control ctr)
        {
            AddCtr(ctr, 20.DpiZoom());
        }

        public void AddCtr(Control ctr, int space)
        {
            SuspendLayout();
            ctr.Parent = flpControls;
            ctr.Margin = new Padding(0, 0, space, 0);
            ctr.MouseEnter += (sender, e) => OnMouseEnter(e);
            ctr.MouseDown += (sender, e) => OnMouseEnter(e);
            CenterControl(ctr);
            ResumeLayout();
        }

        public void AddCtrs(Control[] ctrs)
        {
            Array.ForEach(ctrs, ctr => AddCtr(ctr));
        }

        public void RemoveCtrAt(int index)
        {
            if(index >= 0 && index < flpControls.Controls.Count) flpControls.Controls.RemoveAt(index);
        }

        public int GetCtrIndex(Control ctr)
        {
            return flpControls.Controls.GetChildIndex(ctr, true);
        }

        public void SetCtrIndex(Control ctr, int newIndex)
        {
            flpControls.Controls.SetChildIndex(ctr, newIndex);
        }
    }
}
