using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Lumen
{
    internal sealed class Motion : IDisposable
    {
        readonly Window win;
        readonly ListBox list;
        static readonly string[] GlassKeys={"Header","Panel","Card","Line","Shell","Hover","Selected","SelectionFill"};
        readonly Dictionary<object,Action> running = new Dictionary<object,Action>();
        ListBoxItem hover;
        bool enabled=true, disposed, wasQuick, hadRows;

        internal Motion(Window win)
        {
            this.win=win;
            list=(ListBox)win.FindName("List");
            list.SelectionChanged+=Selection;
            list.PreviewMouseMove+=Pointer;
            list.MouseLeave+=Leave;
            win.IsVisibleChanged+=VisibilityChanged;
            SystemParameters.StaticPropertyChanged+=SystemChanged;
        }

        internal bool Enabled
        {
            get { return enabled && !disposed && SystemParameters.ClientAreaAnimation; }
            set { enabled=value; if(!Enabled)StopAll(); }
        }

        void SystemChanged(object sender,PropertyChangedEventArgs e)
        {
            if(e.PropertyName=="ClientAreaAnimation" && !Enabled)StopAll();
        }

        void VisibilityChanged(object sender,DependencyPropertyChangedEventArgs e)
        {
            if(!win.IsVisible)StopAll();
        }

        internal void Show()
        {
            if(!Enabled)return;
            StopAll();
            // Leave all panel backgrounds, the wallpaper and the native blur surface stationary.
            var settings=(Border)win.FindName("SettingsPane");
            if(settings.Visibility==Visibility.Visible){
                Enter((FrameworkElement)((Button)win.FindName("CloseSettings")).Parent,6,155);
                Enter((FrameworkElement)((ScrollViewer)win.FindName("ContentScroll")).Content,6,155);
                return;
            }
            Enter((FrameworkElement)((Border)win.FindName("SearchBox")).Child,6,155);
            if(((Border)win.FindName("Body")).Visibility==Visibility.Visible){
                Enter((FrameworkElement)((TextBlock)win.FindName("Heading")).Parent,6,155);
                Enter(list.Visibility==Visibility.Visible?list:(FrameworkElement)win.FindName("Empty"),6,155);
            }
            if(((Border)win.FindName("Bottom")).Visibility==Visibility.Visible)
                Enter((FrameworkElement)win.FindName("Footer"),6,155);
        }

        internal void Page(FrameworkElement content)
        {
            if(!Enabled || !win.IsVisible)return;
            var scroll=content as ScrollViewer;
            Enter(scroll==null?content:(FrameworkElement)scroll.Content,4,125);
        }

        internal void Glass(Action apply)
        {
            var resources=win.Resources;
            var before=new Dictionary<string,Color>();
            bool animate=Enabled && win.IsVisible;
            foreach(string key in GlassKeys){
                var previous=resources[key] as SolidColorBrush;
                if(animate && previous!=null)before[key]=previous.Color;
                Stop(key);
            }
            apply();
            if(!animate || !Enabled || !win.IsVisible)return;
            foreach(var pair in before){
                string key=pair.Key;
                var target=resources[key] as SolidColorBrush;
                if(target==null || target.Color==pair.Value)continue;
                var temporary=new SolidColorBrush(pair.Value);
                var change=new ColorAnimation(pair.Value,target.Color,TimeSpan.FromMilliseconds(140)){
                    EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseInOut}};
                Track(key,change,delegate {
                    // A newer palette may have replaced this transition before it finished.
                    if(ReferenceEquals(resources[key],temporary))resources[key]=target;
                    temporary.BeginAnimation(SolidColorBrush.ColorProperty,null);
                });
                temporary.BeginAnimation(SolidColorBrush.ColorProperty,change);
                resources[key]=temporary;
            }
        }

        internal void Results(ListBox list,bool quick)
        {
            // Replacing ItemsSource is routine during typing and indexing. Only enter on a view change.
            bool rows=list.Items.Count!=0;
            bool entering=rows && (!hadRows || quick!=wasQuick);
            hadRows=rows;
            wasQuick=quick;
            hover=null;
            if(entering && Enabled && list.IsVisible)Enter(list,2,110);
        }

        void Enter(FrameworkElement target,double offset,int ms)
        {
            Stop(target);
            var duration=new Duration(TimeSpan.FromMilliseconds(ms));
            var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
            var fade=new DoubleAnimation(.55,1,duration){EasingFunction=ease,FillBehavior=FillBehavior.Stop};
            var shift=new TranslateTransform();
            target.RenderTransform=shift;
            Track(target,fade,delegate {
                target.BeginAnimation(UIElement.OpacityProperty,null);
                if(target.RenderTransform==shift)target.ClearValue(UIElement.RenderTransformProperty);
            });
            shift.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(offset,0,duration){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
            target.BeginAnimation(UIElement.OpacityProperty,fade);
        }

        void Selection(object sender,SelectionChangedEventArgs e)
        {
            if(!Enabled || !list.IsVisible || e.OriginalSource!=list ||
               e.RemovedItems.Count==0 || e.AddedItems.Count==0)return;
            var previous=list.ItemContainerGenerator.ContainerFromItem(e.RemovedItems[0]) as ListBoxItem;
            var current=list.ItemContainerGenerator.ContainerFromItem(e.AddedItems[0]) as ListBoxItem;
            if(previous==null || current==null || current==previous)return;
            Highlight(previous,"SelectionFill",previous.IsMouseOver?"Hover":null);
            Highlight(current,current.IsMouseOver?"Hover":null,"SelectionFill");
            var bar=Part(current,"bar");
            if(bar!=null)Enter(bar,list.SelectedIndex>list.ItemContainerGenerator.IndexFromContainer(previous)?-4:4,95);
        }

        void Pointer(object sender,MouseEventArgs e)
        {
            if(Enabled)Hover(ItemsControl.ContainerFromElement(list,e.OriginalSource as DependencyObject) as ListBoxItem);
        }

        void Leave(object sender,MouseEventArgs e) { Hover(null); }

        void Hover(ListBoxItem next)
        {
            if(hover==next)return;
            if(hover!=null && !hover.IsSelected)Highlight(hover,"Hover",null);
            if(next!=null && !next.IsSelected)Highlight(next,null,"Hover");
            hover=next;
        }

        static Border Part(ListBoxItem item,string name)
        {
            if(!item.IsVisible || item.Template==null || VisualTreeHelper.GetChildrenCount(item)==0)return null;
            return item.Template.FindName(name,item) as Border;
        }

        void Highlight(ListBoxItem item,string from,string to)
        {
            var row=Part(item,"row");
            if(row==null)return;
            // Animate a private brush, then return ownership to the template's dynamic resources.
            var start=running.ContainsKey(row)?row.Background as SolidColorBrush:
                from==null?Brushes.Transparent:item.TryFindResource(from) as SolidColorBrush;
            var end=to==null?Brushes.Transparent:item.TryFindResource(to) as SolidColorBrush;
            if(start==null || end==null)return;
            Color a=start.Color,b=end.Color;
            Stop(row);
            if(a.A==0)a=Color.FromArgb(0,b.R,b.G,b.B);
            if(b.A==0)b=Color.FromArgb(0,a.R,a.G,a.B);
            var brush=new SolidColorBrush(b);
            var change=new ColorAnimation(a,b,TimeSpan.FromMilliseconds(95)){
                EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
            Track(row,change,()=>row.ClearValue(Border.BackgroundProperty));
            row.Background=brush;
            brush.BeginAnimation(SolidColorBrush.ColorProperty,change);
        }

        void Track(object target,Timeline timeline,Action restore)
        {
            running[target]=restore;
            timeline.Completed+=delegate {
                Action current;
                if(running.TryGetValue(target,out current) && current==restore)Stop(target);
            };
        }

        void Stop(object target)
        {
            Action restore;
            if(!running.TryGetValue(target,out restore))return;
            running.Remove(target);
            restore();
        }

        void StopAll()
        {
            hover=null;
            foreach(var restore in running.Values)restore();
            running.Clear();
        }

        public void Dispose()
        {
            if(disposed)return;
            disposed=true;
            SystemParameters.StaticPropertyChanged-=SystemChanged;
            win.IsVisibleChanged-=VisibilityChanged;
            list.SelectionChanged-=Selection;
            list.PreviewMouseMove-=Pointer;
            list.MouseLeave-=Leave;
            StopAll();
        }
    }
}
