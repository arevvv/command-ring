using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace CommandRing
{
    internal sealed class ExcludedApplication
    {
        internal readonly string Name, Program;
        internal ExcludedApplication(string name,string program) { Name=name; Program=program; }
        public string Label => string.Equals(Name,Program,StringComparison.OrdinalIgnoreCase)
            ? Program : Name+"  ·  "+Program;
    }

    internal static class ExclusionCatalog
    {
        // These are generic hosts, not the application hosted inside them.
        static readonly HashSet<string> SharedHosts=new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ApplicationFrameHost.exe","RuntimeBroker.exe","OpenWith.exe","rundll32.exe","dllhost.exe","CommandRing.exe"
        };

        internal static bool IsProfileProgram(string program)=>Rules.ExecutableName(program,out var name) && !SharedHosts.Contains(name);

        internal static ExcludedApplication[] Filter(IEnumerable<ExcludedApplication> source,string query,
            IEnumerable<string> excluded)
        {
            var already=new HashSet<string>(excluded??Array.Empty<string>(),StringComparer.OrdinalIgnoreCase);
            string needle=(query??"").Trim();
            return source.Where(a=>a!=null && !already.Contains(a.Program) &&
                (a.Name.IndexOf(needle,StringComparison.CurrentCultureIgnoreCase)>=0 ||
                    a.Program.IndexOf(needle,StringComparison.OrdinalIgnoreCase)>=0))
                .OrderBy(a=>a.Name,StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(a=>a.Program,StringComparer.OrdinalIgnoreCase).ToArray();
        }

        internal static Task<ExcludedApplication[]> LoadAsync()
        {
            var result=new TaskCompletionSource<ExcludedApplication[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            var worker=new Thread(()=>
            {
                try {result.TrySetResult(Load());}
                catch(Exception e) {result.TrySetException(e);}
            }) {IsBackground=true,Name="Command Ring · Exclusion catalog"};
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
            return result.Task;
        }

        static ExcludedApplication[] Load()
        {
            // Foreground process names are available without opening executable paths.
            var entries=new Dictionary<string,ExcludedApplication>(StringComparer.OrdinalIgnoreCase);
            using(var own=Process.GetCurrentProcess())
            {
                int session=own.SessionId;
                foreach(Process process in Process.GetProcesses())
                using(process)
                {
                    try
                    {
                        if(process.Id==own.Id || process.SessionId!=session || process.MainWindowHandle==IntPtr.Zero) continue;
                        string processName=process.ProcessName, title="";
                        string program=processName.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?processName:processName+".exe";
                        try { title=process.MainWindowTitle; } catch(Exception e) when (IsReadError(e)) { }
                        Add(entries,Title(title,program),program);
                    }
                    catch(Exception e) when (IsReadError(e)) { }
                }
            }

            // Only read .lnk metadata under local Start Menu folders. Never call Resolve, Save, or launch a link.
            object shell=null;
            try
            {
                var type=Type.GetTypeFromProgID("WScript.Shell");
                if(type==null)return entries.Values.ToArray();
                shell=Activator.CreateInstance(type);
                foreach(var folder in new[]{Environment.SpecialFolder.Programs,Environment.SpecialFolder.CommonPrograms})
                {
                    string root=Environment.GetFolderPath(folder);
                    int left=1024;
                    foreach(string path in Shortcuts(root,0))
                    {
                        if(left--<=0)break;
                        object link=null;
                        try
                        {
                            link=Invoke(shell,"CreateShortcut",BindingFlags.InvokeMethod,path);
                            string target=Invoke(link,"TargetPath",BindingFlags.GetProperty) as string;
                            // Start Menu shortcuts pointing to URLs, shell items or generic hosts are not safe matches.
                            if(string.IsNullOrEmpty(target) || target.Length<4 || target[1]!=':' ||
                                (target[2]!='\\' && target[2]!='/'))continue;
                            string program=Path.GetFileName(target);
                            Add(entries,Title(Path.GetFileNameWithoutExtension(path),program),program);
                        }
                        catch(Exception e) when(IsReadError(e)) { }
                        finally {Release(link);}
                    }
                }
            }
            catch(Exception e) when(IsReadError(e)) { }
            finally {Release(shell);}
            return entries.Values.ToArray();
        }

        static IEnumerable<string> Shortcuts(string root,int depth)
        {
            if(depth>6 || string.IsNullOrWhiteSpace(root) || root.StartsWith(@"\\",StringComparison.Ordinal) ||
                !Path.IsPathRooted(root))yield break;
            if(!ReadShortcutDirectory(root,out var files,out var children))yield break;
            foreach(string path in files)yield return path;
            foreach(string child in children)
                foreach(string path in Shortcuts(child,depth+1))yield return path;
        }

        static bool ReadShortcutDirectory(string root,out string[] files,out string[] children)
        {
            files=null;children=null;
            try
            {
                if((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0)return false;
                files=Directory.GetFiles(root,"*.lnk",SearchOption.TopDirectoryOnly);
                children=Directory.GetDirectories(root);
                return true;
            }
            catch(Exception e) when(IsReadError(e)) {return false;}
        }

        static string Title(string title,string fallback)
        {
            string safe=new string((title??"").Where(c=>!char.IsControl(c)).Take(100).ToArray()).Trim();
            return safe.Length>0?safe:fallback;
        }

        static void Add(IDictionary<string,ExcludedApplication> entries,string title,string program)
        {
            if(!Rules.ExecutableName(program,out var name) || SharedHosts.Contains(name))return;
            if(!entries.TryGetValue(name,out var existing) || string.Equals(existing.Name,name,StringComparison.OrdinalIgnoreCase))
                entries[name]=new ExcludedApplication(title,name);
        }

        static object Invoke(object target,string method,BindingFlags flags,params object[] args) =>
            target?.GetType().InvokeMember(method,flags,null,target,args);

        static void Release(object value)
        { if(value!=null && Marshal.IsComObject(value))Marshal.ReleaseComObject(value); }

        internal static bool IsReadError(Exception e) => e is Win32Exception || e is IOException ||
            e is InvalidOperationException || e is UnauthorizedAccessException || e is NotSupportedException ||
            e is System.Security.SecurityException || e is ArgumentException || InstalledApps.IsShellError(e);
    }

    internal sealed class ExclusionsWindow:Window
    {
        readonly TextBox search;
        readonly TextBlock status;
        readonly ListBox candidates, exclusions;
        readonly Button add,remove;
        readonly List<string> selectedPrograms;
        readonly Func<Task<ExcludedApplication[]>> load;
        ExcludedApplication[] catalog=Array.Empty<ExcludedApplication>();
        bool loading,closed,unavailable;
        readonly bool profileMode;
        int Limit=>profileMode?RingConfig.MaxProfiles:RingConfig.MaxExcludedPrograms;
        internal string[] SelectedPrograms=>selectedPrograms.ToArray();

        internal ExclusionsWindow(string themeId,string[] existing,Func<Task<ExcludedApplication[]>> load=null,bool profileMode=false)
        {
            this.profileMode=profileMode;
            this.load=load??ExclusionCatalog.LoadAsync;
            selectedPrograms=Rules.NormalizeExcludedPrograms(existing).ToList();
            var theme=SettingsTheme.Resolve(themeId);
            Title=(profileMode?"Профили приложений":"Исключения приложений")+" · Кольцо команд";
            Width=650;Height=485;MinWidth=550;MinHeight=420;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;ShowInTaskbar=false;
            Resources=SettingsTheme.Make(themeId);Background=theme.Back;Foreground=theme.Text;
            FontFamily=new FontFamily("Segoe UI");FontSize=13;UseLayoutRounding=true;SnapsToDevicePixels=true;

            var root=new Grid {Margin=new Thickness(20)};
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition());
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            var top=new StackPanel {Margin=new Thickness(0,0,0,12)};
            top.Children.Add(new TextBlock {Text=profileMode?"Профили приложений":"Исключения приложений",FontSize=22,FontWeight=FontWeights.SemiBold});
            top.Children.Add(new TextBlock {Text=profileMode?"Для каждого приложения можно задать свой набор команд.":"Кольцо не открывается, пока выбранное приложение активно.",
                Foreground=theme.Muted,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,0)});
            root.Children.Add(top);

            var columns=new Grid();
            columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(5,GridUnitType.Star)});
            columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(12)});
            columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(4,GridUnitType.Star)});
            Grid.SetRow(columns,1);root.Children.Add(columns);

            var left=new DockPanel();
            columns.Children.Add(left);
            var searchPanel=new StackPanel {Margin=new Thickness(0,0,0,7)};
            searchPanel.Children.Add(new TextBlock {Text="Найти приложение по названию",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,5)});
            search=new TextBox {MinHeight=33,MaxLength=120};
            AutomationProperties.SetName(search,"Поиск приложения по названию или имени EXE");
            searchPanel.Children.Add(search);
            DockPanel.SetDock(searchPanel,Dock.Top);left.Children.Add(searchPanel);
            candidates=MakeList(theme,"Найденные приложения");
            left.Children.Add(candidates);

            var right=new DockPanel();
            Grid.SetColumn(right,2);columns.Children.Add(right);
            var excludedTitle=new TextBlock {Text=profileMode?"Профили":"Не открывать кольцо",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,5)};
            DockPanel.SetDock(excludedTitle,Dock.Top);right.Children.Add(excludedTitle);
            exclusions=MakeList(theme,profileMode?"Приложения с профилями":"Приложения в исключениях");
            right.Children.Add(exclusions);

            var controls=new WrapPanel {Margin=new Thickness(0,8,0,0)};
            Grid.SetRow(controls,2);root.Children.Add(controls);
            add=Button("Добавить",AddSelected);controls.Children.Add(add);
            remove=Button("Убрать",RemoveSelected);controls.Children.Add(remove);
            controls.Children.Add(Button("Выбрать EXE…",ChooseFile));
            controls.Children.Add(Button("Обновить список",async()=>await Populate()));

            var footer=new Grid {Margin=new Thickness(0,10,0,0)};
            footer.ColumnDefinitions.Add(new ColumnDefinition());
            footer.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
            status=new TextBlock {Foreground=theme.Muted,FontSize=11.5,VerticalAlignment=VerticalAlignment.Center,
                Margin=new Thickness(0,0,9,0),TextWrapping=TextWrapping.Wrap};
            AutomationProperties.SetLiveSetting(status,AutomationLiveSetting.Polite);
            footer.Children.Add(status);
            var actions=new StackPanel {Orientation=Orientation.Horizontal};
            var cancel=Button("Отмена",()=>DialogResult=false);cancel.IsCancel=true;actions.Children.Add(cancel);
            var done=Button("Готово",()=>DialogResult=true,true);actions.Children.Add(done);
            Grid.SetColumn(actions,1);footer.Children.Add(actions);
            Grid.SetRow(footer,3);root.Children.Add(footer);
            Content=root;
            Loaded+=async (_,__)=>{search.Focus();await Populate();};
            Closed+=(_,__)=>closed=true;
            search.TextChanged+=(_,__)=>Refresh();
            search.PreviewKeyDown+=(_,e)=>
            {
                if(e.Key==Key.Enter && add.IsEnabled){AddSelected();e.Handled=true;}
                else if(e.Key==Key.Down && candidates.Items.Count>0)
                {
                    if(candidates.SelectedIndex<0)candidates.SelectedIndex=0;
                    candidates.ScrollIntoView(candidates.SelectedItem);candidates.Focus();e.Handled=true;
                }
            };
            candidates.SelectionChanged+=(_,__)=>UpdateControls();
            exclusions.SelectionChanged+=(_,__)=>UpdateControls();
            candidates.MouseDoubleClick+=(_,e)=>
            {
                if(e.OriginalSource is DependencyObject origin &&
                    ItemsControl.ContainerFromElement(candidates,origin) is ListBoxItem)AddSelected();
            };
            candidates.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter && add.IsEnabled){AddSelected();e.Handled=true;}};
            exclusions.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Delete && remove.IsEnabled){RemoveSelected();e.Handled=true;}};
            Refresh();
        }

        static ListBox MakeList(SettingsTheme theme,string label)
        {
            var list=new ListBox {Background=theme.Field,Foreground=theme.Text,BorderBrush=theme.Line,
                BorderThickness=new Thickness(1),Padding=new Thickness(3),
                SelectionMode=SelectionMode.Single,DisplayMemberPath=nameof(ExcludedApplication.Label)};
            AutomationProperties.SetName(list,label);
            ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
            return list;
        }

        static Button Button(string label,Action action,bool primary=false)
        {
            var button=new Button {Content=label,MinHeight=33,Margin=new Thickness(0,0,6,0)};
            button.SetResourceReference(StyleProperty,primary?"RingPrimary":"RingButton");
            button.Click+=(_,__)=>action();
            return button;
        }

        async Task Populate()
        {
            if(loading || closed)return;
            loading=true;unavailable=false;Refresh();
            try {catalog=await load()??Array.Empty<ExcludedApplication>();}
            catch(Exception e) when(ExclusionCatalog.IsReadError(e)) {unavailable=true;}
            finally {loading=false;if(!closed)Refresh();}
        }

        void Refresh()
        {
            string keep=(candidates.SelectedItem as ExcludedApplication)?.Program;
            if(loading)status.Text="Загружаю список приложений Windows…";
            var found=ExclusionCatalog.Filter(catalog,search.Text,selectedPrograms);
            candidates.ItemsSource=found;
            candidates.SelectedItem=found.FirstOrDefault(x=>string.Equals(x.Program,keep,StringComparison.OrdinalIgnoreCase));
            if(candidates.SelectedIndex<0 && found.Length>0 && !string.IsNullOrWhiteSpace(search.Text))candidates.SelectedIndex=0;
            exclusions.ItemsSource=selectedPrograms.Select(p=>catalog.FirstOrDefault(
                a=>string.Equals(a.Program,p,StringComparison.OrdinalIgnoreCase))??new ExcludedApplication(p,p)).ToArray();
            if(exclusions.Items.Count==0)
                AutomationProperties.SetHelpText(exclusions,profileMode?"Нет профилей. Используется общий набор команд.":"Список пуст. Кольцо доступно во всех приложениях.");
            else
                AutomationProperties.SetHelpText(exclusions,"Выберите приложение и нажмите «Убрать».");
            if(!loading)status.Text=unavailable?"Не удалось прочитать список. Запустите приложение и обновите список или выберите EXE.":
                found.Length==0?"Не видно нужного приложения? Запустите его и нажмите «Обновить список».":
                "В списке открытые приложения и ярлыки из «Пуска».";
            UpdateControls();
        }

        void UpdateControls()
        {
            add.IsEnabled=candidates.SelectedItem is ExcludedApplication && selectedPrograms.Count<Limit;
            remove.IsEnabled=exclusions.SelectedItem is ExcludedApplication;
        }

        void AddSelected()
        {
            if(candidates.SelectedItem is ExcludedApplication app)AddProgram(app.Program);
        }

        bool AddProgram(string program)
        {
            if(!Rules.ExecutableName(program,out var name) ||
                selectedPrograms.Contains(name,StringComparer.OrdinalIgnoreCase))return false;
            if(profileMode && !ExclusionCatalog.IsProfileProgram(name))
            {
                status.Text="Выберите само приложение, а не общий системный процесс.";
                return false;
            }
            if(selectedPrograms.Count>=Limit)
            {
                status.Text="Можно добавить до "+Limit+" приложений.";
                return false;
            }
            selectedPrograms.Add(name);Refresh();
            exclusions.SelectedItem=exclusions.Items.Cast<ExcludedApplication>().FirstOrDefault(
                a=>string.Equals(a.Program,name,StringComparison.OrdinalIgnoreCase));
            return true;
        }

        void RemoveSelected()
        {
            if(exclusions.SelectedItem is ExcludedApplication app)
            {
                selectedPrograms.RemoveAll(p=>string.Equals(p,app.Program,StringComparison.OrdinalIgnoreCase));Refresh();
                if(exclusions.Items.Count>0)exclusions.SelectedIndex=0;
            }
        }

        void ChooseFile()
        {
            var picker=new Microsoft.Win32.OpenFileDialog
            {Title=profileMode?"Выберите приложение для профиля":"Выберите программу для исключения",Filter="Программы (*.exe)|*.exe",CheckFileExists=true};
            if(picker.ShowDialog(this)==true)AddProgram(Path.GetFileName(picker.FileName));
        }

#if VALIDATE
        internal Task TestPopulate()=>Populate();
        internal void TestSearch(string text)=>search.Text=text;
        internal int TestResultCount=>candidates.Items.Count;
        internal void TestPickFirst(){candidates.SelectedIndex=0;AddSelected();}
        internal void TestRemoveFirst(){exclusions.SelectedIndex=0;RemoveSelected();}
#endif
    }
}
