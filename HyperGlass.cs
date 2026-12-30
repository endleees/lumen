using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Lumen
{
    // A DirectComposition tree would sit above the WPF pixels if it were
    // attached directly to the layered window. Keep a non-activating surface
    // immediately behind Lumen, inside its shadow margins, for rf-glass alone.
    internal sealed class HyperGlass : IDisposable
    {
        const string Library="lumen_glass.dll";
        [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)]
        static extern int lumen_glass_attach(IntPtr hwnd,int dark,float radius);
        [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)]
        static extern void lumen_glass_set(IntPtr hwnd,int dark,float radius,float frost,float tint,float refraction,float saturation);
        [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)]
        static extern void lumen_glass_content(IntPtr hwnd,int on);
        [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)]
        static extern void lumen_glass_selection(IntPtr hwnd,int key,float x,float y,float width,float height,
            float clipX,float clipY,float clipWidth,float clipHeight,float radius,int animate);
        [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)]
        static extern void lumen_glass_shown(IntPtr hwnd);
        [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)]
        static extern int lumen_glass_state(IntPtr hwnd);
        [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)]
        static extern void lumen_glass_detach(IntPtr hwnd);

        const uint WS_POPUP=0x80000000, WS_EX_NOACTIVATE=0x08000000, WS_EX_TOOLWINDOW=0x80,
            WS_EX_NOREDIRECTIONBITMAP=0x200000, WS_EX_TRANSPARENT=0x20;
        const uint SWP_NOACTIVATE=0x10, SWP_SHOWWINDOW=0x40, SWP_NOOWNERZORDER=0x200;
        [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern IntPtr CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,
            IntPtr parent,IntPtr menu,IntPtr instance,IntPtr param);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd,int how);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);

        readonly Window win;
        readonly FrameworkElement frame;
        readonly ListBox list;
        readonly Action refresh;
        readonly DispatcherTimer watch=new DispatcherTimer(DispatcherPriority.Background);
        readonly Stopwatch starting=new Stopwatch();
        Palette model;
        IntPtr surface,content;
        bool attached,registered,disposed,queued;
        float radius;
        int selected;
        Rect bounds,clip;
        internal bool Active {get; private set;}
        internal bool Failed {get; private set;}

        internal HyperGlass(Window window,Action refreshView)
        {
            win=window;
            frame=(FrameworkElement)window.Content;
            list=(ListBox)win.FindName("List");
            refresh=refreshView;
            watch.Tick+=Poll;
            win.IsVisibleChanged+=VisibilityChanged;
            win.LocationChanged+=Moved;
            win.SizeChanged+=Resized;
            win.Activated+=Moved;
            win.Loaded+=Moved;
            list.SelectionChanged+=SelectionChanged;
            list.IsVisibleChanged+=ListVisibilityChanged;
        }

        void VisibilityChanged(object sender,DependencyPropertyChangedEventArgs args)
        {
            if(win.IsVisible)QueueSync();
            else {Stop();Failed=false;}
        }
        void Resized(object sender,SizeChangedEventArgs args){ QueueSync(); }
        void Moved(object sender,EventArgs args){ QueueSync(); }
        void QueueSync()
        {
            if(disposed || queued || model==null || !model.HyperGlass || Failed || !win.IsVisible)return;
            queued=true;
            win.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
                queued=false;
                if(!disposed && win.IsVisible && model.HyperGlass && !Failed)Sync();
            }));
        }
        internal void Configure(Palette look)
        {
            model=look;
            if(!look.HyperGlass){
                Failed=false;
                Stop();
            } else if(attached)Update();
            else QueueSync();
        }
        int Dark {get{return model.IsLight?0:1;}}
        static bool Missing(Exception e)
        {
            return e is DllNotFoundException || e is EntryPointNotFoundException || e is BadImageFormatException;
        }
        void Sync()
        {
            if(!frame.IsLoaded || frame.ActualWidth<1 || frame.ActualHeight<1)return;
            content=new WindowInteropHelper(win).Handle;
            var top=frame.PointToScreen(new Point(0,0));
            var bottom=frame.PointToScreen(new Point(frame.ActualWidth,frame.ActualHeight));
            int x=(int)Math.Round(top.X),y=(int)Math.Round(top.Y);
            int width=(int)Math.Round(bottom.X)-x,height=(int)Math.Round(bottom.Y)-y;
            radius=(float)(15*VisualTreeHelper.GetDpi(win).DpiScaleX);
            if(surface==IntPtr.Zero){
                uint flags=WS_EX_NOACTIVATE|WS_EX_TOOLWINDOW|WS_EX_TRANSPARENT|WS_EX_NOREDIRECTIONBITMAP;
                surface=CreateWindowExW(flags,"STATIC","Lumen glass",WS_POPUP,x,y,width,height,
                    IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
            }
            if(surface==IntPtr.Zero || !SetWindowPos(surface,content,x,y,width,height,SWP_NOACTIVATE|SWP_NOOWNERZORDER|SWP_SHOWWINDOW)){
                Fail();return;
            }
            try {
                if(!attached){
                    // The reflector must never feed Lumen's own text back into the glass.
                    lumen_glass_content(content,1);registered=true;
                    attached=true;
                    if(lumen_glass_attach(surface,Dark,radius)==0){Fail();return;}
                    starting.Restart();
                    watch.Interval=TimeSpan.FromMilliseconds(35);
                    watch.Start();
                }
                Update();
                if(attached){
                    lumen_glass_shown(surface);
                    SyncSelection();
                }
            } catch(Exception e){if(!Missing(e))throw;Fail();}
        }
        void Update()
        {
            try {
                lumen_glass_set(surface,Dark,radius,model.Frost,model.Tint,model.Refraction,model.Saturation);
            } catch(Exception e){if(!Missing(e))throw;Fail();}
        }
        void SelectionChanged(object sender,SelectionChangedEventArgs e)
        {
            if(attached && e.OriginalSource==list)SyncSelection();
        }
        void ListVisibilityChanged(object sender,DependencyPropertyChangedEventArgs e)
        {
            if(attached)SyncSelection();
        }
        void AfterLayout(object sender,EventArgs e){SyncSelection();}
        Rect Pixels(FrameworkElement element)
        {
            var p=element.TranslatePoint(new Point(),frame);
            var dpi=VisualTreeHelper.GetDpi(win);
            return new Rect(p.X*dpi.DpiScaleX,p.Y*dpi.DpiScaleY,
                element.ActualWidth*dpi.DpiScaleX,element.ActualHeight*dpi.DpiScaleY);
        }
        // The shader draws its selection under the WPF text. Keep the same key
        // on scroll so only a new selection slides, clipped to the viewport.
        void SyncSelection()
        {
            if(!attached)return;
            int key=0;
            Rect row=new Rect(),viewport=new Rect();
            if(list.IsVisible && list.SelectedIndex>=0){
                if(!list.IsArrangeValid)return;
                var item=list.ItemContainerGenerator.ContainerFromIndex(list.SelectedIndex) as ListBoxItem;
                if(item!=null && !item.IsArrangeValid)return;
                if(item!=null && item.IsVisible && item.IsArrangeValid && VisualTreeHelper.GetChildrenCount(item)>0){
                    var target=VisualTreeHelper.GetChild(item,0) as FrameworkElement;
                    if(target!=null && target.ActualHeight>0 && target.ActualWidth>0){
                        row=Pixels(target);
                        viewport=Pixels(list);
                        key=list.SelectedIndex+1;
                    }
                }
            }
            if(key==selected && (key==0 || (row==bounds && viewport==clip)))return;
            bool animate=key!=0 && selected!=0 && model.Animate && SystemParameters.ClientAreaAnimation;
            selected=key;bounds=row;clip=viewport;
            try {
                lumen_glass_selection(surface,key,(float)row.X,(float)row.Y,(float)row.Width,(float)row.Height,
                    (float)viewport.X,(float)viewport.Y,(float)viewport.Width,(float)viewport.Height,
                    radius*.4f,animate?1:0);
            } catch(Exception e){if(!Missing(e))throw;Fail();}
        }
        void Poll(object sender,EventArgs args)
        {
            if(!attached)return;
            int state;
            try {state=lumen_glass_state(surface);}
            catch(Exception e){if(!Missing(e))throw;Fail();return;}
            if(state==2){
                if(!Active){
                    Active=true;
                    watch.Interval=TimeSpan.FromMilliseconds(450);
                    list.LayoutUpdated+=AfterLayout;
                    refresh();
                }
            } else if(state!=1 || starting.ElapsedMilliseconds>5000)Fail();
        }
        void Fail()
        {
            Stop();Failed=true;
            refresh();
        }
        void Stop()
        {
            watch.Stop();
            list.LayoutUpdated-=AfterLayout;
            selected=0;
            if(surface!=IntPtr.Zero)ShowWindow(surface,0);
            if(attached){
                try {lumen_glass_detach(surface);}catch(Exception e){if(!Missing(e))throw;}
                attached=false;
            }
            if(registered){
                try {lumen_glass_content(content,0);}catch(Exception e){if(!Missing(e))throw;}
                registered=false;
            }
            Active=false;
        }
        public void Dispose()
        {
            if(disposed)return;
            disposed=true;
            win.IsVisibleChanged-=VisibilityChanged;
            win.LocationChanged-=Moved;
            win.SizeChanged-=Resized;
            win.Activated-=Moved;
            win.Loaded-=Moved;
            list.SelectionChanged-=SelectionChanged;
            list.IsVisibleChanged-=ListVisibilityChanged;
            watch.Tick-=Poll;
            Stop();
            if(surface!=IntPtr.Zero){DestroyWindow(surface);surface=IntPtr.Zero;}
        }
    }
}
