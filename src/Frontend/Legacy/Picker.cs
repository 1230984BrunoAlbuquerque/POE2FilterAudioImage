using System;
using System.Linq;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace POE2FilterAudioImage {
    internal sealed class Picker : DockPanel {
        readonly CheckBox sort=new CheckBox { Content="A–Z", Margin=new Thickness(5,3,8,0) };
        readonly TextBox query=new TextBox();
        readonly ListBox matches=new ListBox { MaxHeight=220 };
        readonly ComboBox target;
        readonly Popup popup;
        public bool Alphabetical { get { return sort.IsChecked==true; } }
        public event Action Changed;
        public Picker(ComboBox box,bool alphabetical) {
            target=box;
            Background=System.Windows.Media.Brushes.Transparent;
            Focusable=true;
            box.IsHitTestVisible=false;
            box.Focusable=false;
            Children.Add(box);
            var menu=new DockPanel { Background=SystemColors.WindowBrush };
            var header=new DockPanel { Margin=new Thickness(4) };
            SetDock(sort,Dock.Right);
            sort.Foreground=SystemColors.WindowTextBrush;
            header.Children.Add(sort);
            query.ToolTip=L.Text("Search","Buscar");
            header.Children.Add(query);
            SetDock(header,Dock.Top);
            menu.Children.Add(header);
            matches.MinHeight=28;
            menu.Children.Add(matches);
            popup=new Popup { PlacementTarget=this, Placement=PlacementMode.Bottom, Child=menu, StaysOpen=false };
            popup.Opened+=delegate { query.Focus(); };
            // Let the opening click finish before the popup captures the mouse.
            MouseLeftButtonDown+=(sender,e)=>{
                if(popup.IsOpen) return;
                CaptureMouse();
                e.Handled=true;
            };
            MouseLeftButtonUp+=(sender,e)=>{
                if(!IsMouseCaptured) return;
                var point=e.GetPosition(this);
                ReleaseMouseCapture();
                e.Handled=true;
                if(new Rect(RenderSize).Contains(point)) Open();
            };
            KeyDown+=(sender,e)=>{
                if(e.Key==Key.Enter || e.Key==Key.Space || e.Key==Key.Down) { Open(); e.Handled=true; }
            };
            TextInput+=(sender,e)=>{ Open(); query.Text=e.Text; query.CaretIndex=query.Text.Length; e.Handled=true; };
            menu.PreviewKeyDown+=(sender,e)=>{
                if(e.Key==Key.Escape) { popup.IsOpen=false; Focus(); e.Handled=true; }
                if(e.Key==Key.Enter) { Choose(); e.Handled=true; }
            };
            query.TextChanged+=delegate { Filter(); };
            query.PreviewKeyDown+=(sender,e)=>{
                if(!popup.IsOpen || matches.Items.Count==0) return;
                if(e.Key==Key.Down || e.Key==Key.Up) {
                    matches.SelectedIndex=Math.Max(0,Math.Min(matches.Items.Count-1,matches.SelectedIndex+(e.Key==Key.Down ? 1 : -1)));
                    matches.ScrollIntoView(matches.SelectedItem);
                    e.Handled=true;
                }
            };
            matches.PreviewMouseLeftButtonUp+=(sender,e)=>{
                if(ItemsControl.ContainerFromElement(matches,e.OriginalSource as DependencyObject)!=null) Choose();
            };
            sort.IsChecked=alphabetical;
            sort.Click+=delegate { ApplyOrder(); if(Changed!=null) Changed(); };

            Unloaded+=delegate { popup.IsOpen=false; };
        }
        internal static bool Matches(object item,string term) {
            var rule=item as Rule;
            return item.ToString().IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0 ||
                (rule!=null && rule.Items.Any(x=>x.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0));
        }
        internal ComboBox Target { get { return target; } }
        void Open() {
            if(popup.IsOpen) return;
            popup.Child.SetValue(WidthProperty,Math.Max(220,ActualWidth));
            query.Clear();
            Filter();
            popup.IsOpen=true;
        }
        void Filter() {
            string term=query.Text.Trim();
            matches.ItemsSource=target.Items.Cast<object>().Where(item=>Matches(item,term)).ToList();
            matches.SelectedItem=target.SelectedItem;
            if(matches.SelectedIndex<0 && matches.Items.Count>0) matches.SelectedIndex=0;
            if(matches.SelectedItem!=null) matches.ScrollIntoView(matches.SelectedItem);
        }
        void Choose() {
            if(matches.SelectedItem==null) return;
            target.SelectedItem=matches.SelectedItem;
            popup.IsOpen=false;
            Focus();
        }
        public void ApplyOrder() {
            object selected=target.SelectedItem;
            var order=target.Items.SortDescriptions;
            order.Clear();
            if(Alphabetical) order.Add(new SortDescription(target.ItemsSource==null ? "" : "Display",ListSortDirection.Ascending));
            if(selected!=null) target.SelectedItem=selected;
            if(popup.IsOpen) Filter();
        }
    }
}
