using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;
using System.Linq;
using System.Collections.Generic;
using Forms = System.Windows.Forms;

namespace Lumen
{
    internal sealed class Row : System.ComponentModel.INotifyPropertyChanged
    {
        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
        public ImageSource AppIcon {get;private set;}
        internal void SetIcon(ImageSource bitmap)
        {
            AppIcon=bitmap;
            var changed=PropertyChanged;
            if(changed!=null)changed(this,new System.ComponentModel.PropertyChangedEventArgs("AppIcon"));
        }
        public Entry Data {get;private set;}
        public string Title {get;private set;}
        public string FullPath {get{return Data.Path;}}
        public string Subtitle {get;private set;}
        public Visibility SubVisible {get{return String.IsNullOrEmpty(Subtitle)?Visibility.Collapsed:Visibility.Visible;}}
        public string Kind {get;private set;}
        public Brush IconBrush {get;private set;}
        public Geometry Drawing {get;private set;}
        static readonly string Home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)+"\\";
        public static string Pretty(string path)
        {
            if(String.IsNullOrEmpty(path))return "";
            if(path.StartsWith(Home,StringComparison.OrdinalIgnoreCase)) return "~\\"+path.Substring(Home.Length);
            return path;
        }
        internal static string ShortDirectory(string path)
        {
            string value=Pretty(path);
            if(value.Length<=55)return value;
            int root=value.IndexOf('\\');
            int last=value.LastIndexOf('\\');
            if(root<0 || last<=root)return value;
            int start=last;
            while(start>root) {
                int previous=value.LastIndexOf('\\',start-1);
                if(previous<=root || root+2+value.Length-previous>55)break;
                start=previous;
            }
            return value.Substring(0,root+1)+"…"+value.Substring(start);
        }
        public Row(Entry entry,bool quick,Window win,Palette look)
        {
            Data=entry;
            Title=quick?I18n.Get(entry.Name):entry.Name;
            string icon="docs",color="#91BDFA";
            if(entry.IsDirectory){
                Kind=quick?"":I18n.Get("Folder");
                icon="folder";
                if(quick)switch(entry.Name){
                    case "Downloads":icon="downloads";color="#60CCFD";break;
                    case "Desktop":icon="desktop";color="#BBA3F3";break;
                    case "Documents":icon="docs";color="#73D8C1";break;
                    case "Pictures":icon="photos";color="#FF9CC0";break;
                }
            } else {
                string ext=Path.GetExtension(entry.Path).ToLowerInvariant();
                Kind=Size(entry.Bytes);
                switch(ext){
                    case ".exe":case ".appref-ms":
                        if(entry.Executable!=null || ext==".appref-ms"){
                            icon="apps";color="#B3A1FF";Kind=I18n.Get("Program");
                        }
                        break;
                    case ".lnk":icon="apps";color="#B3A1FF";Kind=I18n.Get("Shortcut");break;
                    case ".png":case ".jpg":case ".jpeg":case ".gif":case ".webp":case ".avif":case ".svg":case ".heic":icon="photos";color="#FF9CC0";break;
                    case ".zip":case ".rar":case ".7z":case ".tar":case ".gz":icon="archive";color="#FFC36F";break;
                    case ".pdf":color="#FF978B";break;
                    case ".xlsx":case ".xls":case ".csv":icon="table";color="#78DEBA";break;
                    case ".mp3":case ".flac":case ".wav":case ".m4a":icon="music";color="#FFC090";break;
                    case ".mp4":case ".avi":case ".mkv":case ".mov":icon="movies";color="#E4A5FF";break;
                    case ".blood":case ".py":case ".cs":case ".ts":case ".js":case ".json":case ".html":icon="code";color="#80DCC7";break;
                }
            }
            if(!quick)Subtitle=ShortDirectory(Path.GetDirectoryName(entry.Path));
            Drawing=(Geometry)win.Resources["geom_"+icon];
            IconBrush=(Brush)win.Resources["Accent"];
            if(look.ColorIcons) {
                var rgb=(Color)ColorConverter.ConvertFromString(color);
                if(((SolidColorBrush)win.Resources["Ink"]).Color.R<110)
                    rgb=Color.FromRgb((byte)(rgb.R*.50),(byte)(rgb.G*.50),(byte)(rgb.B*.50));
                IconBrush=new SolidColorBrush(rgb);
                IconBrush.Freeze();
            }
        }
        static string Size(long bytes)
        {
            string[] u={"Bytes","KB","MB","GB","TB"};
            double n=bytes; int i=0;
            while(n>=1024 && i<u.Length-1){n/=1024;i++;}
            return n.ToString(i==0?"0":"0.#",I18n.Culture)+" "+I18n.Get(u[i]);
        }
    }

    internal sealed partial class Launcher : IDisposable
    {
        readonly Window win;
        readonly TextBox query;
        readonly ListBox list;
        readonly DispatcherTimer delay, notice;
        readonly Border options;
        readonly StackPanel main;
        readonly Grid overlay;
        readonly TextBlock status;
        readonly AppIcons icons=new AppIcons();
        readonly Motion motion;
        readonly HyperGlass glass;
        Snapshot data=new Snapshot();
        Catalog catalog;
        Entry[] quick;
        CancellationTokenSource copies;
        bool duplicateView,indexing,discarded,preparing,paused;
        int progress, revision;
        bool? openWhenReady;
        public bool BusyDialog {get;private set;}
        const Visibility Yes=Visibility.Visible, No=Visibility.Collapsed;
        T Get<T>(string name) where T:class {return (T)win.FindName(name);}
        Button Btn(string name){return Get<Button>(name);}
        TextBlock Text(string name){return Get<TextBlock>(name);}
        Row Current { get{return list.SelectedItem as Row;} }
        bool IsQuick {get{return !duplicateView && String.IsNullOrWhiteSpace(query.Text);}}
        void Wire(string name,Action action){ Btn(name).Click+=(s,e)=>action(); }

        internal Launcher(Window window)
        {
            win=window;
            query=Get<TextBox>("Query");list=Get<ListBox>("List");status=Text("Status");
            options=Get<Border>("SettingsPane");main=Get<StackPanel>("Main");overlay=Get<Grid>("Overlay");
            delay=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(30)};
            delay.Tick+=(s,e)=>{delay.Stop();Find();};
            notice=new DispatcherTimer {Interval=TimeSpan.FromSeconds(2.6)};
            notice.Tick+=(s,e)=>{notice.Stop();SetStatus();};
            query.TextChanged+=(s,e)=>{
                Text("Placeholder").Visibility=query.Text.Length==0?Yes:No;
                Btn("Clear").Visibility=query.Text.Length==0?No:Yes;
                Text("Shortcut").Visibility=query.Text.Length==0?Yes:No;
                if(preparing)return;
                icons.Cancel();
                CancelCopies(); Menu(false); revision++; delay.Stop();openWhenReady=null;
                if(IsQuick)Find();else {paused=true;delay.Start();}
            };
            win.PreviewKeyDown+=OnKey;
            overlay.MouseDown+=(s,e)=>{if(e.OriginalSource==overlay){e.Handled=true;Menu(false);}};
            Wire("Clear",()=>{query.Clear();Focus();});
            Wire("Open",()=>Open(false)); Wire("Actions",()=>Menu(overlay.Visibility!=Yes));
            Wire("Back",Back); Wire("Settings",()=>Options(true));Wire("CloseSettings",()=>Options(false));
            Wire("Quit",Host.Quit);
            Wire("Refresh",()=>{Start();Text("OptionsStatus").Text=I18n.Get("Refreshing");});
            Wire("Add",ChooseRoot);
            Get<CheckBox>("Startup").Click+=(s,e)=>{try {Host.Startup=Get<CheckBox>("Startup").IsChecked==true;} catch(Exception){Text("OptionsStatus").Text=I18n.Get("StartupError"); }SetStartup();};
            for(int i=0;i<3;i++){int key=i;Wire(KeyButton(i),()=>SetKey(key));}
            quick=Shortcuts();
            motion=new Motion(win);
            glass=new HyperGlass(win,RefreshGlass);
            SetupView();
        }
        static Entry[] Shortcuts()
        {
            var items=new List<Entry>();
            var paths=Catalog.DefaultRoots();
            var common=Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
            var user=Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            var names=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(var pair in new[]{
                new{F=Environment.SpecialFolder.DesktopDirectory,N="Desktop"},new{F=Environment.SpecialFolder.MyDocuments,N="Documents"},
                new{F=Environment.SpecialFolder.MyPictures,N="Pictures"},new{F=Environment.SpecialFolder.MyMusic,N="Music"},
                new{F=Environment.SpecialFolder.MyVideos,N="Videos"}}) {
                var dir=Environment.GetFolderPath(pair.F);
                if(dir!="")names[dir]=pair.N;
            }
            foreach(string path in paths){
                if(path==common || path==user || !Directory.Exists(path))continue;
                string display;
                if(!names.TryGetValue(path,out display)) display="Downloads";
                items.Add(new Entry{Path=path,Name=display,IsDirectory=true});
            }
            return items.OrderBy(x=>x.Name=="Downloads"?0:1).Take(4).ToArray();
        }
        internal void Start()
        {
            if(catalog!=null)catalog.Dispose();
            indexing=true;progress=0;
            var next=new Catalog(Host.Roots);catalog=next;
            next.Start((snapshot,working)=>Post(()=>{
                if(discarded || catalog!=next)return;
                data=snapshot;indexing=working;progress=data.Items.Length;SetStatus();
                if(win.IsVisible && !IsQuick && !duplicateView && overlay.Visibility!=Yes && options.Visibility!=Yes)Find();
            }),count=>Post(()=>{if(catalog==next){progress=count;SetStatus();}}));
        }
        void Post(Action action){if(!win.Dispatcher.HasShutdownStarted) win.Dispatcher.BeginInvoke(action);}
        void SetStatus()
        {
            string caption=I18n.Get(indexing?"Indexing":"Indexed")+"  ·  "+progress.ToString("N0",I18n.Culture);
            if(!notice.IsEnabled){
                status.Text=caption;
                Text("LookNotice").Text="";
                Text("Meta").Text=Text("Meta").Tag as string ?? "";
            }
            Text("OptionsStatus").Text=caption+"     ·     "+I18n.Get("ExcludeNote");
        }
        void Say(string s){
            notice.Stop();status.Text=s;Text("LookNotice").Text=s;
            if(IsQuick || !look.ShowStatus)Text("Meta").Text=s;
            notice.Start();
        }
        internal void AnimateOpen(){motion.Show();}
        internal void Prepare(bool settings,double height)
        {
            availableHeight=Math.Max(230,Math.Min(562,height-4));
            Reset(); Options(settings);
        }
        internal void Reset()
        {
            icons.Cancel();
            delay.Stop();notice.Stop();preparing=true;CancelCopies();revision++;openWhenReady=null;
            overlay.Visibility=No; options.Visibility=No; main.Visibility=Yes;query.Clear();
            list.ItemsSource=null;preparing=false;paused=false;
            SavePending();
        }
        internal void Focus()
        {
            if(options.Visibility==Yes) {Btn("CloseSettings").Focus();return;}
            if(overlay.Visibility==Yes)return;
            query.Focus();Keyboard.Focus(query);
        }
        void Options(bool show)
        {
            icons.Cancel();
            Menu(false); CancelCopies();revision++;delay.Stop();openWhenReady=null;
            main.Visibility=show?No:Yes;
            options.Visibility=show?Yes:No;
            ApplyView();
            if(show)SetPage(0);
            else { SavePending(); Find(); if(win.IsVisible)motion.Show(); }
            SetStatus();Focus();
        }
        void ShowRows(Entry[] items,string label,string meta,string empty,string help,bool shortcuts)
        {
            LayoutRows(shortcuts,items.Length);
            string selected=Current==null?null:Current.Data.Path;
            bool keep=String.Equals(Text("Heading").Tag as string,query.Text,StringComparison.Ordinal) && !duplicateView;
            Text("Heading").Tag=query.Text;
            var rows=items.Take(50).Select(x=>new Row(x,shortcuts,win,look)).ToArray();
            list.ItemsSource=rows; list.Visibility=rows.Length>0?Yes:No;
            Get<StackPanel>("Empty").Visibility=rows.Length>0?No:Yes;
            Text("Heading").Text=label;Text("Heading").ToolTip=label;Text("Meta").Tag=Text("Meta").Text=meta;
            Text("EmptyTitle").Text=empty;Text("EmptyHelp").Text=help;
            Btn("Open").IsEnabled=Btn("Actions").IsEnabled=rows.Length>0;
            Btn("Back").Visibility=duplicateView?Yes:No;
            if(rows.Length>0){
                int pos=keep?Array.FindIndex(rows,r=>r.Data.Path==selected):-1;
                list.SelectedIndex=Math.Max(0,pos);list.ScrollIntoView(list.SelectedItem);
            }
            paused=false;
            icons.Populate(rows);
            motion.Results(list,shortcuts);
        }
        async void Find()
        {
            if(discarded || duplicateView || options.Visibility==Yes)return;
            delay.Stop();
            int id=++revision;
            if(IsQuick) {
                ShowRows(look.ShowQuick?quick:new Entry[0],I18n.Get("QuickAccess"),"","","",true);
                return;
            }
            string text=query.Text;
            Snapshot snap=data;
            paused=true;
            try {
                Entry[] hits=await Task.Run(()=>Search.Find(snap,text));
                if(discarded || id!=revision)return;
                ShowRows(hits,I18n.Get("Results"),hits.Length>50?I18n.Get("Top50"):hits.Length.ToString(),
                    indexing?I18n.Get("Searching"):I18n.Get("NoMatches"),
                    indexing?I18n.Get("IndexingHelp"):I18n.Get("SearchHelp"),false);
                bool? open=openWhenReady;
                openWhenReady=null;
                if(open.HasValue && hits.Length!=0 && win.IsActive)Open(open.Value);
            } catch(Exception) {
                if(id==revision) {openWhenReady=null;ShowRows(new Entry[0],I18n.Get("Search"),"",I18n.Get("SearchUnavailable"),I18n.Get("CheckDll"),false);}
            }
        }
        void CancelCopies()
        {
            if(copies!=null){copies.Cancel(); copies=null;}
            duplicateView=false;Btn("Back").Visibility=No;
        }
        void Back(){CancelCopies();Find();Focus();}
        async void Duplicates()
        {
            if(paused || Current==null || Current.Data.IsDirectory)return;
            Entry original=Current.Data;
            Snapshot snap=data; int id=++revision;
            CancelCopies(); duplicateView=true;
            copies=new CancellationTokenSource();
            var local=copies;
            var token=local.Token;
            string header=I18n.Get("Copies")+"  ·  "+original.Name;
            ShowRows(new Entry[0],header,"",I18n.Get("Comparing"),I18n.Get("CancelCompare"),false);
            try {
                var matches=await Task.Run(()=>Catalog.FindCopies(snap,original,token));
                if(discarded || id!=revision || token.IsCancellationRequested)return;
                ShowRows(matches,header,matches.Length>50?I18n.Format("CountOf",matches.Length):matches.Length.ToString(),
                  I18n.Get("NoCopies"),indexing?I18n.Get("RetryLater"):I18n.Get("FilesChecked"),false);
            } catch(OperationCanceledException){} catch(Exception){
                if(id==revision)ShowRows(new Entry[0],header,"",I18n.Get("CompareError"),I18n.Get("CheckFile"),false);
            } finally { if(copies==local)copies=null;local.Dispose(); }
        }
        void Open(bool reveal)
        {
            if(Current==null || paused)return;
            var f=Current.Data;
            if(!File.Exists(f.Path)&&!Directory.Exists(f.Path)){Say(I18n.Get("Moved"));return;}
            try {
                var info=reveal?new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"/select,\""+f.Path+"\""):
                    new ProcessStartInfo(f.Path);
                info.UseShellExecute=true;
                Process.Start(info);Host.Hide();
            } catch(Exception) {Say(I18n.Get("OpenError"));}
        }
        void Copy()
        {
            if(Current==null || paused)return;
            try {Clipboard.SetText(Current.Data.Path);Say(I18n.Get("Copied"));}
            catch(Exception){Say(I18n.Get("ClipboardBusy"));}
        }
        void ActionItem(string title,string shortcut,Action activate)
        {
            var panel=Get<StackPanel>("ActionMenu");
            var grid=new Grid { Width=282 };
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
            grid.Children.Add(new TextBlock{Text=title,FontSize=14,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,10,0)});
            var keyText=new TextBlock{Text=shortcut,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,FontSize=12};
            Grid.SetColumn(keyText,1);keyText.SetResourceReference(TextBlock.ForegroundProperty,"Muted");grid.Children.Add(keyText);
            var button=new Button{Content=grid,Padding=new Thickness(9,8,9,8)};
            button.Click+=(s,e)=>{Menu(false);activate();};
            panel.Children.Add(button);
        }
        void Menu(bool show)
        {
            if(!show){
                if(overlay.Visibility==Yes){overlay.Visibility=No;Focus();}
                return;
            }
            if(Current==null || paused)return;
            var panel=Get<StackPanel>("ActionMenu");panel.Children.Clear();
            ActionItem(I18n.Get("Open"),"Enter",()=>Open(false));
            ActionItem(I18n.Get("Reveal"),"Ctrl + Enter",()=>Open(true));
            ActionItem(I18n.Get("CopyPath"),"Ctrl + Shift + C",Copy);
            if(!Current.Data.IsDirectory && !duplicateView)ActionItem(I18n.Get("FindCopies"),"Ctrl + D",Duplicates);
            overlay.Visibility=Yes;((Button)panel.Children[0]).Focus();
        }
        void OnKey(object sender,KeyEventArgs e)
        {
            var key=e.Key==Key.System?e.SystemKey:e.Key;
            bool ctrl=(Keyboard.Modifiers&ModifierKeys.Control)!=0;
            bool shift=(Keyboard.Modifiers&ModifierKeys.Shift)!=0;
            if(options.Visibility==Yes && Get<ComboBox>("LanguagePicker").IsDropDownOpen)return;
            if(key==Key.Escape){
                e.Handled=true;
                if(overlay.Visibility==Yes)Menu(false);
                else if(options.Visibility==Yes)Options(false);
                else if(duplicateView)Back();
                else Host.Hide();
                return;
            }
            if(ctrl && key==Key.OemComma){e.Handled=true;Options(options.Visibility!=Yes);return;}
            if(options.Visibility==Yes)return;
            if(ctrl && key==Key.K){e.Handled=true;Menu(overlay.Visibility==No);return;}
            if(overlay.Visibility==Yes){
                if(key==Key.Down || key==Key.Up){
                    e.Handled=true;var buttons=Get<StackPanel>("ActionMenu").Children;
                    int i=buttons.IndexOf(Keyboard.FocusedElement as UIElement);
                    buttons[(i+(key==Key.Up?-1:1)+buttons.Count)%buttons.Count].Focus();
                }
                if(!ctrl)return;
                Menu(false);
            }
            if(ctrl && key==Key.D){e.Handled=true;Duplicates();}
            else if(ctrl && shift && key==Key.C){e.Handled=true;Copy();}
            else if(key==Key.Enter){
                if(Keyboard.FocusedElement is Button && !ctrl)return;
                e.Handled=true;
                if(paused && !duplicateView) {openWhenReady=ctrl; if(delay.IsEnabled)Find();}
                else Open(ctrl);
            }
            else if(key==Key.Up || key==Key.Down || key==Key.PageUp || key==Key.PageDown){
                e.Handled=true;int n=list.Items.Count;if(n==0)return;
                int delta=key==Key.Up?-1:key==Key.Down?1:key==Key.PageUp?-5:5;
                int pos=list.SelectedIndex+delta;
                list.SelectedIndex=Math.Abs(delta)==1?(pos+n)%n:Math.Max(0,Math.Min(n-1,pos));
                list.ScrollIntoView(list.SelectedItem);Focus();
            } else if(ctrl && key==Key.L){e.Handled=true;Focus();query.SelectAll();}
        }
        string KeyButton(int i){return new[]{"AltSpace","CtrlAltSpace","CtrlShiftSpace"}[i];}
        void UpdateKeys()
        {
            for(int i=0;i<3;i++){
                var button=Btn(KeyButton(i));button.SetResourceReference(Control.BackgroundProperty,i==Host.Key?"Accent":"Selected");
                button.SetResourceReference(Control.ForegroundProperty,i==Host.Key?"Inverse":"Ink");
            }
            Text("ComboNote").Text=Host.Key<0?I18n.Get("HotkeysBusy"):
              I18n.Format(Host.Key==0?"OverrideNote":"ToggleNote",I18n.Hotkey(Host.Key));
        }
        void SetKey(int i)
        {
            if(!Host.Bind(i)){Text("ComboNote").Text=I18n.Get("HotkeyBusy");return;}
            UpdateKeys();Save();
        }
        void SetStartup()
        {
            Get<CheckBox>("Startup").IsChecked=Host.Startup;
        }
        void Save()
        {
            try{Host.Save();}catch(Exception){Text("OptionsStatus").Text=I18n.Get("SaveError");}
        }
        void ShowRoots()
        {
            var panel=Get<StackPanel>("Roots");
            panel.Children.Clear();
            if(Host.Roots.Length==0)panel.Children.Add(new TextBlock{Text=I18n.Get("FirstFolder"),Margin=new Thickness(5,14,0,14)});
            foreach(string path in Host.Roots){
                string captured=path;
                var grid=new Grid{Height=34};
                var label=new TextBlock{ Text=Row.Pretty(path),ToolTip=path,VerticalAlignment=VerticalAlignment.Center,
                    FontSize=13,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(5,0,44,0),};
                label.SetResourceReference(TextBlock.ForegroundProperty,"Ink");
                grid.Children.Add(label);
                var remove=new Button { Content="\uE711",Style=(Style)win.Resources["icon"],FontSize=12,Height=29,HorizontalAlignment=HorizontalAlignment.Right,ToolTip=I18n.Get("Exclude") };
                remove.Click+=(s,e)=>{Host.Roots=Host.Roots.Where(p=>p!=captured).ToArray();ChangedRoots();};
                grid.Children.Add(remove);panel.Children.Add(grid);
            }
        }
        void ChangedRoots(){ShowRoots();Start();Save();}
        void ChooseRoot()
        {
            BusyDialog=true;
            try {
                using(var dialog=new Forms.FolderBrowserDialog{Description=I18n.Get("PickFolder"),ShowNewFolderButton=false}) {
                    if(dialog.ShowDialog(new Owner(win))!=Forms.DialogResult.OK)return;
                    string path=Path.GetFullPath(dialog.SelectedPath);
                    if(path.StartsWith(@"\\") || new DriveInfo(Path.GetPathRoot(path)).DriveType==DriveType.Network){
                        Text("OptionsStatus").Text=I18n.Get("LocalOnly");return;
                    }
                    if(Host.Roots.Any(p=>String.Equals(p,path,StringComparison.OrdinalIgnoreCase)))return;
                    Host.Roots=Host.Roots.Concat(new[]{path}).ToArray();ChangedRoots();
                    Get<ScrollViewer>("ContentScroll").ScrollToBottom();
                }
            } catch(Exception){Text("OptionsStatus").Text=I18n.Get("AddError");}
            finally {BusyDialog=false;win.Activate();}
        }
        sealed class Owner:Forms.IWin32Window {
            public IntPtr Handle{get;private set;}
            public Owner(Window w){Handle=new System.Windows.Interop.WindowInteropHelper(w).Handle;}
        }
        public void Dispose()
        {
            glass.Dispose();
            motion.Dispose();
            icons.Cancel();
            SavePending();discarded=true;delay.Stop();notice.Stop();revision++;
            if(catalog!=null) catalog.Dispose();CancelCopies();
        }
    }
}
