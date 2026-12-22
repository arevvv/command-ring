#if VALIDATE
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CommandRing
{
    internal static class HoldModeSettingsValidation
    {
        internal static int Run(string output)
        {
            Directory.CreateDirectory(output);
            string log=Path.Combine(output,"hold-mode-settings-qa.log");
            File.WriteAllText(log,"");
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
            app.Startup+=(_,__) =>
            {
                try
                {
                    int checks=0;
                    Action<bool,string> check=(yes,name)=>
                    {
                        if(!yes)throw new InvalidOperationException(name);
                        checks++;File.AppendAllText(log,"OK "+name+Environment.NewLine);
                    };

                    var baseline=RingConfig.Defaults();
                    baseline.Theme=SettingsTheme.Cyberpunk;
                    baseline.GestureHotkey="Mouse5";
                    baseline.Appearance=new RingAppearance {SizePercent=124,CornerRadius=5,GapPercent=135,OpacityPercent=91};
                    baseline.ExcludedPrograms=new[]{"calc.exe"};
                    baseline.Profiles=new[]{new AppProfile{Program="notepad.exe",Count=6,Slots=RingConfig.Defaults().Slots}};
                    RingConfig saved=null;
                    var w=new SettingsWindow(baseline,true,c=>{saved=c;return null;});
                    var press=w.TestActivationChoice(false);
                    var hold=w.TestActivationChoice(true);
                    check(press.IsChecked==true&&hold.IsChecked==false,"old config defaults to a single selected press option");
                    check(Equals(press.Content,"По нажатию")&&Equals(hold.Content,"Пока удерживаю")&&
                          AutomationProperties.GetAutomationId(hold)=="RingActivationHold"&&
                          AutomationProperties.GetHelpText(hold).Contains("над сектором"),"two labeled, accessible choices with release semantics");
                    Render(w,output,"settings-hold-mode-press.png",860,620,96);

                    Click(hold);
                    check(hold.IsChecked==true&&press.IsChecked==false&&w.TestActivationHint.Contains("над сектором")&&
                          w.TestActivationHint.Contains("Esc"),"native radio click selects Hold and updates instructions");
                    CheckVisualSelection(w,hold,press,check);
                    check(saved==null&&!baseline.HoldToOpen,"radio selection edits only the draft");
                    check(w.TestBinding==baseline.Hotkey&&w.TestGesture=="Mouse5"&&w.TestGestureCue.Contains("Отдельная"),"hold never rebinds the separate mouse gesture");
                    Render(w,output,"settings-hold-mode-compact125.png",512,470,120);
                    check(w.TestAppearanceScroll.ScrollableHeight>0&&FullyInside(press,w.TestAppearanceScroll)&&
                          FullyInside(hold,w.TestAppearanceScroll),"both options are reachable at 640 physical pixels / 125 percent");
                    check(FullyInside(FindVisual<TextBlock>(press,t=>t.Text=="По нажатию"),press)&&
                          FullyInside(FindVisual<TextBlock>(hold,t=>t.Text=="Пока удерживаю"),hold),
                          "both Russian labels fit their compact segments");

                    w.TestName="General local";
                    w.TestSwitchProfile(0);w.TestName="Notepad local";w.TestSetCount(7);
                    w.TestAppearanceTab(true);
                    check(!hold.IsVisible&&w.TestIsAppearance,"global mode is hidden outside Commands");
                    w.TestAppearanceSlider(1).Value=8;
                    w.TestAppearanceTab(false);
                    check(hold.IsChecked==true&&w.TestName=="Notepad local"&&w.TestActiveCount==7,"hold and per-profile command drafts survive switching tabs");
                    w.TestSwitchProfile(-1);
                    check(hold.IsChecked==true&&w.TestName=="General local","mode is global across profiles");
                    w.TestTheme(SettingsTheme.Lilac);
                    Render(w,output,"settings-hold-mode-lilac.png",860,620,96);
                    CheckVisualSelection(w,hold,press,check);
                    Click(FindButton(w,"Сохранить"));
                    check(saved!=null&&saved.HoldToOpen&&saved.Hotkey==baseline.Hotkey&&saved.GestureHotkey=="Mouse5",
                          "actual Save button persists Hold without changing trigger or gesture");
                    check(saved.Slots[0].Label=="General local"&&saved.Profiles[0].Slots[0].Label=="Notepad local"&&
                          saved.Profiles[0].Count==7&&saved.Theme==SettingsTheme.Lilac&&saved.Appearance.CornerRadius==8&&
                          saved.ExcludedPrograms.SequenceEqual(new[]{"calc.exe"}),"save preserves themes, appearance, exclusions and independent command drafts");

                    bool canceledSave=false;
                    var cancel=new SettingsWindow(saved,true,_=>{canceledSave=true;return null;});
                    check(cancel.TestActivationChoice(true).IsChecked==true,"reopening a saved Hold config selects Hold");
                    Click(cancel.TestActivationChoice(false));
                    check(cancel.TestActivationChoice(true).IsChecked==false&&cancel.TestActivationHint.Contains("останется"),
                          "switching back restores press guidance and unchecks Hold");
                    Layout(cancel,860,620);
                    Click(FindButton(cancel,"Отмена"));
                    check(!canceledSave&&saved.HoldToOpen,"actual Cancel button discards the mode draft");

                    var reset=new SettingsWindow(saved,true,_=>null);
                    reset.TestAppearanceTab(true);reset.TestResetAppearance();reset.TestAppearanceTab(false);
                    check(reset.TestActivationChoice(true).IsChecked==true,"appearance reset does not touch activation mode");
                    reset.TestSwitchProfile(0);reset.TestResetCommands();
                    check(reset.TestActivationChoice(true).IsChecked==true,"per-app command reset does not touch global mode");
                    reset.TestSwitchProfile(-1);reset.TestResetCommands();
                    check(reset.TestActivationChoice(false).IsChecked==true&&reset.TestActivationChoice(true).IsChecked==false&&saved.HoldToOpen,
                          "general defaults restore Press only in the draft");
                    reset.Close();

                    foreach(string binding in new[]{"Mouse4","Middle"})
                    {
                        var mouse=RingConfig.Defaults();mouse.Hotkey=binding;mouse.GestureHotkey="Mouse5";mouse.HoldToOpen=true;
                        RingConfig candidate=null;
                        var m=new SettingsWindow(mouse,true,c=>{candidate=c;return null;});
                        check(m.TestActivationChoice(true).IsChecked==true,"Hold is offered on "+binding);
                        Click(m.TestActivationChoice(false));
                        m.TestSave();
                        check(candidate!=null&&!candidate.HoldToOpen&&candidate.Hotkey==binding&&candidate.GestureHotkey=="Mouse5",
                              "turning Hold off saves Press on "+binding+" without recapturing either mouse binding");
                    }

                    File.AppendAllText(log,"PASS "+checks+" hold mode WPF settings checks"+Environment.NewLine);
                    app.Shutdown(0);
                }
                catch(Exception e)
                {
                    File.AppendAllText(log,e.ToString()+Environment.NewLine);
                    app.Shutdown(1);
                }
            };
            return app.Run();
        }

        static void Click(ButtonBase button)
        {
            if(button==null)throw new InvalidOperationException("Button absent in the Settings visual tree.");
            var implementation=button.GetType().GetMethod("OnClick",BindingFlags.Instance|BindingFlags.NonPublic);
            implementation.Invoke(button,Array.Empty<object>());
        }

        static Button FindButton(SettingsWindow w,string text)
        {
            Layout(w,860,620);
            return FindVisual<Button>((FrameworkElement)w.Content,b=>Equals(b.Content,text));
        }

        static T FindVisual<T>(DependencyObject root,Predicate<T> matches) where T:DependencyObject
        {
            if(root is T current&&matches(current))return current;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
            {
                var child=FindVisual(VisualTreeHelper.GetChild(root,i),matches);
                if(child!=null)return child;
            }
            return null;
        }

        static void CheckVisualSelection(SettingsWindow w,RadioButton selected,RadioButton other,Action<bool,string> check)
        {
            var accent=(SolidColorBrush)w.Resources["CrAccent"];
            var selectedBrush=(SolidColorBrush)((Border)selected.Template.FindName("surface",selected)).BorderBrush;
            var otherBrush=(SolidColorBrush)((Border)other.Template.FindName("surface",other)).BorderBrush;
            check(selectedBrush.Color==accent.Color&&otherBrush.Color!=accent.Color,"visible selection uses the "+w.TestCurrentTheme+" theme accent");
        }

        static bool FullyInside(FrameworkElement child,FrameworkElement parent)
        {
            if(child==null||child.ActualWidth<=0||child.ActualHeight<=0)return false;
            Rect r=child.TransformToAncestor(parent).TransformBounds(new Rect(child.RenderSize));
            return r.Left>=-1&&r.Top>=-1&&r.Right<=parent.ActualWidth+1&&r.Bottom<=parent.ActualHeight+1;
        }

        static void Layout(SettingsWindow w,int width,int height)
        {
            var view=(FrameworkElement)w.Content;
            view.Measure(new Size(width,height));view.Arrange(new Rect(0,0,width,height));view.UpdateLayout();
        }

        static void Render(SettingsWindow w,string output,string filename,int width,int height,int dpi)
        {
            Layout(w,width,height);
            w.TestAppearanceScroll.ScrollToBottom();
            Layout(w,width,height);
            var view=(FrameworkElement)w.Content;
            var map=new RenderTargetBitmap((int)Math.Ceiling(width*dpi/96.0),(int)Math.Ceiling(height*dpi/96.0),
                dpi,dpi,PixelFormats.Pbgra32);
            map.Render(view);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(map));
            using(var target=File.Create(Path.Combine(output,filename)))encoder.Save(target);
        }
    }
}
#endif
