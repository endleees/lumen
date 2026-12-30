using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using Forms = System.Windows.Forms;
using Path = System.IO.Path;

namespace Lumen
{
    // The host owns the settings object and persists it. All changes here are live.
    internal sealed class AppearanceControls
    {
        readonly Window win;
        readonly StackPanel container;
        readonly Palette model;
        readonly Action changed;
        readonly Action<bool> modal;
        readonly Action<string> alert;

        internal AppearanceControls(Window win, StackPanel container, Palette model,
            Action changed, Action<bool> modal, Action<string> alert)
        {
            this.win = win;
            this.container = container;
            this.model = model;
            this.changed = changed;
            this.modal = modal;
            this.alert = alert;
        }

        internal void Show(int tab)
        {
            container.Children.Clear();
            switch (tab) {
                case 1: BackgroundPage(); break;
                case 2: Typography(); break;
                default: Themes(); break;
            }
        }

        static TextBlock Label(string text, bool muted = false)
        {
            var label = new TextBlock { Text = text, FontSize = muted ? 12 : 14,
                VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
            label.SetResourceReference(TextBlock.ForegroundProperty, muted ? "Muted" : "Ink");
            return label;
        }

        static StackPanel Horizontal()
        {
            return new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        }

        void Card(UIElement content, StackPanel parent = null)
        {
            var border = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
                Padding = new Thickness(14,10,14,10), Margin = new Thickness(0,0,0,6), Child = content };
            border.SetResourceReference(Border.BackgroundProperty, "Card");
            border.SetResourceReference(Border.BorderBrushProperty, "Line");
            (parent ?? container).Children.Add(border);
        }

