using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Lumen
{
    internal static class Test
    {
        static Window win;
        static T Get<T>(string n) where T:class {return (T)win.FindName(n);}
        static void Pump(int ms){
            var frame=new DispatcherFrame();
            var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(ms)};
            timer.Tick+=(s,e)=>{timer.Stop();frame.Continue=false;};
            timer.Start(); Dispatcher.PushFrame(frame);
        }
        static void Check(bool yes,string label){if(!yes)throw new Exception(label);Console.WriteLine("OK "+label);}
        static void Capture(string name){
            Pump(165);
            win.UpdateLayout();
            int w=(int)win.ActualWidth,h=(int)win.ActualHeight;
            var target=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            target.Render(win);
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(target));
            using(var f=File.Create("bin/"+name+".png"))enc.Save(f);
            Console.WriteLine(name+" "+w+"x"+h);
        }
        static void Click(string n){Get<Button>(n).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
        static T Child<T>(DependencyObject root,string caption) where T:DependencyObject {
            if(root is T && System.Windows.Automation.AutomationProperties.GetName(root)==caption)return (T)root;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){
                var found=Child<T>(VisualTreeHelper.GetChild(root,i),caption);
                if(found!=null)return found;
            }
            return null;
        }
        static void Link(string path,string target)
        {
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            try {
                dynamic shortcut=shell.CreateShortcut(path);
                try {shortcut.TargetPath=target;shortcut.Save();}
                finally {System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shortcut);}
            } finally {System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);}
        }
        static void AppFixtures(string work)
        {
            Directory.CreateDirectory(Path.Combine(work,"Lumen"));
            string executable=Path.Combine(work,"Lumen.EXE");
            File.Copy("bin/Lumen.exe",executable);
            Link(Path.Combine(work,"Lumen.lnk"),executable);
            string doc=Path.Combine(work,"Lumen.md");
            File.WriteAllText(doc,"Lumen");
            Link(Path.Combine(work,"Notes.lnk"),doc);
            File.WriteAllText(Path.Combine(work,"Invalid.exe"),"This is not a program.");
            for(int i=0;i<70;i++)File.WriteAllText(Path.Combine(work,"Lum"+i+".x"),"");
        }
        static void CheckApps(TextBox query,ListBox list)
        {
            query.Text="lumen";
            for(int i=0;i<80;i++){
                Pump(50);
                if(list.Items.Count==4 && ((Row)list.Items[0]).AppIcon!=null && ((Row)list.Items[1]).AppIcon!=null)break;
            }
            Capture("apps");
            Check(list.Items.Count==4,"app matches");
            var exe=(Row)list.Items[0];var shortcut=(Row)list.Items[1];
            Check(exe.Data.AppRank==2 && shortcut.Data.AppRank==1 && ((Row)list.Items[2]).Data.IsDirectory,"exe first, shortcut second, folder third");
            Check(exe.AppIcon!=null && exe.AppIcon.IsFrozen && Object.ReferenceEquals(exe.AppIcon,shortcut.AppIcon),"native icon shared by exe and shortcut");
            Check(Child<Image>(list.ItemContainerGenerator.ContainerFromIndex(0),"").Source==exe.AppIcon,"image bound to first result");
            query.Text="lum";Pump(220);
            Check(list.Items.Count==50 && ((Row)list.Items[0]).Data.AppRank==2 && ((Row)list.Items[1]).Data.AppRank==1,"app before top-50 cutoff");
            query.Text="lumen.md";Pump(180);
            Check(((Row)list.SelectedItem).Title=="Lumen.md","explicit document name");
            query.Text="invalid.exe";Pump(180);
            var invalid=(Row)list.SelectedItem;
            Check(invalid.Data.Executable==null && invalid.AppIcon==null && invalid.Kind!=I18n.Get("Program"),"invalid exe receives no boost");
            query.Text="notes.lnk";Pump(180);
            Check(((Row)list.SelectedItem).Data.Executable==null,"document link receives no boost");
            query.Text="lumen";Pump(40);query.Text="проект";Pump(200);
            Check(((Row)list.SelectedItem).Title=="Проект.pdf" && ((Row)list.SelectedItem).AppIcon==null,"no stale icon");
            query.Clear();
        }
        static void CheckAppearance()
        {
            var before=Palette.Load();
            var model=new Palette{Wallpaper="keep.png",Transparency=12};
            Check(model.Animate && !model.HyperGlass,"motion on, screen capture opt-in");
            var panel=Get<StackPanel>("Look");
            // Use an isolated editor and simulated ready state. No desktop capture in the test suite.
            var editor=new AppearanceControls(win,panel,model,()=>model.Apply(win,true),on=>{},note=>{});
            editor.Show(1);Pump(50);
            var toggle=Child<CheckBox>(panel,I18n.Get("HyperGlass"));
            toggle.IsChecked=true;toggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Pump(80);
            Check(model.HyperGlass && ((SolidColorBrush)win.Resources["Panel"]).Color.A==92,"glass surface at default");
            model.Apply(win,false);
            Check(((SolidColorBrush)win.Resources["Panel"]).Color.A==255,"solid until the first frame");
            foreach(var key in new[]{"Frost","Tint","Refraction","Saturation","Surface"})
                Child<Slider>(panel,I18n.Get(key)).Value=80;
            editor.Show(2);Pump(60);
            var animate=Child<CheckBox>(panel,I18n.Get("Animate"));
            animate.IsChecked=false;animate.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            model.Save();
            var saved=Palette.Load();
            Check(!saved.Animate && saved.HyperGlass && saved.Frost==80 && saved.Tint==80 &&
                saved.Refraction==80 && saved.Saturation==80 && saved.Surface==80,"optics and motion persisted");
            editor.Show(1);Pump(80);
            Child<Button>(panel,I18n.Get("ResetGlass")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(model.Frost==52 && model.Tint==50 && model.Refraction==67 && model.Saturation==62 &&
                model.Surface==50 && !model.Animate && model.Wallpaper=="keep.png" && model.Transparency==12,
                "glass reset preserves other settings");
            Capture("hyperglass-controls");
            before.Save();before.Apply(win);
        }
        static void CheckLanguages()
        {
            var picker=Get<ComboBox>("LanguagePicker");
            var query=Get<TextBox>("Query");
            var list=Get<ListBox>("List");
            var dictionary=I18n.Read("en");
            Check(I18n.Resolve("auto",CultureInfo.GetCultureInfo("pt-PT"))=="pt-BR" &&
                I18n.Resolve("auto",CultureInfo.GetCultureInfo("zh-Hans"))=="zh-CN" &&
                I18n.Resolve("auto",CultureInfo.GetCultureInfo("it-IT"))=="en","system language and fallback");
            Check(picker.Items.Count==I18n.Codes.Length,"language picker");
            for(int i=1;i<I18n.Codes.Length;i++){
                string code=I18n.Codes[i];
                var words=I18n.Read(code);
                if(words.Count!=dictionary.Count)throw new Exception("Incomplete language "+code);
                foreach(var pair in dictionary){
                    var value=words[pair.Key];
                    if(value.Contains("{0}")!=pair.Value.Contains("{0}"))throw new Exception(code+" "+pair.Key);
                    String.Format(value,50);
                }
                picker.SelectedIndex=i;Pump(50);
                Check(I18n.Load()==code && I18n.Code==code && (string)Get<Button>("Tab0").Content==words["Search"] &&
                    Get<TextBlock>("Placeholder").Text==words["SearchHint"] &&
                    Get<TextBlock>("Shortcut").Text==I18n.Hotkey(0) && Get<TextBlock>("ComboNote").Text.Contains(I18n.Hotkey(0)),code+" live translation");
                if(code=="en" || code=="de" || code=="ja" || code=="fr")Capture("settings-"+code);
                Click("Tab1");Pump(50);
                if(Child<Button>(Get<StackPanel>("Look"),words["Light"])==null)throw new Exception("Theme page "+code);
                Click("Tab2");Pump(40);
                if(Child<Slider>(Get<StackPanel>("Look"),words["Transparency"])==null ||
                   Child<CheckBox>(Get<StackPanel>("Look"),words["HyperGlass"])==null)throw new Exception("Background page "+code);
                Click("Tab3");Pump(40);
                if(Child<CheckBox>(Get<StackPanel>("Look"),words["Compact"])==null ||
                   Child<CheckBox>(Get<StackPanel>("Look"),words["Animate"])==null)throw new Exception("View page "+code);
                Click("CloseSettings");Pump(125);
                Check(query.Text=="маяк" && list.Items.Count==1 && ((Row)list.SelectedItem).Title=="Проект маяк.png" &&
                    Get<TextBlock>("Heading").Text==words["Results"],code+" query preserved");
                Click("Actions");Pump(30);
                var menu=Get<StackPanel>("ActionMenu");
                var first=(Grid)((Button)menu.Children[0]).Content;
                if(((TextBlock)first.Children[0]).Text!=words["Open"])throw new Exception("Menu "+code);
                Click("Actions");Click("Clear");Pump(35);
                foreach(Row item in list.Items)
                    if(item.Title!=words[item.Data.Name])throw new Exception("Quick access "+code);
                if(code=="en" || code=="ja" || code=="zh-CN")Capture("home-"+code);
                query.Text="маяк";Pump(100);Click("Settings");
            }
            picker.SelectedIndex=0;Pump(80);
            Check(I18n.Load()=="auto" && I18n.Code==I18n.Resolve("auto",CultureInfo.CurrentUICulture),"automatic preference");
            Check((string)picker.SelectionBoxItem==I18n.Get("SystemLanguage"),"automatic label");
            picker.SelectedIndex=Array.IndexOf(I18n.Codes,"ru");
            Click("CloseSettings");Click("Clear");Pump(75);
        }
        [STAThread] static int Main(){
            try {
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
                string work=Path.GetFullPath("bin/.fixtures-"+Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(work);
                Palette.FileName=work+".xml";
                I18n.FileName=work+".lang";
                File.WriteAllText(I18n.FileName,"unsupported");
                Check(I18n.Load()=="auto","invalid language preference");
                File.WriteAllText(I18n.FileName,"ru");
                Host.Roots=new[]{work};Host.Key=0;
                foreach(string file in new[]{"Проект.pdf","Проект Луна.docx","Проект маяк.png","Проект 2026.zip","Копия.pdf","Архив проектов.xlsx","demo.blood","Проекты 2025.txt","Заметки проекта.txt","Просмотр.lnk"}){
                    File.WriteAllText(Path.Combine(work,file),file.EndsWith(".pdf")?"same":file);
                }
                Directory.CreateDirectory(Path.Combine(work,"Проектная работа"));
                AppFixtures(work);
                win=Host.CreateWindow();
                win.Topmost=false;win.ShowActivated=false;win.Left=-12000;win.Top=-10000;
                using(var l=new Launcher(win)){
                    l.Start();l.Prepare(false,900);l.AnimateOpen();win.Show();Pump(400);Capture("home");
                    var q=Get<TextBox>("Query");var list=Get<ListBox>("List");
                    CheckApps(q,list);
                    Check(Row.ShortDirectory(@"C:\example\this-is-a-very-long-path\with-many-parts\projects\design\images").EndsWith(@"design\images"),"parent folder visible");
                    q.Text="проект";Pump(260);Capture("results");
                    Check(list.Items.Count>=6 && ((Row)list.SelectedItem).Title=="Проект.pdf","ranking");
                    Click("Actions");Capture("menu");
                    var actions=Get<StackPanel>("ActionMenu");
                    Check(actions.Children.Count==4,"actions");
                    ((Button)actions.Children[3]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Pump(200);Capture("copies");
                    Check(list.Items.Count==1 && ((Row)list.SelectedItem).Title=="Копия.pdf","copies");
                    Click("Back");Pump(180);Check(list.Items.Count>=6,"back");
                    q.Text="нет такого файла 999999";Pump(150);Capture("empty");Check(list.Items.Count==0,"no hits");
                    Click("Settings");Capture("settings");
                    Click("Tab1");Capture("themes");Click("Tab2");Capture("glass");CheckAppearance();Click("Tab3");Capture("text");
                    Click("CloseSettings");Click("Clear");Pump(180);
                    Check(String.IsNullOrEmpty(q.Text) && list.Items.Count<=4 && win.ActualHeight<320,"compact home");
                    q.Text="маяк";Pump(150);Capture("one");
                    Check(list.Items.Count==1 && win.ActualHeight<265,"small single result");
                    Click("Clear");Click("Settings");Click("Tab1");Pump(170);
                    var panel=Get<StackPanel>("Look");
                    Child<Button>(panel,"Светлая").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(((SolidColorBrush)win.Resources["Ink"]).Color.R<100,"light theme");
                    Click("Tab2");Pump(150);
                    Child<Slider>(panel,"Прозрачность панелей").Value=21;
                    Check(((SolidColorBrush)win.Resources["Panel"]).Color.A==201,"panel transparency");
                    Click("Tab3");Pump(150);
                    Child<Slider>(panel,"Размер текста").Value=16;
                    var compact=Child<CheckBox>(panel,"Компактный режим");
                    compact.IsChecked=true;compact.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                    Click("CloseSettings");Capture("light");
                    Click("Settings");Click("Tab3");Pump(150);
                    var quick=Child<CheckBox>(panel,"Быстрый доступ");
                    quick.IsChecked=false;quick.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                    Click("CloseSettings");Capture("minimal");
                    Check(win.ActualHeight<110 && list.Items.Count==0,"search bar only");
                    q.Text="маяк";Pump(200);Check(list.Items.Count==1,"search after hiding shortcuts");
                    Click("Clear");
                    Pump(400);
                    var saved=Palette.Load();
                    Check(!saved.ShowQuick && saved.Theme==1 && saved.Transparency==21 && saved.TextSize==16 && saved.Compact,"saved style");
                    Click("Settings");Click("Tab1");Click("Restore");Click("CloseSettings");Pump(150);
                    Check(Palette.Load().Theme==2 && Palette.Load().ShowQuick && Host.Key==0 && Host.Roots[0]==work,"reset appearance only");
                    q.Text="маяк";Pump(150);Click("Settings");CheckLanguages();
                    l.Prepare(false,495);win.Width=590;Pump(160);
                    q.Text="проЕкт";Pump(250);
                    Check(list.Items.Count>=6 && win.ActualHeight<=495,"small screen results");
                    Click("Settings");Click("Tab1");Pump(200);
                    Check(win.ActualHeight<=495,"small screen settings");
                    Click("Tab0");Get<ComboBox>("LanguagePicker").SelectedIndex=Array.IndexOf(I18n.Codes,"fr");
                    Capture("narrow-fr");
                    Click("Tab1");Click("Restore");Check(I18n.Load()=="fr","appearance reset preserves language");
                    win.Hide();
                }
                win=Host.CreateWindow();
                using(var reopened=new Launcher(win)){
                    reopened.Prepare(true,900);
                    Check(I18n.Code=="fr" && (string)Get<Button>("Tab0").Content=="Recherche","language survives restart");
                }
                File.Delete(I18n.FileName);File.Delete(Palette.FileName);
                app.Shutdown();
                return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
        }
    }
}
