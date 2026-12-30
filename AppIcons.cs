using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Lumen
{
    // One background reader per launcher. No executable is started to obtain an icon.
    internal sealed class AppIcons
    {
        const int Capacity=128;
        sealed class Cached
        {
            public DateTime Modified;
            public long Bytes;
            public BitmapSource Bitmap;
        }
        readonly Dictionary<string,Cached> cache=new Dictionary<string,Cached>(StringComparer.OrdinalIgnoreCase);
        readonly Queue<string> order=new Queue<string>();
        readonly SemaphoreSlim reader=new SemaphoreSlim(1,1);
        int revision;

        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern uint ExtractIconExW(string file,int index,out IntPtr large,IntPtr small,uint count);
        [DllImport("user32.dll",ExactSpelling=true)]
        static extern bool DestroyIcon(IntPtr icon);

        static BitmapSource Extract(string path)
        {
            IntPtr icon=IntPtr.Zero;
            try {
                if(ExtractIconExW(path,0,out icon,IntPtr.Zero,1)!=1 || icon==IntPtr.Zero)return null;
                var bitmap=Imaging.CreateBitmapSourceFromHIcon(icon,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                bitmap.Freeze();
                return bitmap;
            } finally { if(icon!=IntPtr.Zero)DestroyIcon(icon); }
        }

        // Called only by the single reader. Check the target timestamp even for
        // shortcuts, whose own modification time can survive an app upgrade.
        BitmapSource Read(string path)
        {
            try {
                var file=new FileInfo(path);
                if(!file.Exists || (file.Attributes & (FileAttributes.Offline|FileAttributes.ReparsePoint|FileAttributes.System|FileAttributes.Hidden))!=0)
                    return null;
                Cached saved;
                bool known=cache.TryGetValue(path,out saved);
                if(known && saved.Modified==file.LastWriteTimeUtc && saved.Bytes==file.Length)return saved.Bitmap;
                var image=Extract(path);
                if(!known){
                    if(order.Count==Capacity)cache.Remove(order.Dequeue());
                    order.Enqueue(path);
                }
                cache[path]=new Cached{Modified=file.LastWriteTimeUtc,Bytes=file.Length,Bitmap=image};
                return image;
            } catch(Exception e) {
                if(e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException ||
                   e is ArgumentException || e is InvalidOperationException || e is NotSupportedException ||
                   e is COMException || e is System.ComponentModel.Win32Exception || e is FormatException)
                    return null;
                throw;
            }
        }

        // UI thread only. A new search supersedes pending work, including a
        // read that finished when the previous selection was still on screen.
        internal void Cancel(){revision++;}
        internal async void Populate(Row[] rows)
        {
            int id=++revision;
            if(!Array.Exists(rows,row=>row.Data.Executable!=null))return;
            await reader.WaitAsync();
            try {
                foreach(var row in rows) {
                    if(id!=revision)return;
                    string path=row.Data.Executable;
                    if(path==null)continue;
                    var bitmap=await Task.Run(()=>Read(path));
                    if(id!=revision)return;
                    if(bitmap!=null)row.SetIcon(bitmap);
                }
            } finally {reader.Release();}
        }
    }
}
