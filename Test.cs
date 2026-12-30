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
        [STAThread] static int Main(){
            try {
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
                string work=Path.GetFullPath("bin/.fixtures-"+Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(work);
                Palette.FileName=work+".xml";
                Host.Roots=new[]{work};Host.Key=0;
                foreach(string file in new[]{"Проект.pdf","Проект Луна.docx","Проект маяк.png","Проект 2026.zip","Копия.pdf","Архив проектов.xlsx","demo.blood","Проекты 2025.txt","Заметки проекта.txt","Просмотр.lnk"}){
                    File.WriteAllText(Path.Combine(work,file),file.EndsWith(".pdf")?"same":file);
                }
                Directory.CreateDirectory(Path.Combine(work,"Проектная работа"));
                win=Host.CreateWindow();
                win.Topmost=false;win.ShowActivated=false;win.Left=-12000;win.Top=-10000;
                using(var l=new Launcher(win)){
                    l.Start();l.Prepare(false,900);win.Show();Pump(400);Capture("home");
                    var q=Get<TextBox>("Query");var list=Get<ListBox>("List");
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
                    Click("Tab1");Capture("themes");Click("Tab2");Capture("glass");Click("Tab3");Capture("text");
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
                    l.Prepare(false,495);win.Width=590;Pump(160);
                    q.Text="проЕкт";Pump(250);
                    Check(list.Items.Count>=6 && win.ActualHeight<=495,"small screen results");
                    Click("Settings");Click("Tab1");Pump(200);
                    Check(win.ActualHeight<=495,"small screen settings");
                    File.Delete(Palette.FileName);
                    win.Hide();
                }
                app.Shutdown();
                return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
        }
    }
}
