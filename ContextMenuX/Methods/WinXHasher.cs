using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security;
using System.Text;
using ComTypes = System.Runtime.InteropServices.ComTypes;

namespace ContextMenuX.Methods
{
    /// 代码用途：添加WinX菜单项目
    /// 参考代码1：https://github.com/riverar/hashlnk/blob/master/hashlnk.cpp (Rafael Rivera)
    /// 参考代码2：https://github.com/xmoer/HashLnk/blob/main/HashLnk.cs (坑晨)
    static class WinXHasher
    {
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern int HashData(
            [In][MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.U1, SizeParamIndex = 1)] byte[] pbData, int cbData,
            [Out][MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.U1, SizeParamIndex = 3)] byte[] pbHash, int cbHash);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SHCreateItemFromParsingName([MarshalAs(UnmanagedType.LPWStr)] string pszPath,
            IBindCtx pbc, in Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItem2 ppv);

        [DllImport("propsys.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int PSGetPropertyKeyFromName([In][MarshalAs(UnmanagedType.LPWStr)] string pszCanonicalName, out PropertyKey propkey);

        [ComImport]
        [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            [MethodImpl(MethodImplOptions.InternalCall, MethodCodeType = MethodCodeType.Runtime)]
            void GetCount([Out] out uint cProps);

            [MethodImpl(MethodImplOptions.InternalCall, MethodCodeType = MethodCodeType.Runtime)]
            void GetAt([In] uint iProp, out PropertyKey pkey);

            [MethodImpl(MethodImplOptions.InternalCall, MethodCodeType = MethodCodeType.Runtime)]
            void GetValue([In] ref PropertyKey key, out PropVariant pv);

            [MethodImpl(MethodImplOptions.InternalCall, MethodCodeType = MethodCodeType.Runtime)]
            void SetValue([In] ref PropertyKey key, [In] ref PropVariant pv);

            [MethodImpl(MethodImplOptions.InternalCall, MethodCodeType = MethodCodeType.Runtime)]
            void Commit();
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
        interface IShellItem
        {
            void BindToHandler(IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid bhid, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem ppsi);
            void GetDisplayName(uint sigdnName, out IntPtr ppszName);
            void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
            void Compare(IShellItem psi, uint hint, out int piOrder);
        }

        [ComImport]
        [SuppressUnmanagedCodeSecurity]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("7e9fb0d3-919f-4307-ab2e-9b1860310c93")]
        interface IShellItem2 : IShellItem
        {
            [return: MarshalAs(UnmanagedType.Interface)]
            object BindToHandler(IBindCtx pbc, [In] ref Guid bhid, [In] ref Guid riid);

            IShellItem GetParent();

            [return: MarshalAs(UnmanagedType.LPWStr)]
            string GetDisplayName(uint sigdnName);

            uint GetAttributes(uint sfgaoMask);

            int Compare(IShellItem psi, uint hint);

            [return: MarshalAs(UnmanagedType.Interface)]
            IPropertyStore GetPropertyStore(GPS flags, [In] ref Guid riid);

            [return: MarshalAs(UnmanagedType.Interface)]
            object GetPropertyStoreWithCreateObject(GPS flags, [MarshalAs(UnmanagedType.IUnknown)] object punkCreateObject, [In] ref Guid riid);

            [return: MarshalAs(UnmanagedType.Interface)]
            object GetPropertyStoreForKeys(IntPtr rgKeys, uint cKeys, GPS flags, [In] ref Guid riid);

            [return: MarshalAs(UnmanagedType.Interface)]
            object GetPropertyDescriptionList(IntPtr keyType, [In] ref Guid riid);

            void Update(IBindCtx pbc);

            [SecurityCritical]
            void GetProperty(IntPtr key, [In][Out] PropVariant pv);

            Guid GetCLSID(IntPtr key);

            ComTypes.FILETIME GetFileTime(IntPtr key);

            int GetInt32(IntPtr key);

            [return: MarshalAs(UnmanagedType.LPWStr)]
            string GetString(in PropertyKey key);

            uint GetUInt32(IntPtr key);

            ulong GetUInt64(IntPtr key);

            [return: MarshalAs(UnmanagedType.Bool)]
            bool GetBool(IntPtr key);
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        struct PropertyKey
        {
            public Guid GUID;
            public int PID;
        }

        [StructLayout(LayoutKind.Explicit, Pack = 1)]
        struct PropVariant
        {
            [FieldOffset(0)] public VarEnum VarType;
            [FieldOffset(2)] public ushort wReserved1;
            [FieldOffset(4)] public ushort wReserved2;
            [FieldOffset(6)] public ushort wReserved3;
            [FieldOffset(8)] public byte bVal;
            [FieldOffset(8)] public sbyte cVal;
            [FieldOffset(8)] public ushort uiVal;
            [FieldOffset(8)] public short iVal;
            [FieldOffset(8)] public uint uintVal;
            [FieldOffset(8)] public int intVal;
            [FieldOffset(8)] public ulong ulVal;
            [FieldOffset(8)] public long lVal;
            [FieldOffset(8)] public float fltVal;
            [FieldOffset(8)] public double dblVal;
            [FieldOffset(8)] public short boolVal;
            [FieldOffset(8)] public IntPtr pclsidVal;
            [FieldOffset(8)] public IntPtr pszVal;
            [FieldOffset(8)] public IntPtr pwszVal;
            [FieldOffset(8)] public IntPtr punkVal;
            [FieldOffset(8)] public IntPtr ca;
            [FieldOffset(8)] public ComTypes.FILETIME filetime;
            // PROPVARIANT includes counted arrays in its native union, even when using VT_UI4.
            [FieldOffset(8)] private NativeCountedArray countedArray;

        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeCountedArray
        {
            public uint Count;
            public IntPtr Items;
        }

        [Flags]
        enum GPS
        {
            DEFAULT = 0x00000000,
            HANDLERPROPERTIESONLY = 0x00000001,
            READWRITE = 0x00000002,
            TEMPORARY = 0x00000004,
            FASTPROPERTIESONLY = 0x00000008,
            OPENSLOWITEM = 0x00000010,
            DELAYCREATION = 0x00000020,
            BESTEFFORT = 0x00000040,
            NO_OPLOCK = 0x00000080,
            MASK_VALID = 0x000000FF
        }

        public static void HashLnk(string lnkPath)
        {
            RequireSuccess(SHCreateItemFromParsingName(lnkPath, null, typeof(IShellItem2).GUID,
                out IShellItem2 item), "SHCreateItemFromParsingName");
            try
            {
                if(item == null) throw new IOException("无法读取快捷方式的 Shell 属性。");
                PropertyKey targetKey = GetPropertyKey("System.Link.TargetParsingPath");
                string targetPath = item.GetString(targetKey);
                if(string.IsNullOrWhiteSpace(targetPath)) throw new IOException("快捷方式缺少有效目标。");

                PropertyKey argumentsKey = GetPropertyKey("System.Link.Arguments");
                const int propertyNotFound = unchecked((int)0x80070490);
                string arguments;
                try { arguments = item.GetString(argumentsKey); }
                catch(COMException error) when(error.HResult == propertyNotFound) { arguments = string.Empty; }

                string blob = GetGeneralizePath(targetPath) + arguments;
                blob += "do not prehash links.  this should only be done by the user.";//特殊但必须存在的字符串
                blob = blob.ToLower();
                byte[] inBytes = Encoding.Unicode.GetBytes(blob);
                int byteCount = inBytes.Length;
                byte[] outBytes = new byte[byteCount];
                RequireSuccess(HashData(inBytes, byteCount, outBytes, byteCount), "HashData");
                uint hash = BitConverter.ToUInt32(outBytes, 0);

                PropertyKey hashKey = GetPropertyKey("System.Winx.Hash");
                Guid guid = typeof(IPropertyStore).GUID;
                IPropertyStore store = item.GetPropertyStore(GPS.READWRITE, ref guid)
                    ?? throw new IOException("无法打开快捷方式属性以保存 WinX 数据。");
                try
                {
                    PropVariant pv = new PropVariant { VarType = VarEnum.VT_UI4, ulVal = hash };
                    store.SetValue(ref hashKey, ref pv);
                    store.Commit();
                }
                finally { Marshal.ReleaseComObject(store); }
            }
            finally { if(item != null) Marshal.ReleaseComObject(item); }
        }

        private static PropertyKey GetPropertyKey(string name)
        {
            RequireSuccess(PSGetPropertyKeyFromName(name, out PropertyKey key), name);
            return key;
        }

        private static void RequireSuccess(int result, string operation)
        {
            if(result != 0) throw new COMException($"{operation} 未返回有效结果（0x{result:X8}）。", result);
        }

        private static readonly Dictionary<string, string> GeneralizePathDic = new Dictionary<string, string>
        {
            { "%ProgramFiles%", "{905e63b6-c1bf-494e-b29c-65b732d3d21a}" },
            { "%SystemRoot%\\System32", "{1ac14e77-02e7-4e5d-b744-2eb1ae5198b7}" },
            { "%SystemRoot%", "{f38bf404-1d43-42f2-9305-67de0b28fc23}" }
        };

        private static string GetGeneralizePath(string filePath)
        {
            if(string.IsNullOrEmpty(filePath)) return filePath;
            foreach(var kv in GeneralizePathDic)
            {
                string dirPath = Environment.ExpandEnvironmentVariables(kv.Key);
                if(filePath.StartsWith(dirPath + "\\", StringComparison.OrdinalIgnoreCase))
                {
                    return kv.Value + filePath.Substring(dirPath.Length);
                }
            }
            return filePath;
        }
    }
}
