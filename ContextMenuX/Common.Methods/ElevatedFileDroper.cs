using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ContextMenuX.Methods
{
    /// 代码用途：管理员UAC进程窗口拖放文件
    /// 代码来源1：https://zhuanlan.zhihu.com/p/48735364
    /// 代码来源2：https://github.com/volschin/sdimager/blob/master/ElevatedDragDropManager.cs
    /// 代码作者：雨少主（知乎）、volschin（Github）、蓝点lilac（转载、修改）
    /// 调用方法：var droper = new ElevatedFileDroper(control);
    /// droper.DragDrop += (sender, e) => MessageBox.Show(droper.DropFilePaths[0]);
    /// 备注：不能将control.AllowDrop设为true，droper.DragDrop与control.DragDrop不共存

    public sealed class ElevatedFileDroper : IMessageFilter
    {
        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ChangeWindowMessageFilterEx(IntPtr hWnd, uint message, uint action, ref ChangeFilterStruct status);

        [DllImport("shell32.dll", SetLastError = false)]
        private static extern void DragAcceptFiles(IntPtr hWnd, [MarshalAs(UnmanagedType.Bool)] bool accept);

        [DllImport("shell32.dll", SetLastError = false, CharSet = CharSet.Unicode)]
        private static extern uint DragQueryFile(IntPtr hWnd, uint iFile, StringBuilder lpszFile, int cch);

        [DllImport("shell32.dll", SetLastError = false)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DragQueryPoint(IntPtr hDrop, out Point point);

        [DllImport("shell32.dll", SetLastError = false)]
        private static extern void DragFinish(IntPtr hDrop);

        [StructLayout(LayoutKind.Sequential)]
        struct ChangeFilterStruct
        {
            public uint CbSize;
            public uint ExtStatus;
        }

        const uint MSGFLT_ALLOW = 1;
        const uint WM_COPYGLOBALDATA = 0x0049;
        const uint WM_DROPFILES = 0x0233;
        private readonly Control target;

        public event EventHandler DragDrop;
        public string[] DropFilePaths { get; private set; } = Array.Empty<string>();
        public Point DropPoint { get; private set; }

        public ElevatedFileDroper(Control ctr)
        {
            target = ctr ?? throw new ArgumentNullException(nameof(ctr));
            ctr.AllowDrop = false;
            if(ctr.IsHandleCreated) RegisterDropTarget();
            ctr.HandleCreated += (sender, e) => RegisterDropTarget();
            Application.AddMessageFilter(this);
            ctr.Disposed += (sender, e) => Application.RemoveMessageFilter(this);

            if(ctr is Form frm)
            {
                double opacity = frm.Opacity;
                frm.Paint += (sender, e) =>
                {
                    if(frm.IsHandleCreated && frm.Opacity != opacity)
                    {
                        //窗体透明度变化时需要重新注册接受文件拖拽标识符
                        DragAcceptFiles(ctr.Handle, true);
                        opacity = frm.Opacity;
                    }
                };
            }

        }

        private void RegisterDropTarget()
        {
            IntPtr handle = target.Handle;
            foreach(uint message in new[] { WM_DROPFILES, WM_COPYGLOBALDATA })
            {
                var status = new ChangeFilterStruct { CbSize = (uint)Marshal.SizeOf<ChangeFilterStruct>() };
                if(!ChangeWindowMessageFilterEx(handle, message, MSGFLT_ALLOW, ref status))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            DragAcceptFiles(handle, true);
        }

        public bool PreFilterMessage(ref Message m)
        {
            if(m.Msg != WM_DROPFILES || !target.IsHandleCreated || m.HWnd != target.Handle) return false;
            IntPtr drop = m.WParam;
            if(drop == IntPtr.Zero) return true;
            var paths = new List<string>();
            try
            {
                uint fileCount = DragQueryFile(drop, uint.MaxValue, null, 0);
                for(uint index = 0; index < fileCount; index++)
                {
                    uint length = DragQueryFile(drop, index, null, 0);
                    if(length == 0 || length > 32767) continue;
                    var path = new StringBuilder((int)length + 1);
                    if(DragQueryFile(drop, index, path, path.Capacity) == length) paths.Add(path.ToString());
                }
                DragQueryPoint(drop, out Point point);
                DropPoint = point;
            }
            finally { DragFinish(drop); }
            DropFilePaths = paths.ToArray();
            if(DropFilePaths.Length > 0) DragDrop?.Invoke(this, EventArgs.Empty);
            return true;
        }
    }
}
