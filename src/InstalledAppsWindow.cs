using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace CommandRing
{
    internal sealed class InstalledAppsWindow : Window
    {
        readonly TextBox search;
        readonly ListBox list;
        readonly Button confirm;
        readonly TextBlock status;
        readonly Func<Task<InstalledApp[]>> load;
        readonly string previousId;
        InstalledApp[] all=Array.Empty<InstalledApp>();
        bool loading, loaded, closed;
        internal InstalledApp Selected {get;private set;}

        internal InstalledAppsWindow(string themeId,string previousId,Func<Task<InstalledApp[]>> load=null)
        {
            this.load=load??InstalledApps.LoadAsync;
            this.previousId=previousId;
            var palette=SettingsTheme.Resolve(themeId);
            Title="Приложения из меню «Пуск»";
            Width=530;Height=485;MinWidth=405;MinHeight=365;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            ShowInTaskbar=false;
            Resources=SettingsTheme.Make(themeId);
            Background=palette.Back;Foreground=palette.Text;
            FontFamily=new FontFamily("Segoe UI");FontSize=13;
            UseLayoutRounding=true;SnapsToDevicePixels=true;

            var root=new Grid {Margin=new Thickness(19)};
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition());
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            var top=new StackPanel {Margin=new Thickness(0,0,0,10)};
            top.Children.Add(new TextBlock {Text="Приложения из меню «Пуск»",FontSize=22,
                FontWeight=FontWeights.SemiBold,Foreground=palette.Text});
            top.Children.Add(new TextBlock {Text="Поиск по названию",FontSize=12,Foreground=palette.Muted,
                Margin=new Thickness(0,10,0,5)});
            search=new TextBox {MinHeight=35,MaxLength=120};
            AutomationProperties.SetName(search,"Поиск установленного приложения по названию");
            top.Children.Add(search);
            status=new TextBlock {Text="Загрузка списка приложений Windows…",Foreground=palette.Muted,
                FontSize=11.5,Margin=new Thickness(0,7,0,0),TextWrapping=TextWrapping.Wrap};
            AutomationProperties.SetLiveSetting(status,AutomationLiveSetting.Polite);
            top.Children.Add(status);
            root.Children.Add(top);

            list=new ListBox {Background=palette.Field,Foreground=palette.Text,BorderBrush=palette.Line,
                BorderThickness=new Thickness(1),SelectionMode=SelectionMode.Single,Padding=new Thickness(3),
                ItemContainerStyle=(Style)XamlReader.Parse(ListStyle)};
            AutomationProperties.SetName(list,"Найденные приложения");
            VirtualizingPanel.SetIsVirtualizing(list,true);
            VirtualizingPanel.SetVirtualizationMode(list,VirtualizationMode.Recycling);
            ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
            var label=new FrameworkElementFactory(typeof(TextBlock));
            label.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding(nameof(AppRow.Label)));
            label.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);
            list.ItemTemplate=new DataTemplate {VisualTree=label};
            Grid.SetRow(list,1); root.Children.Add(list);

            var footer=new Grid {Margin=new Thickness(0,12,0,0)};
            footer.ColumnDefinitions.Add(new ColumnDefinition());
            footer.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
            var hint=new TextBlock {Text="Стрелки для выбора, Enter для подтверждения",FontSize=11,Foreground=palette.Quiet,
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,8,0),VerticalAlignment=VerticalAlignment.Center};
            footer.Children.Add(hint);
            var actions=new StackPanel {Orientation=Orientation.Horizontal};
            var cancel=new Button {Content="Отмена",MinWidth=76,IsCancel=true};
            cancel.SetResourceReference(StyleProperty,"RingButton");
            actions.Children.Add(cancel);
            confirm=new Button {Content="Выбрать",MinWidth=90,IsEnabled=false,IsDefault=true,
                Margin=new Thickness(7,0,0,0)};
            confirm.SetResourceReference(StyleProperty,"RingPrimary");
            confirm.Click+=(_,__)=>Accept();
            actions.Children.Add(confirm);
            Grid.SetColumn(actions,1);footer.Children.Add(actions);
            Grid.SetRow(footer,2);root.Children.Add(footer);
            Content=new Border {Child=root,Background=palette.Back};

            Loaded+=async (_,__)=>
            {
                search.Focus();
                await Populate();
            };
            Closed+=(_,__)=>closed=true;
            search.TextChanged+=(_,__)=>Refresh();
            search.PreviewKeyDown+=(_,e)=>
            {
                if(e.Key!=Key.Down && e.Key!=Key.Up || list.Items.Count==0)return;
                list.SelectedIndex=list.SelectedIndex<0 ? (e.Key==Key.Down?0:list.Items.Count-1) : list.SelectedIndex;
                list.ScrollIntoView(list.SelectedItem);
                if(list.ItemContainerGenerator.ContainerFromItem(list.SelectedItem) is ListBoxItem item)item.Focus();
                else list.Focus();
                e.Handled=true;
            };
            list.SelectionChanged+=(_,__)=>confirm.IsEnabled=list.SelectedItem is AppRow;
            list.MouseDoubleClick+=(_,e)=>
            {
                if(e.OriginalSource is DependencyObject origin &&
                    ItemsControl.ContainerFromElement(list,origin) is ListBoxItem item &&
                    item.Content is AppRow)
                {
                    list.SelectedItem=item.Content;
                    Accept();
                    e.Handled=true;
                }
            };
            PreviewKeyDown+=(_,e)=>
            {
                if(e.Key==Key.Enter && (search.IsKeyboardFocusWithin || list.IsKeyboardFocusWithin))
                { e.Handled=true; Accept(); }
            };
        }

        async Task Populate()
        {
            if(loading || loaded || closed)return;
            loading=true;
            try
            {
                var entries=await load();
                if(closed)return;
                all=InstalledApps.Filter(entries??Array.Empty<InstalledApp>(),"");
                loaded=true;
                Refresh();
            }
            catch(Exception e) when (InstalledApps.IsShellError(e))
            {
                if(closed)return;
                status.Text="Не удалось прочитать список «Пуска». Закройте окно и попробуйте ещё раз.";
            }
            finally { loading=false; }
        }

        void Refresh()
        {
            if(!loaded)return;
            string keep=(list.SelectedItem as AppRow)?.App.Id??previousId;
            var entries=InstalledApps.Filter(all,search.Text);
            var rows=entries.GroupBy(app=>app.Name,StringComparer.CurrentCultureIgnoreCase)
                .SelectMany(group=>group.Select(app=>new AppRow(app,group.Count()>1))).ToArray();
            list.ItemsSource=rows;
            list.SelectedItem=rows.FirstOrDefault(row=>row.App.Id==keep);
            if(list.SelectedIndex<0 && rows.Length>0 && !string.IsNullOrWhiteSpace(search.Text))list.SelectedIndex=0;
            if(list.SelectedItem!=null)list.ScrollIntoView(list.SelectedItem);
            status.Text=rows.Length>0 ? "Найдено: "+rows.Length :
                all.Length==0 ? "Windows не показала приложений в меню «Пуск»." : "Ничего не найдено. Проверьте название.";
        }

        void Accept()
        {
            if(!(list.SelectedItem is AppRow row))return;
            Selected=row.App;
            if(IsVisible)DialogResult=true;
        }

        sealed class AppRow
        {
            internal readonly InstalledApp App;
            public string Label {get;}
            internal AppRow(InstalledApp app,bool duplicate)
            {
                App=app;
                Label=duplicate ? app.Name+"  ·  "+app.Id : app.Name;
            }
        }

