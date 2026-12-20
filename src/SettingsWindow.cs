using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CommandRing
{
    internal sealed class SettingsWindow : Window
    {
        static readonly Brush Back = (Brush)new BrushConverter().ConvertFromString("#1B1C24");
        static readonly Brush Text = (Brush)new BrushConverter().ConvertFromString("#EEEFF5");
        static readonly Brush Muted = (Brush)new BrushConverter().ConvertFromString("#BABCCC");
        static readonly Brush Accent = (Brush)new BrushConverter().ConvertFromString("#BB9AF7");
        static readonly string[] Kinds = { "app", "url", "key", "off" };
        static readonly string[] TypeLabels = { "Программа", "HTTPS-ссылка", "Сочетание", "Пусто" };
        readonly TextBox hotkeys;
        readonly TextBlock error;
        readonly StackPanel rows;
        readonly EditRow[] controls = new EditRow[8];
        readonly Func<RingConfig,string> save;

        internal SettingsWindow(RingConfig config, bool hotkeyActive, Func<RingConfig,string> save)
        {
            this.save=save;
            Title="Кольцо команд · Настройки";
            Width=710; Height=575; MinWidth=590; MinHeight=460;
            WindowStartupLocation=WindowStartupLocation.CenterScreen; Background=Back;
            var root=new DockPanel {Margin=new Thickness(22)};
            var top=new StackPanel();
            top.Children.Add(Label("Кольцо команд",22,Text));
            top.Children.Add(Label("Восемь секторов по часовой стрелке, начиная сверху.",12,Muted));
            var hot=new StackPanel {Orientation=Orientation.Horizontal, Margin=new Thickness(0,12,0,10)};
            hot.Children.Add(new TextBlock {Text="Вызов кольца:",Foreground=Text,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,10,0)});
            hotkeys=new TextBox {Text=config.Hotkey,MinWidth=185,MinHeight=28,MaxLength=55,VerticalContentAlignment=VerticalAlignment.Center};
            System.Windows.Automation.AutomationProperties.SetName(hotkeys,"Сочетание или кнопка вызова");
            hot.Children.Add(hotkeys);
            top.Children.Add(hot);
            top.Children.Add(Label("Например: Ctrl+Shift+K, Alt+F9, Mouse4, Alt+Mouse5 или Shift+Middle.",11,Muted));
            if(!hotkeyActive) top.Children.Add(Label("Сочетание занято. Выберите другое либо открывайте кольцо из трея.",12,Accent));
            DockPanel.SetDock(top,Dock.Top); root.Children.Add(top);

            var footer=new StackPanel();
            footer.Children.Add(Label("Mouse4 и Mouse5 — боковые кнопки; Middle — колёсико с модификатором. Выбранная мышиная связка заменяет обычное действие этой кнопки только при точном совпадении.",11,Muted));
            error=Label("",12,Accent); error.Margin=new Thickness(0,4,0,8); footer.Children.Add(error);
            var buttons=new StackPanel {Orientation=Orientation.Horizontal, HorizontalAlignment=HorizontalAlignment.Right};
            buttons.Children.Add(Button("По умолчанию",() => Set(RingConfig.Defaults())));
            buttons.Children.Add(Button("Отмена",Close));
            buttons.Children.Add(Button("Сохранить",TrySave));
            footer.Children.Add(buttons);
            DockPanel.SetDock(footer,Dock.Bottom); root.Children.Add(footer);

            rows=new StackPanel();
            root.Children.Add(new ScrollViewer {Content=rows, VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            Content=root;
            Set(config);
            PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Escape){e.Handled=true;Close();}};
        }

        void Set(RingConfig config)
        {
            hotkeys.Text=config.Hotkey; rows.Children.Clear(); error.Text="";
            for(int i=0;i<8;i++)
            {
                var row=new EditRow(i,config.Slots[i]);
                controls[i]=row;
                rows.Children.Add(row.Root);
            }
        }

        void TrySave()
        {
            var candidate=new RingConfig {Hotkey=hotkeys.Text.Trim(), Slots=controls.Select(x=>x.Read()).ToArray()};
            var message=save(candidate);
            if(message==null) Close(); else error.Text=message;
        }

        static TextBlock Label(string text,double size,Brush ink)=>new TextBlock
        {Text=text,FontSize=size,Foreground=ink,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,3)};

        static Button Button(string label,Action action)
        {
            var b=new Button {Content=label,MinHeight=30,Padding=new Thickness(12,2,12,2),Margin=new Thickness(4,0,0,0)};
            b.Click+=(_,__)=>action();return b;
        }

        sealed class EditRow
        {
            internal readonly Grid Root=new Grid {Margin=new Thickness(0,3,7,3),MinHeight=29};
            readonly ComboBox kind, key;
            readonly TextBox name, value;
            readonly Button browse;
            readonly DockPanel editor;

            internal EditRow(int index,Slot slot)
            {
                Root.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(29)});
                Root.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(151)});
                Root.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(120)});
                Root.ColumnDefinitions.Add(new ColumnDefinition());
                var number=Label((index+1).ToString("00"),12,Accent); number.VerticalAlignment=VerticalAlignment.Center; Root.Children.Add(number);
                name=new TextBox {Text=slot.Label,MaxLength=18,Margin=new Thickness(0,0,6,0),VerticalContentAlignment=VerticalAlignment.Center};
                System.Windows.Automation.AutomationProperties.SetName(name,"Название сектора "+(index+1));
                Grid.SetColumn(name,1); Root.Children.Add(name);
                kind=new ComboBox {ItemsSource=TypeLabels,SelectedIndex=Array.IndexOf(Kinds,slot.Kind),Margin=new Thickness(0,0,6,0)};
                System.Windows.Automation.AutomationProperties.SetName(kind,"Тип сектора "+(index+1));
                Grid.SetColumn(kind,2);Root.Children.Add(kind);
                value=new TextBox {Text=slot.Kind=="key"?"":slot.Value,MaxLength=3000,VerticalContentAlignment=VerticalAlignment.Center};
                System.Windows.Automation.AutomationProperties.SetName(value,"Адрес или программа для сектора "+(index+1));
                key=new ComboBox {ItemsSource=Rules.Keys.Keys.ToArray(),SelectedItem=slot.Kind=="key"?slot.Value:"Ctrl+C"};
                browse=Button("Обзор…",()=>
                {
                    var p=new Microsoft.Win32.OpenFileDialog
                    { Filter="Программы (*.exe)|*.exe",CheckFileExists=true,Multiselect=false,Title="Выберите локальную программу" };
                    if(p.ShowDialog()==true) value.Text=p.FileName;
                });
                editor=new DockPanel();
                DockPanel.SetDock(browse,Dock.Right);
                editor.Children.Add(browse); editor.Children.Add(value); editor.Children.Add(key);
                Grid.SetColumn(editor,3); Root.Children.Add(editor);
                kind.SelectionChanged+=(_,__)=>Refresh(); Refresh();
            }

            void Refresh()
            {
                string type=Selected;
                browse.Visibility=type=="app"?Visibility.Visible:Visibility.Collapsed;
                value.Visibility=type=="app" || type=="url"?Visibility.Visible:Visibility.Collapsed;
                key.Visibility=type=="key"?Visibility.Visible:Visibility.Collapsed;
            }
            string Selected=>kind.SelectedIndex>=0?Kinds[kind.SelectedIndex]:"off";
            internal Slot Read()
            {
                var type=Selected;
                return new Slot(name.Text.Trim(),type,type=="off"?"":type=="key"?key.SelectedItem as string:value.Text.Trim());
            }
        }
    }
}