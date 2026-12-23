using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows.Forms;

namespace LumiSnap
{
    internal static partial class Checks
    {
        [DllImport("ole32.dll")] static extern void ReleaseStgMedium(ref STGMEDIUM medium);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr handle);
        [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr handle);
        private static void CheckNativeClipboard(DataObject data)
        {
            // Render both native OLE formats without replacing the user's clipboard.
            var native=(System.Runtime.InteropServices.ComTypes.IDataObject)data;
            var format=new FORMATETC { cfFormat=(short)DataFormats.GetFormat("PNG").Id,
                dwAspect=DVASPECT.DVASPECT_CONTENT,lindex=-1,tymed=TYMED.TYMED_HGLOBAL };
            STGMEDIUM medium;
            native.GetData(ref format,out medium);
            try
            {
                var ptr=GlobalLock(medium.unionmember);
                try
                {
                    Check(ptr!=IntPtr.Zero && Marshal.ReadInt32(ptr)==0x474E5089,
                        "native OLE clipboard stream has PNG signature");
                }
                finally { if (ptr!=IntPtr.Zero) GlobalUnlock(medium.unionmember); }
            }
            finally { ReleaseStgMedium(ref medium); }
            format.cfFormat=(short)DataFormats.GetFormat(DataFormats.Bitmap).Id;
            format.tymed=TYMED.TYMED_GDI;
            native.GetData(ref format,out medium);
            try
            {
                Check(medium.tymed==TYMED.TYMED_GDI && medium.unionmember!=IntPtr.Zero,
                    "native OLE clipboard bitmap handle");
            }
            finally { ReleaseStgMedium(ref medium); }
        }
    }
}
