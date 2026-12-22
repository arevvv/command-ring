#if VALIDATE
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CommandRing
{
    internal static class AppearanceSettingsValidation
    {
        internal static int Run(string output)
        {
            Directory.CreateDirectory(output);
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
            app.Startup+=(_,__) =>
            {
                string log=Path.Combine(output,"appearance-settings-qa.log");
                try
                {
                    int checks=0;
                    Action<bool,string> check=(yes,name)=>{
                        if(!yes)throw new InvalidOperationException(name);
                        checks++;File.AppendAllText(log,"OK "+name+Environment.NewLine);
                    };
                    var baseline=RingConfig.Defaults();
                    baseline.Theme=SettingsTheme.Lilac;
                    baseline.Appearance=new RingAppearance {SizePercent=111,CornerRadius=3,GapPercent=120,OpacityPercent=92};
                    baseline.Profiles=new[]{new AppProfile{Program="notepad.exe",Count=6,Slots=RingConfig.Defaults().Slots}};
                    baseline.ExcludedPrograms=new[]{"calc.exe"};
                    RingConfig saved=null;
                    var w=new SettingsWindow(baseline,true,c=>{saved=c;return null;});
                    var view=(FrameworkElement)w.Content;
                    w.TestName="General local";
                    w.TestSwitchProfile(0);w.TestName="Notepad local";w.TestSetCount(7);
                    w.TestTheme(SettingsTheme.Cyberpunk);
                    var preview=w.TestSharedPreview;
                    w.TestAppearanceTab(true);
                    check(w.TestIsAppearance,"routed Appearance toggle opens the slider card");
                    check(w.TestAppearanceDraft.SizePercent==111&&w.TestAppearanceDraft.CornerRadius==3&&
                          w.TestAppearanceDraft.GapPercent==120&&w.TestAppearanceDraft.OpacityPercent==92,"draft opens at saved appearance");
                    Render(view,output,"settings-appearance-default.png",860,620,96);
                    int[] min={80,0,50,80},max={150,12,180,100};
                    for(int i=0;i<4;i++){var slider=w.TestAppearanceSlider(i);
                        check(slider.Minimum==min[i]&&slider.Maximum==max[i]&&slider.SmallChange==1&&slider.IsSnapToTickEnabled,
                            "slider "+i+" exact range and keyboard step");
                        var track=(System.Windows.Controls.Primitives.Track)slider.Template.FindName("PART_Track",slider);
                        check(track!=null&&track.Thumb!=null&&Math.Abs(track.Value-slider.Value)<.01,"slider "+i+" real WPF Track binds the draft");
                    }
                    w.TestAppearanceSlider(0).Value=80;
                    Render(view,output,"settings-appearance-small.png",860,620,96);
                    double small=w.TestPreviewDiameter;
                    w.TestAppearanceSlider(0).Value=150;
                    double large=w.TestPreviewDiameter;
                    check(large>small&&Math.Abs(large/nullSafe(small)-150.0/80.0)<.01,"same preview scales proportionally from 80 to 150");
                    check(large<=w.TestAvailablePreviewWidth+.1,"largest live preview stays in its measured column");
                    w.TestAppearanceSlider(1).Value=12;
                    w.TestAppearanceSlider(2).Value=180;
                    w.TestAppearanceSlider(3).Value=80;
                    check(w.TestAppearanceLabel(0)=="150% · 510 DIP"&&w.TestAppearanceLabel(1)=="12 DIP"&&
                          w.TestAppearanceLabel(2)=="180%"&&w.TestAppearanceLabel(3)=="80%","all four numeric badges update immediately");
                    check(w.TestAppearanceDraft.SizePercent==150&&w.TestAppearanceDraft.CornerRadius==12&&
                          w.TestAppearanceDraft.GapPercent==180&&w.TestAppearanceDraft.OpacityPercent==80,"all four sliders update the draft");
                    check(baseline.Appearance.SizePercent==111&&baseline.Theme==SettingsTheme.Lilac&&saved==null,"editing neither mutates source nor saves silently");
                    Render(view,output,"settings-appearance-compact125.png",512,470,120);
                    check(w.TestAppearanceScroll.ScrollableHeight>0,"compact 640 physical pixels at 125 percent can scroll");
                    check(w.TestPreviewDiameter<=w.TestAvailablePreviewWidth+.1,"compact maximum preview fits");
                    w.TestAppearanceTab(false);
                    check(!w.TestIsAppearance&&ReferenceEquals(preview,w.TestSharedPreview),"commands and appearance share one instance");
                    check(w.TestName=="Notepad local"&&w.TestActiveCount==7,"command profile draft survives tab switch");
                    w.TestAppearanceTab(true);
                    check(w.TestAppearanceDraft.GapPercent==180,"appearance draft survives tab switch");
                    w.TestResetAppearance();
                    check(w.TestAppearanceDraft.SizePercent==100&&w.TestAppearanceDraft.CornerRadius==0&&
                          w.TestAppearanceDraft.GapPercent==100&&w.TestAppearanceDraft.OpacityPercent==100,"reset only appearance yields four defaults");
                    check(w.TestCurrentTheme==SettingsTheme.Cyberpunk&&w.TestExcludedPrograms().SequenceEqual(new[]{"calc.exe"}),"reset leaves theme and exclusions untouched");
                    w.TestAppearanceSlider(0).Value=127;w.TestAppearanceSlider(1).Value=7;
                    w.TestAppearanceSlider(2).Value=141;w.TestAppearanceSlider(3).Value=84;
                    w.TestSave();
                    check(saved!=null&&saved.Appearance.IsValid&&!ReferenceEquals(saved.Appearance,baseline.Appearance)&&
                          saved.Appearance.SizePercent==127&&saved.Appearance.CornerRadius==7&&
                          saved.Appearance.GapPercent==141&&saved.Appearance.OpacityPercent==84,"Save sends a detached Appearance snapshot");
                    check(saved.Slots[0].Label=="General local"&&saved.Profiles[0].Slots[0].Label=="Notepad local"&&saved.Profiles[0].Count==7,
                          "Save preserves both independent command drafts");
                    check(saved.Hotkey==baseline.Hotkey&&saved.GestureHotkey==baseline.GestureHotkey&&saved.Theme==SettingsTheme.Cyberpunk,
                          "Save retains hotkeys and selected theme");
                    bool cancelledSave=false;
                    var cancel=new SettingsWindow(baseline,true,_=>{cancelledSave=true;return null;});
                    cancel.TestAppearanceTab(true);cancel.TestAppearanceSlider(3).Value=80;cancel.Close();
                    check(!cancelledSave&&baseline.Appearance.OpacityPercent==92,"closing without saving never writes appearance");
                    File.AppendAllText(log,"PASS "+checks+" settings appearance UI checks"+Environment.NewLine);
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

        static double nullSafe(double width)=>Math.Max(.001,width);
        static void Render(FrameworkElement view,string output,string filename,int width,int height,int dpi)
        {
            view.Measure(new Size(width,height));view.Arrange(new Rect(0,0,width,height));view.UpdateLayout();
            var map=new RenderTargetBitmap((int)Math.Ceiling(width*dpi/96.0),(int)Math.Ceiling(height*dpi/96.0),
                dpi,dpi,PixelFormats.Pbgra32);
            map.Render(view);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(map));
            using(var target=File.Create(Path.Combine(output,filename)))encoder.Save(target);
        }
    }
}
#endif