#if VALIDATE
        internal Task TestPopulate()=>Populate();
        internal void TestSearch(string text)=>search.Text=text;
        internal int TestCount=>list.Items.Count;
        internal bool TestCanConfirm=>confirm.IsEnabled;
        internal void TestAccept()=>Accept();
        internal string TestStatus=>status.Text;
        internal string TestLabel(int index)=>((AppRow)list.Items[index]).Label;
#endif

        const string ListStyle=@"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ListBoxItem'>
    <Setter Property='Foreground' Value='{DynamicResource Ink}'/>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Padding' Value='10,6'/>
    <Setter Property='MinHeight' Value='32'/>
    <Setter Property='HorizontalContentAlignment' Value='Stretch'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ListBoxItem'>
          <Border x:Name='surface' Background='{TemplateBinding Background}' BorderBrush='Transparent'
                  BorderThickness='1' CornerRadius='5' Padding='{TemplateBinding Padding}'>
            <ContentPresenter VerticalAlignment='Center' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
              <Setter TargetName='surface' Property='Background' Value='{DynamicResource OptionBack}'/>
            </Trigger>
            <Trigger Property='IsSelected' Value='True'>
              <Setter TargetName='surface' Property='Background' Value='{DynamicResource ActiveBack}'/>
              <Setter Property='Foreground' Value='{DynamicResource Accent}'/>
            </Trigger>
            <Trigger Property='IsKeyboardFocusWithin' Value='True'>
              <Setter TargetName='surface' Property='BorderBrush' Value='{DynamicResource Accent}'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
</Style>";
    }
}
