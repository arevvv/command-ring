#if VALIDATE
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace CommandRing
{
    internal static class SettingsValidation
    {
        internal static void Run(string output)
        {
            Directory.CreateDirectory(output);
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
            app.Startup+=async (_,__)=>
            {
                var log=Path.Combine(output,"settings-qa.log");
                try
                {
                    var baseline=RingConfig.Defaults();
                    // Preview data is entirely synthetic. No runtime configuration paths are opened.
                    baseline.Slots[0].Label="Копировать";
                    baseline.Slots[1].Label="Вставить";
                    baseline.Slots[2].Value=@"C:\Windows\explorer.exe";
                    baseline.Slots[3].Value=@"C:\Windows\System32\notepad.exe";
                    baseline.Slots[4].Value=@"C:\Windows\System32\calc.exe";
                    baseline.Slots[5]=new Slot("GitHub","url","https://github.com/");
                    var settings=new SettingsWindow(baseline,true,_=>throw new InvalidOperationException("Preview must not save."));
                    var view=(FrameworkElement)settings.Content;
                    Check(baseline.ActiveCount==8 && baseline.Slots.Length==12 && settings.TestActiveCount==8);
                    settings.TestSetCount(3);
                    Check(settings.TestActiveCount==3 && settings.TestSelectedIndex==0);
                    Render(view,output,"settings-3-sectors.png",860,610,96);
                    Render(new RingSurface(baseline.Slots.Take(3).ToArray(),true,SettingsTheme.Resolve(SettingsTheme.Graphite)),
                        output,"ring-3-sectors.png",340,340,96);
                    settings.TestSetCount(12);
                    settings.TestClickSector(11);
                    Check(settings.TestActiveCount==12 && settings.TestSelectedIndex==11);
                    settings.TestName="Заметки";
                    settings.TestKind(1);
                    settings.TestValue="https://example.test/notes";
                    settings.TestTheme(SettingsTheme.Cyberpunk);
                    Render(view,output,"settings-12-sectors.png",860,610,96);
                    Render(view,output,"settings-12-compact125.png",640,500,120);
                    var sampleRing=baseline.Slots.Select(s=>new Slot(s.Label,s.Kind,s.Value)).ToArray();
                    sampleRing[11]=new Slot("Заметки","url","https://example.test/notes");
                    var livePreview=new RingSurface(sampleRing,true,SettingsTheme.Resolve(SettingsTheme.Cyberpunk));
                    using(var previewSource=TrayController.CreateSink())
                    {
                        var arrow = new KeyEventArgs(Keyboard.PrimaryDevice,previewSource,Environment.TickCount,Key.Left)
                            {RoutedEvent=Keyboard.KeyDownEvent};
                        livePreview.RaiseEvent(arrow);
                        Check(arrow.Handled);
                    }
                    Render(livePreview,output,"ring-12-sectors.png",340,340,96);
                    settings.TestSetCount(3);
                    Check(settings.TestSelectedIndex==2 && settings.TestName=="Проводник");
                    settings.TestSector(11);
                    Check(settings.TestSelectedIndex==2);
                    settings.TestSetCount(12);
                    settings.TestClickSector(11);
                    Check(settings.TestName=="Заметки" && settings.TestValue=="https://example.test/notes");
                    using(var geometrySource=TrayController.CreateSink())
                    {
                        Check(settings.TestRouteRingKey(geometrySource,Key.D9) && settings.TestSelectedIndex==8);
                        Check(settings.TestRouteRingKey(geometrySource,Key.Right) && settings.TestSelectedIndex==9);
                        Check(settings.TestRouteRingKey(geometrySource,Key.Right) && settings.TestSelectedIndex==10);
                        Check(settings.TestRouteRingKey(geometrySource,Key.Right) && settings.TestSelectedIndex==11);
                        Check(settings.TestRouteRingKey(geometrySource,Key.Right) && settings.TestSelectedIndex==0);
                        Check(!settings.TestRouteRingKey(geometrySource,Key.Tab));
                    }
                    settings.TestSetCount(8);
                    settings.TestClickSector(0);
                    settings.TestTheme(SettingsTheme.Graphite);
                    Render(view,output,"settings-graphite.png",860,610,96);
                    settings.TestTheme(SettingsTheme.Lilac);
                    Check(settings.TestCurrentTheme==SettingsTheme.Lilac && baseline.Theme==SettingsTheme.Graphite);
                    Render(view,output,"settings-lavender.png",860,610,96);
                    settings.TestTheme(SettingsTheme.Emerald);
                    Check(settings.TestCurrentTheme==SettingsTheme.Emerald);
                    Render(view,output,"settings-emerald.png",860,610,96);
                    settings.TestTheme(SettingsTheme.Amber);
                    Check(settings.TestCurrentTheme==SettingsTheme.Amber);
                    Render(view,output,"settings-amber.png",860,610,96);
                    settings.TestTheme(SettingsTheme.Cyberpunk);
                    Check(settings.TestCurrentTheme==SettingsTheme.Cyberpunk);
                    Render(view,output,"settings-cyberpunk.png",860,610,96);

                    settings.TestChooseCustom();
                    await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    Check(settings.TestActionListening && settings.TestAction=="Ctrl+C");
                    Render(view,output,"settings-custom-capture.png",860,610,96);
                    Check(!settings.TestActionKey(3,0x20) && settings.TestActionMessage.Contains("открывает кольцо"));
                    Check(!settings.TestActionKey(1,0x73) && settings.TestActionListening);
                    settings.TestCancel();
                    Check(!settings.TestCapturing && settings.TestAction=="Ctrl+C");
                    settings.TestChooseCustom();
                    await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    Check(settings.TestActionKey(6,(uint)'S') && !settings.TestCapturing && settings.TestAction=="Ctrl+Shift+S");
                    Check(settings.TestBinding==baseline.Hotkey);
                    Render(view,output,"settings-custom-assigned.png",860,610,96);
                    settings.TestClickSector(1);
                    Check(settings.TestAction=="Ctrl+V");
                    settings.TestClickSector(0);
                    Check(settings.TestAction=="Ctrl+Shift+S");
                    settings.TestArmAction();
                    using(var customSource=TrayController.CreateSink())
                    {
                        Check(settings.TestRouteMouse(MouseButton.XButton2) && settings.TestActionListening);
                        Check(settings.TestRouteKey(customSource,Key.Escape,true) && !settings.TestActionListening &&
                              settings.TestAction=="Ctrl+Shift+S");
                        Check(settings.TestRouteKey(customSource,Key.Escape,false));
                        settings.TestArmAction();
                        Check(settings.TestRouteKey(customSource,Key.F7,true) && !settings.TestActionListening && settings.TestAction=="F7");
                        Check(settings.TestRouteKey(customSource,Key.F7,false));
                    }
                    settings.TestTheme(SettingsTheme.Graphite);
                    Check(!settings.TestCapturing && settings.TestBinding=="Ctrl+Alt+Space");
                    settings.TestArm();
                    Check(settings.TestCapturing);
                    Render(view,output,"settings-capture.png",860,610,96);
                    Check(!settings.TestMouse(0,PointerButton.Left) && settings.TestCapturing);
                    settings.TestCancel();
                    Check(!settings.TestCapturing && settings.TestBinding==baseline.Hotkey);
                    settings.TestArm();
                    Check(settings.TestKey(3,0x4B) && !settings.TestCapturing && settings.TestBinding=="Ctrl+Alt+K");
                    settings.TestArm();
                    Check(settings.TestMouse(1,PointerButton.X2) && settings.TestBinding=="Alt+Mouse5");
                    settings.TestArm();
                    Check(settings.TestMouse(0,PointerButton.Middle) && settings.TestBinding=="Middle");
                    settings.TestArm();
                    Check(!settings.TestKey(1,0x73) && settings.TestCapturing && settings.TestBinding=="Middle");
                    settings.TestCancel();
                    settings.TestName="Черновик";
                    settings.TestClickSector(2);
                    Check(settings.TestSelectedIndex==2 && settings.TestName=="Проводник");
                    settings.TestValue=@"C:\Windows\System32\notepad.exe";
                    settings.TestKind(1);
                    settings.TestValue="https://example.test/";
                    settings.TestKind(0);
                    Check(settings.TestValue==@"C:\Windows\System32\notepad.exe");
                    settings.TestClickSector(0);
                    Check(settings.TestName=="Черновик");
                    settings.TestClickSector(2);
                    Check(settings.TestValue==@"C:\Windows\System32\notepad.exe");
                    settings.TestTheme(SettingsTheme.Lilac);
                    Render(view,output,"settings-compact125.png",640,500,120);
                    using(var source=TrayController.CreateSink())
                    {
                        Check(settings.TestRouteRingKey(source,Key.D8) && settings.TestSelectedIndex==7);
                        Check(settings.TestRouteRingKey(source,Key.Right) && settings.TestSelectedIndex==0);
                        Check(!settings.TestRouteRingKey(source,Key.Tab));
                    }
                    // Raise real WPF routed input events from the capture button, no global input.
                    // The environment must be idle so Keyboard.Modifiers is not affected by another key.
                    if(Keyboard.Modifiers!=ModifierKeys.None) throw new InvalidOperationException("Modifiers held during QA.");
                    using(var source=TrayController.CreateSink())
                    {
                        settings.TestClickCapture();
                        Check(settings.TestCapturing && settings.TestBinding=="Middle");
                        Check(!settings.TestRouteMouse(MouseButton.Left) && settings.TestCapturing);
                        Check(settings.TestRouteKey(source,Key.Escape,true) && !settings.TestCapturing && settings.TestBinding=="Middle");
                        Check(settings.TestRouteKey(source,Key.Escape,false));
                        settings.TestClickCapture();
                        Check(settings.TestRouteKey(source,Key.F8,true) && settings.TestBinding=="F8" && !settings.TestCapturing);
                        Check(settings.TestRouteKey(source,Key.F8,true) && settings.TestBinding=="F8");
                        Check(settings.TestRouteKey(source,Key.F8,false));
                        settings.TestClickCapture();
                        Check(settings.TestRouteMouse(MouseButton.XButton1) && settings.TestBinding=="Mouse4" && !settings.TestCapturing);
                    }
                    settings.Close();
                    Check(baseline.Slots[0].Label=="Копировать" && baseline.Theme==SettingsTheme.Graphite);
                    var store=new RingStore(Path.Combine(output,"synthetic-config"));
                    store.Save(baseline);
                    var saveSettings=new SettingsWindow(baseline,true,candidate=>{store.Save(candidate);return null;});
                    saveSettings.TestTheme(SettingsTheme.Cyberpunk);
                    saveSettings.TestSetCount(12);
                    saveSettings.TestClickSector(11);
                    saveSettings.TestName="Скрытый сектор";
                    saveSettings.TestKind(1);
                    saveSettings.TestValue="https://example.test/kept";
                    saveSettings.TestSetCount(3);
                    Check(saveSettings.TestSelectedIndex==2);
                    saveSettings.TestClickSector(0);
                    saveSettings.TestArmAction();
                    Check(saveSettings.TestActionKey(6,(uint)'S'));
                    saveSettings.TestName="Изменено";
                    saveSettings.TestSave();
                    var restored=store.Load(out var recovered);
                    Check(!recovered && restored.Theme==SettingsTheme.Cyberpunk && restored.Slots[0].Label=="Изменено" &&
                          restored.Slots[0].Value=="Ctrl+Shift+S" && restored.ActiveCount==3 && restored.ActiveSlots.Length==3 &&
                          restored.Slots.Length==12 && restored.Slots[11].Label=="Скрытый сектор" &&
                          restored.Slots[11].Value=="https://example.test/kept");
                    var reopen=new SettingsWindow(restored,true,_=>throw new InvalidOperationException("Reopen read must not save."));
                    Check(reopen.TestActiveCount==3);
                    reopen.TestSetCount(12);
                    reopen.TestClickSector(11);
                    Check(reopen.TestName=="Скрытый сектор" && reopen.TestValue=="https://example.test/kept");
                    reopen.Close();
                    string storeFile=Path.Combine(output,"synthetic-config","settings.json");
                    string badCount=File.ReadAllText(storeFile).Replace("\"ActiveCount\":3","\"ActiveCount\":99");
                    Check(badCount.Contains("\"ActiveCount\":99"));
                    File.WriteAllText(storeFile,badCount);
                    Check(store.Load(out var badSettings).ActiveCount==3 && badSettings && store.LastLoad==StorageLoad.Backup && File.ReadAllText(storeFile)==badCount);
                    File.WriteAllText(log,"PASS defaults, idle/capture render, cancel, keyboard/modified side/middle, rejected LMB and reserved system chord, five palettes + 3/12 real rings, settings and 125% compact rendering, hide/restore after reopening, invalid count intact with fallback, routed selection 9–12, custom menu auto-recording/source conflict/protected chords/Esc/sector persistence, select clickable/keyboard slots, preserve label/path across changes, cancel isolation and theme persistence. Real WPF Click/PreviewKeyDown/PreviewKeyUp/PreviewMouseDown routing with simulated focus (no physical input).\nDONE\n");
                }
                catch(Exception e){File.WriteAllText(log,"ERROR "+e.ToString());}
                finally {app.Shutdown();}
            };
            app.Run();
        }

        static void Check(bool state, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            if(!state)throw new InvalidOperationException("Settings test failed at line " + line);
        }

        static void Render(FrameworkElement view,string output,string filename,double width,double height,int dpi)
        {
            view.Measure(new Size(width,height));
            view.Arrange(new Rect(0,0,width,height));
            view.UpdateLayout();
            int pixelW=(int)Math.Round(width*dpi/96d), pixelH=(int)Math.Round(height*dpi/96d);
            var bmp=new RenderTargetBitmap(pixelW,pixelH,dpi,dpi,PixelFormats.Pbgra32);
            bmp.Render(view);
            var encode=new PngBitmapEncoder(); encode.Frames.Add(BitmapFrame.Create(bmp));
            using(var file=File.Create(Path.Combine(output,filename))) encode.Save(file);
        }
    }
}
#endif
