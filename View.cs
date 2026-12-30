using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;

namespace Lumen
{
    internal sealed partial class Launcher
    {
        Palette look = Palette.Load();
        AppearanceControls appearance;
        readonly DispatcherTimer persist = new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(350)};
        bool pending;
        int page;
        double availableHeight=562;

        void SetupView()
        {
            var picker=Get<ComboBox>("LanguagePicker");
            I18n.Apply(win,I18n.Load());
            var automatic=new ComboBoxItem();
            automatic.SetResourceReference(ContentControl.ContentProperty,"Lang.SystemLanguage");
            picker.Items.Add(automatic);
            for(int i=1;i<I18n.Names.Length;i++)picker.Items.Add(new ComboBoxItem{Content=I18n.Names[i]});
            picker.SelectedIndex=Array.IndexOf(I18n.Codes,I18n.Selection);
            picker.SelectionChanged+=(s,e)=>{
                if(picker.SelectedIndex<0)return;
                I18n.Apply(win,I18n.Codes[picker.SelectedIndex]);
                Host.RefreshTray();
                notice.Stop();SetStatus();
                UpdateKeys();ShowRoots();
                Text("Shortcut").Text=Host.Key<0||win.Width<600?"":I18n.Hotkey(Host.Key);
                try {I18n.Save();}
                catch(Exception){Text("OptionsStatus").Text=I18n.Get("SaveLanguageError");}
            };
            persist.Tick+=(s,e)=>SavePending();
            list.PreviewMouseLeftButtonUp+=(s,e)=>{
                var item=ItemsControl.ContainerFromElement(list,e.OriginalSource as DependencyObject) as ListBoxItem;
                if(item!=null && item.IsSelected && !paused){e.Handled=true;Open(false);}
            };
            list.PreviewMouseRightButtonUp+=(s,e)=>{
                var item=ItemsControl.ContainerFromElement(list,e.OriginalSource as DependencyObject) as ListBoxItem;
                if(item!=null && !paused){item.IsSelected=true;e.Handled=true;Menu(true);}
            };
            for(int i=0;i<4;i++) {
                int tab=i;
                Wire("Tab"+i,()=>SetPage(tab));
            }
            Wire("Restore",()=>{
                look=new Palette();CreateEditor();ApplyChanges();
                SetPage(page);Say(I18n.Get("AppearanceReset"));
            });
            Get<Border>("SearchBox").MouseLeftButtonDown+=(s,e)=>{if(e.OriginalSource is Border)Focus();};
            CreateEditor();
            ApplyView();
        }

        void CreateEditor()
        {
            appearance=new AppearanceControls(win,Get<StackPanel>("Look"),look,ApplyChanges,
                on=>{BusyDialog=on;if(!on && win.IsVisible)win.Activate();},Say);
        }

        void ApplyChanges()
        {
            ApplyView();
            if(!look.HyperGlass && look.Wallpaper.Length>0 && look.WallpaperOpacity>0 && !(win.Resources["WallpaperBrush"] is ImageBrush)){
                look.Wallpaper="";
                if(page==2)SetPage(2);
                Say(I18n.Get("ImageUnavailable"));
            }
            pending=true; persist.Stop();persist.Start();
        }
        void SavePending()
        {
            if(!pending)return;
            persist.Stop();
            try {look.Save();pending=false;}
            catch(Exception){Say(I18n.Get("AppearanceError"));}
        }
        void GlassStatus()
        {
            Text("GlassStatus").Visibility=page==2 && look.HyperGlass && glass.Failed?Yes:No;
        }
        void RefreshGlass()
        {
            if(glass.Active)motion.Glass(()=>look.Apply(win,true));
            else look.Apply(win);
            GlassStatus();
        }
        void ApplyView()
        {
            motion.Enabled=look.Animate;
            look.Apply(win,glass.Active);
            GlassStatus();
            glass.Configure(look);
            Get<Border>("SearchBox").Height=look.Compact?56:66;
            Text("Shortcut").Text=Host.Key<0 || win.Width<600?"":I18n.Hotkey(Host.Key);
            Get<ScrollViewer>("ContentScroll").MaxHeight=Math.Max(130,availableHeight-97);
        }
        void LayoutRows(bool shortcuts,int count)
        {
            bool onlyField=shortcuts && count==0;
            bool footer=look.ShowStatus && !shortcuts && count>0;
            var search=Get<Border>("SearchBox");
            search.CornerRadius=onlyField?new CornerRadius(14):new CornerRadius(14,14,0,0);
            var body=Get<Border>("Body");
            body.Visibility=onlyField?No:Yes;
            body.CornerRadius=footer?new CornerRadius(0):new CornerRadius(0,0,14,14);
            Get<Border>("Bottom").Visibility=footer?Yes:No;
            double size=(double)win.Resources[shortcuts?"QuickHeight":"ResultHeight"];
            win.Resources["HeightOfRow"]=size;
            double space=availableHeight-search.Height-86-(footer?41:0);
            list.MaxHeight=(size+2)*Math.Max(1,Math.Min(6,Math.Floor(space/(size+2))));
        }
        void SetPage(int number)
        {
            page=number;
            for(int i=0;i<4;i++)Btn("Tab"+i).Tag=i==page?"Current":"";
            Get<StackPanel>("General").Visibility=page==0?Yes:No;
            Get<StackPanel>("Look").Visibility=Get<DockPanel>("StyleFooter").Visibility=page==0?No:Yes;
            if(page==0){UpdateKeys();SetStartup();ShowRoots();}
            else appearance.Show(page-1);
            GlassStatus();
            Get<ScrollViewer>("ContentScroll").ScrollToTop();
            motion.Page(Get<ScrollViewer>("ContentScroll"));
        }
    }
}
