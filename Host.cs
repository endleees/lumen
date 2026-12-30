using System;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Markup;
using Forms = System.Windows.Forms;

namespace Lumen
{
    internal static class Host
    {
        static readonly uint[] Modifiers = { 1, 3, 6 };
        static readonly string AppDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Lumen");
        static readonly string ConfigPath = Path.Combine(AppDir, "preferences.txt");
        static readonly string StartupKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        static readonly string StartupValue = "Lumen.FileSearch";
        internal static string[] Roots = Catalog.DefaultRoots();
        internal static int Key = -1;
        static Forms.NotifyIcon tray;
        static Window window;
        static Launcher launcher;
        static IntPtr handle;
        static int registered = -1;
        static Mutex instance;
        static EventWaitHandle wake;
        static RegisteredWaitHandle awake;
        static System.Drawing.Icon icon;
        static bool exiting;
        [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool SetDllDirectory(string dir);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int cx,int cy,uint flags);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);

        internal static Window CreateWindow()
        {
            using(var data = Assembly.GetExecutingAssembly().GetManifestResourceStream("Lumen.xaml"))
                return (Window)XamlReader.Load(data);
        }

        [STAThread]
        static void Main(string[] args)
        {
            try {
                SetDllDirectory("");
                try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch (EntryPointNotFoundException) {}
                const string id=@"Local\Lumen.Search.0368479B";
                bool first;
                instance=new Mutex(true,id,out first);
                wake=new EventWaitHandle(false,EventResetMode.AutoReset,id+".Show");
                if (!first) { wake.Set(); return; }
                int preferred=LoadSettings();
                var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
                window=CreateWindow();
                handle=new WindowInteropHelper(window).EnsureHandle();
                HwndSource.FromHwnd(handle).AddHook(HandleMessage);
                launcher=new Launcher(window);
                window.Closing+=(s,e)=> { if(!exiting) { e.Cancel=true; Hide(); } };
                window.Deactivated+=(s,e)=> {
                    window.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate {
                        if (!exiting && window.IsVisible && !window.IsActive && !launcher.BusyDialog) Hide();
                    }));
                };
                for(int i=0;i<Modifiers.Length;i++) if(Bind((preferred+i)%Modifiers.Length)) break;
                icon=System.Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath);
                tray=new Forms.NotifyIcon { Icon=icon, Text=TrayText(), Visible=true };
                var menu=new Forms.ContextMenuStrip();
                menu.Items.Add(I18n.Get("TrayOpen"),null,(s,e)=>Show(false));
                menu.Items.Add(I18n.Get("Settings"),null,(s,e)=>Show(true));
                menu.Items.Add(new Forms.ToolStripSeparator());
                menu.Items.Add(I18n.Get("Exit"),null,(s,e)=>Quit());
                tray.ContextMenuStrip=menu;
                tray.MouseClick+=(s,e)=> {if(e.Button==Forms.MouseButtons.Left) Show(false);};
                awake=ThreadPool.RegisterWaitForSingleObject(wake,(s,t)=>window.Dispatcher.BeginInvoke(new Action(()=>Show(false))),null,-1,false);
                launcher.Start();
                if (Key<0 || Array.IndexOf(args,"--background")<0) Show(Key<0);
                app.Run();
            } catch (Exception ex) {
                MessageBox.Show(ex.GetBaseException().Message,"Lumen",MessageBoxButton.OK,MessageBoxImage.Error);
            } finally {
                exiting=true;
                if(awake!=null) awake.Unregister(null);
                if(registered>=0) UnregisterHotKey(handle,registered);
                if(tray!=null) {tray.Visible=false;tray.Dispose();}
                if(icon!=null) icon.Dispose();
                if(launcher!=null) launcher.Dispose();
                if(wake!=null) wake.Dispose();
                if(instance!=null) instance.Dispose();
            }
        }
        static IntPtr HandleMessage(IntPtr hwnd,int message,IntPtr w,IntPtr l,ref bool handled)
        {
            if(message==0x312 && w.ToInt32()==registered) {
                handled=true;
                if(!launcher.BusyDialog) {
                    if(window.IsVisible && window.IsActive) Hide(); else Show(false);
                }
            }
            return IntPtr.Zero;
        }
        internal static bool Bind(int key)
        {
            if(Key==key) return true;
            int id=0x4510+key;
            if(!RegisterHotKey(handle,id,Modifiers[key]|0x4000,0x20)) return false;
            if(registered>=0) UnregisterHotKey(handle,registered);
            registered=id; Key=key;
            if(tray!=null) tray.Text=TrayText();
            return true;
        }
        static string TrayText() { return Key<0?"Lumen":"Lumen  ·  "+I18n.Hotkey(Key); }
        internal static void RefreshTray()
        {
            if(tray==null)return;
            tray.Text=TrayText();
            var items=tray.ContextMenuStrip.Items;
            items[0].Text=I18n.Get("TrayOpen");
            items[1].Text=I18n.Get("Settings");
            items[3].Text=I18n.Get("Exit");
        }
        internal static void Show(bool settings)
        {
            if(exiting || launcher.BusyDialog) return;
            var bounds=Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
            SetWindowPos(handle,IntPtr.Zero,bounds.Left+bounds.Width/2-350,bounds.Top+60,0,0,0x0015);
            double dpi=GetDpiForWindow(handle)/96.0;
            if(dpi<=0) dpi=1;
            double width=Math.Min(728,(bounds.Width-4)/dpi);
            window.Width=width;
            launcher.Prepare(settings,bounds.Height/dpi);
            window.UpdateLayout();
            int x=bounds.Left+(int)((bounds.Width-width*dpi)/2);
            int y=bounds.Top+(int)Math.Max(0,Math.Min(bounds.Height*.24,bounds.Height-562*dpi));
            SetWindowPos(handle,IntPtr.Zero,x,y,0,0,0x0015);
            launcher.AnimateOpen();
            window.Show(); SetForegroundWindow(handle); window.Activate();
            launcher.Focus();
        }
        internal static void Hide()
        {
            if(window==null || !window.IsVisible) return;
            window.Hide();
            launcher.Reset();
        }
        internal static void Quit()
        {
            if(exiting)return;
            exiting=true;
            Application.Current.Shutdown();
        }
        static int LoadSettings()
        {
            try {
                string[] lines=File.ReadAllLines(ConfigPath);
                int key;
                if(lines.Length>0 && int.TryParse(lines[0],out key) && key>=0 && key<Modifiers.Length) {
                    Roots=new string[lines.Length-1];
                    Array.Copy(lines,1,Roots,0,Roots.Length);
                    return key;
                }
            } catch(IOException){} catch(UnauthorizedAccessException){}
            return 0;
        }
        internal static void Save()
        {
            Directory.CreateDirectory(AppDir);
            string tmp=ConfigPath+".tmp";
            File.WriteAllLines(tmp,new[]{Math.Max(Key,0).ToString()});
            File.AppendAllLines(tmp,Roots);
            if(File.Exists(ConfigPath))File.Replace(tmp,ConfigPath,null); else File.Move(tmp,ConfigPath);
        }
        internal static bool Startup
        {
            get {
                using(var k=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(StartupKey))
                    return k!=null && (k.GetValue(StartupValue) as string)==StartupCommand;
            }
            set {
                using(var k=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(StartupKey)) {
                    if(value) k.SetValue(StartupValue,StartupCommand); else k.DeleteValue(StartupValue,false);
                }
            }
        }
        static string StartupCommand {get{return "\""+Forms.Application.ExecutablePath+"\" --background";}}
    }

    internal static class Search
    {
        [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
        [DllImport("spotcore.dll", CallingConvention=CallingConvention.Cdecl, ExactSpelling=true)]
        static extern unsafe int spot_search_apps(char* names,UIntPtr n,uint* offsets,UIntPtr count,
            byte* applications,UIntPtr appCount,char* query,UIntPtr qlen,uint* output,UIntPtr cap);
        internal static unsafe Entry[] Find(Snapshot index,string query)
        {
            if(index.Items.Length==0 || String.IsNullOrWhiteSpace(query))return new Entry[0];
            string q=query.Trim().ToLowerInvariant();
            uint[] ids=new uint[51];
            int n;
            fixed(char* names=index.Names, text=q)
            fixed(uint* offsets=index.Offsets, result=ids)
            fixed(byte* apps=index.Applications)
                n=spot_search_apps(names,(UIntPtr)index.Names.Length,offsets,(UIntPtr)index.Offsets.Length,
                    apps,(UIntPtr)index.Applications.Length,text,(UIntPtr)q.Length,result,(UIntPtr)ids.Length);
            if(n<0 || n>ids.Length)throw new InvalidDataException(I18n.Get("SearchError"));
            Entry[] hits=new Entry[n];
            for(int i=0;i<n;i++)hits[i]=index.Items[ids[i]];
            return hits;
        }
    }
}