        static Grid Setting(string caption, FrameworkElement control, string detail = null)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,0,12,0) };
            text.Children.Add(Label(caption));
            if (!String.IsNullOrEmpty(detail)) {
                var note = Label(detail, true);
                note.Margin = new Thickness(0,4,0,0);
                text.Children.Add(note);
            }
            grid.Children.Add(text);
            Grid.SetColumn(control,1);
            control.VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(control);
            return grid;
        }

        void Toggle(string caption, bool value, Action<bool> write, string detail = null)
        {
            var line = Horizontal();
            var state = Label(value ? I18n.Get("On") : I18n.Get("Off"), true);
            state.Margin = new Thickness(0,0,10,0);
            var check = new CheckBox { Style = (Style)win.Resources["Switch"], IsChecked = value, Cursor = Cursors.Hand };
            AutomationProperties.SetName(check, caption);
            check.Click += (s,e) => {
                bool enabled = check.IsChecked == true;
                write(enabled);
                state.Text = enabled ? I18n.Get("On") : I18n.Get("Off");
                changed();
            };
            line.Children.Add(state);
            line.Children.Add(check);
            Card(Setting(caption,line,detail));
        }

        // Stretch the entire preview inside the button, including at the narrowest window size.
        static readonly ControlTemplate ChoiceTemplate = (ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>
 <Border Name='Chrome' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='6'
         BorderBrush='{TemplateBinding BorderBrush}' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'>
   <ContentPresenter VerticalAlignment='Center' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'/>
 </Border>
 <ControlTemplate.Triggers>
   <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Chrome' Property='Background' Value='{DynamicResource Hover}'/></Trigger>
   <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Chrome' Property='BorderBrush' Value='{DynamicResource Accent}'/></Trigger>
   <Trigger Property='IsPressed' Value='True'><Setter TargetName='Chrome' Property='Opacity' Value='.67'/></Trigger>
   <Trigger Property='IsEnabled' Value='False'><Setter TargetName='Chrome' Property='Opacity' Value='.4'/></Trigger>
 </ControlTemplate.Triggers>
</ControlTemplate>");

        static Button Choice(string name, Action click, bool preview = false)
        {
            var b = new Button { Content = name, Padding = preview ? new Thickness(5) : new Thickness(10,6,10,6),
                BorderThickness = new Thickness(1), Template = ChoiceTemplate, Cursor = Cursors.Hand, FontSize = 13,
                HorizontalContentAlignment = preview ? HorizontalAlignment.Stretch : HorizontalAlignment.Center };
            b.SetResourceReference(Control.ForegroundProperty,"Ink");
            b.SetResourceReference(Control.BackgroundProperty,"Selected");
            b.SetResourceReference(Control.BorderBrushProperty,"Line");
            AutomationProperties.SetName(b,name);
            b.Click += (s,e) => click();
            return b;
        }

        static void Mark(Button button, bool selected)
        {
            button.SetResourceReference(Control.BorderBrushProperty,selected ? "Accent" : "Line");
            button.SetResourceReference(Control.BackgroundProperty,selected ? "Selected" : "Card");
            AutomationProperties.SetItemStatus(button,selected ? I18n.Get("Selected") : "");
        }

        static SolidColorBrush Paint(string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        static Border PreviewPane(bool light, bool oled, int side)
        {
            var bars = new StackPanel { Margin = new Thickness(7,8,7,0) };
            for (int i=0; i<3; i++) {
                bars.Children.Add(new Border { Background = light ? Brushes.Black : Brushes.White,
                    Opacity = i == 0 ? .9 : .5, Height = i == 0 ? 5 : 3, CornerRadius = new CornerRadius(1.5),
                    Margin = new Thickness(0,0,i == 0 ? 17 : i == 1 ? 0 : 10, i == 0 ? 9 : 6) });
            }
            var preview = new Grid();
            preview.Children.Add(bars);
            var dot = new Ellipse { Width = 7, Height = 7, HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0,0,7,6) };
            dot.SetResourceReference(Shape.FillProperty,"Accent");
            preview.Children.Add(dot);
            return new Border { Child = preview,
                Background = light ? Paint("#F4F4F4") : oled ? Brushes.Black : Paint("#202020"),
                CornerRadius = side == 0 ? new CornerRadius(4,0,0,4) : side == 1 ? new CornerRadius(0,4,4,0) : new CornerRadius(4) };
        }

        void Themes()
        {
            var section = new StackPanel();
            section.Children.Add(Label(I18n.Get("Theme")));
            string[] labels = { I18n.Get("System"), I18n.Get("Light"), I18n.Get("Dark"), I18n.Get("Oled") };
            var options = new UniformGrid { Columns = 4, Margin = new Thickness(-4,10,-4,1) };
            var buttons = new Button[4];
            var indicators = new Border[4];
            Action select = delegate {
                for (int j=0; j<4; j++) {
                    Mark(buttons[j],model.Theme==j);
                    indicators[j].Visibility = model.Theme==j ? Visibility.Visible : Visibility.Collapsed;
                }
            };
            for (int i=0; i<4; i++) {
                int n=i;
                var button = Choice(labels[i],()=>{model.Theme=n;model.Background="";select();changed();},true);
                button.Margin = new Thickness(4,0,4,0);
                var box = new StackPanel();
                var view = new Grid { Height = 62 };
                if(i==0) {
                    var halves = new UniformGrid { Columns = 2 };
                    halves.Children.Add(PreviewPane(true,false,0));
                    halves.Children.Add(PreviewPane(false,false,1));
                    view.Children.Add(halves);
                } else view.Children.Add(PreviewPane(i==1,i==3,-1));
                var check = new TextBlock { Text = "\uE73E", FontFamily = new FontFamily("Segoe MDL2 Assets"),
                    FontSize = 10, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                check.SetResourceReference(TextBlock.ForegroundProperty,"Inverse");
                var badge = new Border { Width=17,Height=17,HorizontalAlignment=HorizontalAlignment.Right,
                    VerticalAlignment=VerticalAlignment.Top,CornerRadius=new CornerRadius(9),Margin=new Thickness(0,-2,-2,0),Child=check };
                badge.SetResourceReference(Border.BackgroundProperty,"Accent");
                view.Children.Add(badge);
                indicators[i] = badge;
                box.Children.Add(view);
                var caption = Label(labels[i]);
                caption.TextAlignment=TextAlignment.Center;
                caption.FontSize=12;
                caption.Margin=new Thickness(0,5,0,1);
                box.Children.Add(caption);
                button.Content=box;
                buttons[i]=button;
                options.Children.Add(button);
            }
            select();
            section.Children.Add(options);
            Card(section);
            AccentPicker();
            Toggle(I18n.Get("TintHeader"),model.TintHeader,x=>model.TintHeader=x);
            Toggle(I18n.Get("ColorIcons"),model.ColorIcons,x=>model.ColorIcons=x);
        }

        void AccentPicker()
        {
            var panel = new StackPanel();
            panel.Children.Add(Label(I18n.Get("Accent")));
            var colors = new WrapPanel { Margin = new Thickness(0,8,0,0) };
            string[] shades = { "#4CC2FF","#0078D4","#9667CE","#E3008C","#F03B43","#FA6711","#FFBA08","#15975A","#00B7C3","#72848D" };
            string[] names = { I18n.Get("SkyBlue"),I18n.Get("Blue"),I18n.Get("Purple"),I18n.Get("Pink"),I18n.Get("Red"),I18n.Get("Orange"),I18n.Get("Yellow"),I18n.Get("Green"),I18n.Get("Teal"),I18n.Get("Gray") };
            var circles = new Button[shades.Length];
            Button system=null,custom=null;
            Action update = delegate {
                bool customColor=model.Accent!="system";
                Mark(system,!customColor);
                for (int i=0; i<shades.Length;i++) {
                    bool active = String.Equals(shades[i],model.Accent,StringComparison.OrdinalIgnoreCase);
                    if(active)customColor=false;
                    if(active)circles[i].SetResourceReference(Control.BorderBrushProperty,"Ink");
                    else circles[i].BorderBrush=Brushes.Transparent;
                    AutomationProperties.SetItemStatus(circles[i],active?I18n.Get("Selected"):"");
                }
                Mark(custom,customColor);
                custom.Content=customColor ? model.Accent : I18n.Get("CustomColor");
            };
            system=Choice("Windows",()=>{model.Accent="system";update();changed();});
            system.Margin=new Thickness(0,2,6,2);
            colors.Children.Add(system);
            for(int i=0;i<shades.Length;i++) {
                int n=i;
                var button=Choice(names[i],()=>{model.Accent=shades[n];update();changed();});
                button.Width=27;button.Height=27;button.Margin=new Thickness(1,4,1,4);
                button.Padding=new Thickness(1);button.Background=Brushes.Transparent;
                button.Content=new Ellipse{Width=21,Height=21,Fill=Paint(shades[i])};
                button.ToolTip=names[i]+"  "+shades[i];
                circles[i]=button;
                colors.Children.Add(button);
            }
            custom=Choice(I18n.Get("CustomColor"),()=>PickColor("Accent",color=>{model.Accent=color;update();changed();}));
            custom.Margin=new Thickness(6,2,0,2);
            colors.Children.Add(custom);
            panel.Children.Add(colors);
            update();
            Card(panel);
        }

        sealed class Owner : Forms.IWin32Window
        {
            public IntPtr Handle { get; private set; }
            public Owner(Window window) { Handle = new WindowInteropHelper(window).Handle; }
        }

        void PickColor(string resource, Action<string> picked)
        {
            modal(true);
            try {
                using(var dialog=new Forms.ColorDialog { FullOpen=true, AnyColor=true }) {
                    var current=win.TryFindResource(resource) as SolidColorBrush;
                    if(current!=null) {
                        var c=current.Color;
                        dialog.Color=System.Drawing.Color.FromArgb(c.R,c.G,c.B);
                    }
                    if(dialog.ShowDialog(new Owner(win))==Forms.DialogResult.OK)
                        picked("#"+(dialog.Color.ToArgb() & 0xFFFFFF).ToString("X6",CultureInfo.InvariantCulture));
                }
            } catch(Exception) { alert(I18n.Get("ColorError")); }
            finally { modal(false); }
        }

        void PickWallpaper(Action<string> picked)
        {
            modal(true);
            try {
                var open=new Microsoft.Win32.OpenFileDialog {
                    Title=I18n.Get("PickImage"),
                    Filter=I18n.Get("Images")+"|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tiff;*.tif",
                    CheckFileExists=true,Multiselect=false
                };
                if(open.ShowDialog(win)!=true)return;
                string path=Path.GetFullPath(open.FileName);
                if(path.StartsWith(@"\\",StringComparison.Ordinal) || new DriveInfo(Path.GetPathRoot(path)).DriveType==DriveType.Network){
                    alert(I18n.Get("LocalImage"));return;
                }
                using(var stream=File.OpenRead(path)) {
                    var source=System.Windows.Media.Imaging.BitmapDecoder.Create(stream,
                        System.Windows.Media.Imaging.BitmapCreateOptions.DelayCreation,
                        System.Windows.Media.Imaging.BitmapCacheOption.None);
                    if(source.Frames.Count==0) throw new InvalidDataException();
                }
                picked(path);
            } catch(Exception) { alert(I18n.Get("ImageError")); }
            finally { modal(false); }
        }

        static readonly ControlTemplate SliderTemplate=(ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'>
 <Grid Height='28' Background='Transparent'>
  <Track x:Name='PART_Track' Orientation='Horizontal'>
   <Track.DecreaseRepeatButton>
    <RepeatButton Command='Slider.DecreaseLarge' Focusable='False'>
     <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'>
      <Grid Background='Transparent'><Border CornerRadius='2' VerticalAlignment='Center' Height='4' Background='{DynamicResource Accent}'/></Grid>
     </ControlTemplate></RepeatButton.Template>
    </RepeatButton>
   </Track.DecreaseRepeatButton>
   <Track.Thumb><Thumb Width='18' Height='18' Focusable='False'>
    <Thumb.Template><ControlTemplate TargetType='Thumb'>
     <Border Background='{DynamicResource Selected}' BorderBrush='{DynamicResource Line}' BorderThickness='1' CornerRadius='9'>
      <Ellipse Margin='3' Fill='{DynamicResource Accent}'/>
     </Border>
    </ControlTemplate></Thumb.Template>
   </Thumb></Track.Thumb>
   <Track.IncreaseRepeatButton>
    <RepeatButton Command='Slider.IncreaseLarge' Focusable='False'>
     <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'>
      <Grid Background='Transparent'><Border CornerRadius='2' VerticalAlignment='Center' Height='4' Background='{DynamicResource Line}'/></Grid>
     </ControlTemplate></RepeatButton.Template>
    </RepeatButton>
   </Track.IncreaseRepeatButton>
  </Track>
 </Grid>
</ControlTemplate>");

        FrameworkElement Range(string caption,int min,int max,int value,string unit,Action<int> write)
        {
            var panel=Horizontal();
            var slider=new Slider { Minimum=min,Maximum=max,TickFrequency=1,SmallChange=1,LargeChange=Math.Max(1,(max-min)/10),
                IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,Value=value,Width=174,Template=SliderTemplate,Cursor=Cursors.Hand };
            AutomationProperties.SetName(slider,caption);
            var number=Label(value+unit);
            number.TextAlignment=TextAlignment.Right;
            number.Width=63;
            slider.ValueChanged+=(s,e)=>{
                int v=(int)Math.Round(e.NewValue);
                write(v);number.Text=v+unit;changed();
            };
            panel.Children.Add(slider);panel.Children.Add(number);
            return Setting(caption,panel);
        }

        void BackgroundPage()
        {
            var options=new StackPanel();
            Toggle(I18n.Get("HyperGlass"),model.HyperGlass,enabled=>{
                model.HyperGlass=enabled;
                BackgroundOptions(options);
            },I18n.Get("GlassHelp"));
            container.Children.Add(options);
            BackgroundOptions(options);
        }

        void BackgroundOptions(StackPanel options)
        {
            options.Children.Clear();
            if(model.HyperGlass) {
                var panel=new StackPanel();
                var sliders=new StackPanel();
                Action refresh=delegate {
                    sliders.Children.Clear();
                    sliders.Children.Add(Range(I18n.Get("Frost"),0,100,model.Frost," %",x=>model.Frost=x));
                    sliders.Children.Add(Range(I18n.Get("Tint"),0,100,model.Tint," %",x=>model.Tint=x));
                    sliders.Children.Add(Range(I18n.Get("Refraction"),0,100,model.Refraction," %",x=>model.Refraction=x));
                    sliders.Children.Add(Range(I18n.Get("Saturation"),0,100,model.Saturation," %",x=>model.Saturation=x));
                    sliders.Children.Add(Range(I18n.Get("Surface"),0,100,model.Surface," %",x=>model.Surface=x));
                };
                refresh();
                panel.Children.Add(sliders);
                var defaults=Choice(I18n.Get("ResetGlass"),()=>{model.ResetGlass();refresh();changed();});
                defaults.HorizontalAlignment=HorizontalAlignment.Left;
                defaults.Margin=new Thickness(0,8,0,0);
                panel.Children.Add(defaults);
                Card(panel,options);
                return;
            }

            var actions=Horizontal();
            Button color=null,reset=null;
            Action paint=delegate {
                color.Content=String.IsNullOrEmpty(model.Background)?I18n.Get("Choose"):model.Background;
                reset.IsEnabled=!String.IsNullOrEmpty(model.Background);
            };
            color=Choice(I18n.Get("PickColor"),()=>PickColor("Panel",s=>{model.Background=s;paint();changed();}));
            reset=Choice(I18n.Get("UseTheme"),()=>{model.Background="";paint();changed();});
            reset.Margin=new Thickness(6,0,0,0);
            actions.Children.Add(color);actions.Children.Add(reset);
            paint();
            Card(Setting(I18n.Get("BgColor"),actions),options);

            var basis=new StackPanel();
            var file=Horizontal();
            var imageName=Label("",true);
            imageName.TextWrapping=TextWrapping.NoWrap;
            imageName.TextTrimming=TextTrimming.CharacterEllipsis;
            imageName.Margin=new Thickness(0,0,0,10);
            var opacity=Range(I18n.Get("ImageOpacity"),0,100,model.WallpaperOpacity," %",x=>model.WallpaperOpacity=x);
            Button clear=null;
            Action repaint=delegate {
                bool has=!String.IsNullOrEmpty(model.Wallpaper);
                clear.IsEnabled=has;opacity.IsEnabled=has;opacity.Opacity=has?1:.45;
                imageName.Text=has?Path.GetFileName(model.Wallpaper):I18n.Get("None");
                imageName.ToolTip=has?model.Wallpaper:null;
            };
            file.Children.Add(Choice(I18n.Get("Browse"),()=>PickWallpaper(s=>{model.Wallpaper=s;repaint();changed();})));
            clear=Choice(I18n.Get("Remove"),()=>{model.Wallpaper="";repaint();changed();});
            clear.Margin=new Thickness(6,0,0,0);file.Children.Add(clear);
            basis.Children.Add(Setting(I18n.Get("Wallpaper"),file));
            basis.Children.Add(imageName);
            basis.Children.Add(opacity);
            repaint();
            Card(basis,options);
            Card(Range(I18n.Get("Transparency"),0,48,model.Transparency," %",x=>model.Transparency=x),options);
        }

        void Typography()
        {
            var fonts=new[]{"Segoe UI","Arial","Calibri","Verdana","Tahoma","Consolas"};
            var panel=new StackPanel();
            panel.Children.Add(Label(I18n.Get("Font")));
            var choices=new UniformGrid { Columns=3,Margin=new Thickness(-3,8,-3,0) };
            var buttons=new Button[fonts.Length];
            Action update=delegate{
                for(int i=0;i<fonts.Length;i++)Mark(buttons[i],String.Equals(fonts[i],model.Font,StringComparison.OrdinalIgnoreCase));
            };
            for(int i=0;i<fonts.Length;i++){
                string font=fonts[i];
                var button=Choice(font,()=>{model.Font=font;update();changed();});
                button.FontFamily=new FontFamily(font);button.FontSize=14;button.Margin=new Thickness(3);
                buttons[i]=button;choices.Children.Add(button);
            }
            update();panel.Children.Add(choices);Card(panel);
            Card(Range(I18n.Get("TextSize"),12,16,model.TextSize,"",x=>model.TextSize=x));
            Card(Range(I18n.Get("IconSize"),14,22,model.IconSize,"",x=>model.IconSize=x));
            Toggle(I18n.Get("Compact"),model.Compact,x=>model.Compact=x);
            Toggle(I18n.Get("Animate"),model.Animate,x=>model.Animate=x);
            Toggle(I18n.Get("QuickAccess"),model.ShowQuick,x=>model.ShowQuick=x,I18n.Get("QuickHelp"));
            Toggle(I18n.Get("StatusBar"),model.ShowStatus,x=>model.ShowStatus=x);
        }
    }
}
