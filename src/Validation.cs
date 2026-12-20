#if VALIDATE
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;

namespace CommandRing
{
    internal static class Validation
    {
        static void Check(bool state,string text)
        {
            if(!state)throw new InvalidOperationException(text);
            Add("OK "+text);
        }

        static string log;
        static void Add(string s)=>File.AppendAllText(log,s+Environment.NewLine);
        internal static void Run(string output)
        {
            Directory.CreateDirectory(output);
            log=Path.Combine(output,"qa.log");
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
            app.Startup+=async (_,__) =>
            {
                try {await Test(output);Add("DONE");}
                catch(Exception e){Add("ERROR "+e.ToString());}
                finally {app.Shutdown();}
            };
            app.Run();
        }

        static async Task Test(string dir)
        {
            var c=RingConfig.Defaults();
            Check(Rules.Validate(c,true,out _),"default eight shown; saved twelve slots, no arguments");
            Check(!Rules.Url("http://example.test/",out _) && !Rules.Url("https://a@example.test/",out _) &&
                !Rules.Url("https://@example.test/",out _) && !Rules.Url("file:///C:/test",out _) &&
                Rules.Url("https://example.test/one?q=ok",out _),"HTTPS only, no userinfo, no file links");
            Check(!Rules.AppPath(@"\\host\share\x.exe",false,out _) &&
                !Rules.AppPath(@"C:\a.exe ""args""",false,out _) &&
                !Rules.AppPath(@"C:\x.cmd",false,out _) && !Rules.AppPath(@"C:\x.exe:y.exe",false,out _),
                "reject UNC, argument strings, shell/batch and streams");
            c.Slots[0].Value="Ctrl+W";
            Check(!Rules.Validate(c,true,out _),"protected close-window action rejected");
            c=RingConfig.Defaults();
            var isolated=Path.Combine(dir,"config");
            var store=new RingStore(isolated);
            c.Slots[0].Label="Проверка";
            store.Save(c);
            c.Slots[0].Label="Проверка 2";
            store.Save(c);
            var saved=store.Load(out bool bad);
            Check(!bad && saved.Slots[0].Label=="Проверка 2" && saved.Hotkey==c.Hotkey,"settings survive atomic replace");
            File.WriteAllText(Path.Combine(isolated,"settings.json"),"invalid synthetic config");
            Check(store.Load(out bad).Slots.Length==12 && bad,"corrupt file falls back without rewriting");

            var offscreen=new PixelRect(-1600,80,0,980);
            Check(Native.PositionFor(new PixelPoint(-1599,81),offscreen,340,120).Left==-1600 &&
                Native.PositionFor(new PixelPoint(-1,979),offscreen,340,120).Top==555,
                "125% left-monitor work area clamps at both corners");
            foreach(uint dpi in new uint[]{96,120,144,192})
            {
                var fit=Native.PositionFor(new PixelPoint(-1,979),offscreen,340,dpi);
                Check(fit.Right<=0&&fit.Bottom<=980&&fit.Left>=-1600&&fit.Top>=80 &&
                    fit.Width==(int)Math.Round(340*dpi/96d),"placement at "+dpi+" DPI (synthetic)");
            }
            Check(Native.PositionFor(new PixelPoint(18,20),new PixelRect(0,0,95,80),340,192).Width==80,
                "small work areas scale down rather than spill offscreen");
            for(int count=3;count<=12;count++)
            {
                for(int i=0;i<count;i++)
                {
                    double angle=RingSurface.SectorAngle(i,count);
                    Check(RingSurface.Hit(RingSurface.Polar(angle,110),count)==i,
                        "pointer inside sector "+(i+1)+" of "+count);
                    Check(RingSurface.Hit(RingSurface.Polar(angle+180d/count,110),count)==-1,
                        "pointer in gap after sector "+(i+1)+" of "+count);
                }
            }
            Check(RingSurface.Hit(new Point(170,170))==-2 && RingSurface.Hit(new Point(3,3))==-1 &&
                RingSurface.Hit(RingSurface.Polar(22.5,110))==-1,"center, transparent outside and gaps are not dispatch targets");

            using(var first=TrayController.CreateSink())
            using(var second=TrayController.CreateSink())
            {
                string key=Rules.Hotkeys.FirstOrDefault(k=>Native.TryRegister(first.Handle,1,k));
                Check(key!=null,"real OS hotkey registration");
                Check(!Native.TryRegister(second.Handle,1,key),"occupied hotkey rejected");
                Check(Native.UnregisterHotKey(first.Handle,1)&&Native.TryRegister(second.Handle,2,key),
                    "released combination can be registered again");
                Native.UnregisterHotKey(second.Handle,2);
            }
            Check(ActionShortcut.Parse("Ctrl+C",out var copy) && !await Native.SendShortcut(default,copy,default),
                "no keyboard injection without a verified foreground target");
            Check(ActionShortcut.Parse("Shift+Ctrl+Alt+Right",out var chord) && chord.Display=="Ctrl+Alt+Shift+Right" &&
                  Native.TestShortcutEvents(chord)=="A2:0 A4:0 A0:0 27:1 27:3 A0:2 A4:2 A2:2" &&
                  Native.TestShortcutEvents(chord,4)=="27:3 A0:2 A4:2 A2:2" &&
                  Native.TestShortcutEvents(chord,7)=="A2:2" && Native.TestShortcutEvents(chord,0)=="",
                "balanced multi-modifier/extended key playback and release-only partial recovery");
            Check(ActionShortcut.Parse("Ctrl+Alt+Space",out var clash) && Trigger.Parse("Ctrl+Alt+Space",out var invocation) &&
                  clash.Conflicts(invocation) && !ActionShortcut.Parse("Alt+F4",out _) && !ActionShortcut.Parse("Ctrl+W",out _) &&
                  !ActionShortcut.Parse("A",out _) && !ActionShortcut.Parse("Win+F8",out _) && !ActionShortcut.Parse("Ctrl+Mouse4",out _),
                "custom action blocks exact invocation, OS/close shortcuts, bare typing and simulated mouse");
            Check(Trigger.Parse(" shift + Ctrl + K ",out var custom) && custom.Display=="Ctrl+Shift+K" && custom.Key=='K' &&
                !Trigger.Parse("Ctrl+Ctrl+K",out _) && (Trigger.Parse("A",out var singleLetter) && singleLetter.RequiresPlainKeyConfirmation) && !Trigger.Parse("Alt+F4",out _) &&
                !Trigger.Parse("Ctrl+C",out _) && !Trigger.Parse("LButton",out _) && !Trigger.Parse("RButton",out _) &&
                (Trigger.Parse("Middle",out var plainMiddle) && plainMiddle.RequiresPlainMouseConfirmation),"custom keyboard validation rejects unsafe, reserved and output-overlap chords");
            Trigger secondSide=default;
            Check(Trigger.Parse("Mouse4",out var side) && side.Mouse==PointerButton.X1 &&
                Trigger.Parse("Alt+Mouse5",out secondSide) && secondSide.Mouse==PointerButton.X2 &&
                Trigger.Parse("Shift+Middle",out var wheel) && wheel.Mouse==PointerButton.Middle,
                "custom side buttons and modified middle-wheel button can be parsed");
            using(var testing=TrayController.CreateSink())
            {
                Check(Native.TryRegister(testing.Handle,1,custom.Display),"real custom keyboard registration");
                Native.UnregisterHotKey(testing.Handle,1);
            }
            var pair=new MousePair();
            Check(pair.Feed(side,PointerButton.Left,true,0,false,true)==MouseDecision.Pass &&
                pair.Feed(side,PointerButton.X1,true,2,false,true)==MouseDecision.Pass &&
                pair.Feed(side,PointerButton.X1,true,0,true,true)==MouseDecision.Pass &&
                pair.Feed(side,PointerButton.X2,true,0,false,true)==MouseDecision.Pass,
                "unmatched, modified, injected and ordinary mouse events pass unchanged");
            Check(pair.Feed(side,PointerButton.X1,true,0,false,true)==MouseDecision.Consume &&
                pair.Feed(side,PointerButton.X1,true,0,false,true)==MouseDecision.Consume &&
                pair.Feed(side,PointerButton.X1,false,2,false,true)==MouseDecision.Trigger,
                "one exact physical down and paired up trigger once and consume both events");
            Check(pair.Feed(secondSide,PointerButton.X2,true,1,false,true)==MouseDecision.Consume,"modified side starts paired sequence");
            pair.Abandon();
            Check(pair.Feed(secondSide,PointerButton.X2,false,0,false,true)==MouseDecision.Consume &&
                pair.Feed(secondSide,PointerButton.X2,true,1,false,false)==MouseDecision.Pass,
                "when reconfigured or settings open, suppress only the already captured up and do not trigger");

            c=RingConfig.Defaults();
            var surface=new RingSurface(c.ActiveSlots,false);
            var events=new System.Collections.Generic.List<int>();
            surface.Pick=events.Add;
            var center=new Point(170,170);
            Point explorer=RingSurface.Polar(90,110), notepad=RingSurface.Polar(135,110);
            surface.TestClick(explorer,explorer);
            surface.TestClick(explorer,notepad);
            surface.TestClick(center,center);
            surface.TestClick(RingSurface.Polar(0,110),RingSurface.Polar(0,110));
            Check(events.SequenceEqual(new[]{2,-1}),
                "one action on a matching press/release, no dispatch on drag, center dismisses and disabled keys are ignored");

            var monitors=System.Windows.Forms.Screen.AllScreens;
            for(int i=0;i<monitors.Length;i++)
            {
                var work=monitors[i].WorkingArea;
                var point=new PixelPoint(work.Right-2,work.Bottom-2);
                var menu=new RingWindow(c.ActiveSlots,point,true);
                int calls=0;
                menu.Picked+=(_,__)=>calls++;
                menu.Display();
                await Task.Delay(170);
                Check(Native.GetWindowRect(menu.Handle,out var actual) && actual.Left>=work.Left-1 &&
                    actual.Top>=work.Top-1 && actual.Right<=work.Right+1 && actual.Bottom<=work.Bottom+1,
                    "real WPF overlay inside "+monitors[i].DeviceName);
                if (i==0)
                {
                    var bmp=new RenderTargetBitmap(340,340,96,96,PixelFormats.Pbgra32);
                    bmp.Render((Visual)menu.Content);
                    var png=new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
                    using(var f=File.Create(Path.Combine(dir,"preview.png")))png.Save(f);
                }
                menu.Dismiss();
                Check(calls==0,"dismiss does not execute a command");
            }

            var m=(monitors.FirstOrDefault(x=>!x.Primary) ?? System.Windows.Forms.Screen.PrimaryScreen).WorkingArea;
            const int coverSide=540;
            var centerScreen=new PixelPoint(m.Left+m.Width/2,m.Top+m.Height/2);
            using(var beneath=new HwndSource(new HwndSourceParameters("CommandRingOutsideFixture")
            {
                PositionX=centerScreen.X-coverSide/2, PositionY=centerScreen.Y-coverSide/2,
                Width=coverSide,Height=coverSide,WindowStyle=unchecked((int)0x90000000),ExtendedWindowStyle=0x08000008
            }))
            using(var watcher=new MouseInput(Application.Current.Dispatcher,_=>throw new InvalidOperationException("outside press dispatched a hotkey")))
            {
                beneath.RootVisual=new System.Windows.Controls.Border {Background=Brushes.SlateGray};
                var circle=new RingWindow(c.ActiveSlots,centerScreen,true);
                int calls=0;
                bool closed=false;
                circle.Picked+=(_,__)=>calls++;
                circle.Closed+=(_,__)=>closed=true;
                circle.Display();
                Check(Native.RaiseTestFixture(beneath.Handle) && Native.RaiseTestFixture(circle.Handle),
                    "isolated no-activate fixture and ring share explicit topmost ordering");
                await Task.Delay(130);
                Check(Native.GetWindowRect(circle.Handle,out PixelRect bounds),"circle has a native rectangle");
                var corner=new PixelPoint(bounds.Left+2,bounds.Top+2);
                var solid=new PixelPoint(bounds.Left+bounds.Width/2,bounds.Top+bounds.Height/2);
                var cornerDestination=Native.GetAncestor(Native.WindowFromPoint(corner),2);
                var centerDestination=Native.GetAncestor(Native.WindowFromPoint(solid),2);
                Check(centerDestination==circle.Handle,"visible center is owned by the synthetic ring");
                Check(!MouseInput.InCircle(bounds,corner)&&MouseInput.InCircle(bounds,solid)&&
                    cornerDestination==beneath.Handle,"transparent square corner hits underlying no-activation HWND");
                Check(watcher.WatchOutside(bounds,circle.Dismiss)&&watcher.Active,
                    "real temporary mouse hook installed; no persistent hook needed for the default keyboard bind");
                Check(!watcher.TestOutsidePress(solid),"inside point does not dismiss the circle");
                Check(watcher.TestOutsidePress(corner),"outside press routed to dismiss observer without a ring action");
                await Task.Delay(100);
                Check(closed&&calls==0&&!watcher.Active,"outside click closes without underlying activation, and removes temporary hook");
            }
            // The one positive key test targets our own synthetic edit box only, never clipboard or another app.
            var input = new System.Windows.Controls.TextBox { Text = "Synthetic fixture" };
            var window = new Window
            {
                Width = 260, Height = 84, Title = "Кольцо команд · Тест ввода",
                Content = input, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterScreen,
            };
            window.Show();
            window.Activate();
            input.Focus();
            await Task.Delay(130);
            try
            {
                var hwnd = new WindowInteropHelper(window).Handle;
                uint pid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
                if (Native.GetForegroundWindow() == hwnd && input.IsKeyboardFocused)
                {
                    Check(ActionShortcut.Parse("Ctrl+A",out var selectAll),"real fixture command prepares");
                    var fixture=new Native.Foreground(hwnd,pid);
                    bool FocusStillOwned()=>input.IsKeyboardFocused && Native.GetForegroundWindow()==hwnd;
                    bool sent=await Native.SendShortcutToFixture(fixture,selectAll,FocusStillOwned);
                    await Task.Delay(90);
                    Check(sent && input.SelectionLength==input.Text.Length,"real Ctrl+A affects only isolated, foreground test edit box");
                    Check(ActionShortcut.Parse("Ctrl+Shift+F8",out var modified),"real multiple modifier fixture command prepares");
                    bool gotModified=false;
                    input.PreviewKeyDown+=(_,eventArgs)=>
                    {
                        if(eventArgs.Key==System.Windows.Input.Key.F8)
                        {
                            gotModified=System.Windows.Input.Keyboard.Modifiers==
                                (System.Windows.Input.ModifierKeys.Control|System.Windows.Input.ModifierKeys.Shift);
                            eventArgs.Handled=true;
                        }
                    };
                    sent=await Native.SendShortcutToFixture(fixture,modified,FocusStillOwned);
                    await Task.Delay(90);
                    Check(sent && gotModified && Native.TriggerModifiers()==0,"real isolated chord receives Ctrl+Shift and releases both modifiers");
                }
                else Add("SKIP real keyboard playback: test window was not the verified foreground window");
            }
            finally { window.Close(); }
        }
    }
}
#endif