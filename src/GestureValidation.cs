#if VALIDATE
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace CommandRing
{
    internal static class GestureValidation
    {
        static readonly PixelPoint Zero=new PixelPoint(0,0), End=new PixelPoint(30,40);
        static void Check(bool state,string text)
        {
            if(!state)throw new InvalidOperationException(text);
        }

        internal static void Run(string output)
        {
            Directory.CreateDirectory(output);
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
            app.Startup+=async (_,__)=>
            {
                string log=Path.Combine(output,"gesture-qa.log");
                try
                {
                    var lines=new List<string>();
                    await CheckHook(app.Dispatcher,lines);
                    CheckGeometry(lines);
                    CheckSettings(output,lines);
                    lines.Add("DONE");File.WriteAllLines(log,lines);
                }
                catch(Exception e){File.WriteAllText(log,"ERROR "+e.ToString());}
                finally {app.Shutdown();}
            };
            app.Run();
        }

        static async Task CheckHook(Dispatcher ui,List<string> lines)
        {
            Check(Trigger.Parse("Alt+Mouse4",out var hold),"mouse chord parses");
            Check(Trigger.Parse("Mouse5",out var normal),"normal alternative parses");
            int normalCalls=0,opens=0;long lastOpened=0;
            var completed=new List<long>();
            using(var handler=new MouseInput(ui,_=>normalCalls++,token=>{opens++;lastOpened=token.Token;return token.Token!=0;},
                (token,_,execute)=>{if(execute)completed.Add(token);}))
            {
                handler.TestUseDesktop=true;handler.TestForeground=(IntPtr)11;
                bool Feed(PointerButton b,bool down,uint m,uint tick,bool injected=false)=>
                    handler.TestRouteButton(b,down,m,injected,tick,down?Zero:End);
                handler.Configure(normal);
                Check(!Feed(PointerButton.X1,true,1,1),"off mode does not intercept its future gesture");
                handler.Configure(normal,hold);
                Check(!Feed(PointerButton.X1,true,0,1)&&!Feed(PointerButton.X1,true,1,1,true)&&
                    !Feed(PointerButton.X1,false,1,1),"wrong modifiers, injected and unpaired ups pass");
                Check(Feed(PointerButton.X2,true,0,10)&&Feed(PointerButton.X2,false,0,20),"ordinary button still pairs");
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Check(normalCalls==1 && opens==0,"ordinary short press still opens normal path");
                Check(Feed(PointerButton.X1,true,1,100)&&Feed(PointerButton.X1,false,0,138),
                    "a too-short assigned gesture consumes both messages");
                await Task.Delay(220);
                Check(opens==0 && completed.Count==0,"a too-short gesture neither shows nor executes");

                Check(Feed(PointerButton.X1,true,1,500)&&Feed(PointerButton.X1,true,1,503),"matched down and repeated down owned");
                await Task.Delay(260);
                Check(opens==1,"actual dispatcher timer arms one hold window");
                Check(!Feed(PointerButton.X1,false,0,780,true),"injected up cannot end physical hold");
                Check(Feed(PointerButton.X1,false,0,780)&&!Feed(PointerButton.X1,false,0,781),
                    "owned up consumed after modifier change; duplicate up passes");
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Check(completed.Count==1,"exactly one claimed release");

                Check(Feed(PointerButton.X1,true,1,900),"arm cancellable hold");
                await Task.Delay(260);
                Check(opens==2,"second hold reached open state");
                handler.CancelGesture(lastOpened);
                Check(Feed(PointerButton.X1,false,1,1200),"cancel retains owned up");
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Check(completed.Count==1,"canceled hold did not dispatch");

                Check(Feed(PointerButton.X1,true,1,1500),"third live hold press owned");
                await Task.Delay(260);
                Check(opens==3,"third live hold reached open state");
                Check(!Feed(PointerButton.Left,true,0,1790),"unrelated click passes through");
                Check(Feed(PointerButton.X1,false,1,1800),"unrelated click cancels but release stays paired");
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Check(completed.Count==1,"no dispatch from unrelated click");

                Check(Feed(PointerButton.X1,true,1,2000),"focus test down owned");
                handler.TestForeground=(IntPtr)12;
                await Task.Delay(230);
                Check(opens==3 && Feed(PointerButton.X1,false,1,2300),"foreground change aborts unseen hold");
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                handler.TestEscape=true;
                Check(Feed(PointerButton.X1,true,1,2400),"esc before display down owned");
                await Task.Delay(230);
                Check(opens==3 && Feed(PointerButton.X1,false,1,2700),"Esc while arming cancels");
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                handler.TestEscape=false;
                bool exited=false;
                Check(Feed(PointerButton.X1,true,1,2800),"exit test down owned");
                handler.BeforeExit(()=>exited=true);
                Check(!exited && Feed(PointerButton.X1,false,1,3100),"graceful exit waits for matched release");
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Check(exited && completed.Count==1,"release permits exit without dispatch");
            }

            var wrapped=new MouseHoldGesture();
            Check(wrapped.Feed(hold,PointerButton.X1,true,1,false,true,uint.MaxValue-100)==HoldDecision.Arm &&
                wrapped.MarkShown(wrapped.Token) &&
                wrapped.Feed(hold,PointerButton.X1,false,0,false,true,120)==HoldDecision.Complete,
                "native event tick wrap-around retained");
            lines.Add("PASS native button routing + actual WPF dispatcher hold timer: off, normal path, threshold, repeat, injection ignored, paired release, single action, settings/cancel/focus/exit; no physical input sent");
        }

        static void CheckGeometry(List<string> lines)
        {
            int samples=0;
            foreach(int width in new[]{340,425,510,680})
            {
                var rect=new PixelRect(-1920,165,-1920+width,165+width);
                PixelPoint Map(Point p)=>new PixelPoint(rect.Left+(int)Math.Round(p.X*width/340),
                    rect.Top+(int)Math.Round(p.Y*width/340));
                var center=Map(new Point(170,170));
                foreach(int count in Enumerable.Range(3,10))
                {
                    for(int i=0;i<count;i++)
                    {
                        double a=RingSurface.SectorAngle(i,count);
                        var wedge=Map(RingSurface.Polar(a,110));
                        var gap=Map(RingSurface.Polar(a+180d/count,110));
                        Check(RingWindow.GestureSector(center,wedge,rect,count)==i,"wedge selection");
                        Check(RingWindow.GestureSector(center,gap,rect,count)<0,"gap does not select");
                        Check(RingWindow.GestureSector(wedge,wedge,rect,count)<0,"unmoved clamped cursor does not select");
                        samples+=3;
                    }
                    Check(RingWindow.GestureSector(center,center,rect,count)<0 &&
                        RingWindow.GestureSector(center,Map(new Point(2,2)),rect,count)<0,"dead zone and outside do not select");
                    samples+=2;
                }
            }
            var preview=new RingSurface(RingConfig.Defaults().Slots,true,activeCount:12);
            Check(preview.CanExecute(0) && !preview.CanExecute(11),"unconfigured slots cannot execute on gesture release");
            lines.Add("PASS "+samples+" geometry checks incl. clamped origin, dead zone, gaps and 100/125/150/200% negative monitor; disabled/empty actions gated");
        }

        static void CheckSettings(string output,List<string> lines)
        {
            var c=RingConfig.Defaults();Check(c.GestureHotkey==null,"legacy/new defaults are opt-in");
            var baseline=Path.Combine(output,"dummy-settings");
            var store=new RingStore(baseline);
            store.Save(c);
            var edit=new SettingsWindow(c,true,next=>{store.Save(next);return null;});
            var visual=(FrameworkElement)edit.Content;
            Render(visual,output,"gesture-disabled.png",860,666,96);
            edit.TestClickGesture();Check(edit.TestGestureListening,"actual capture-button routed click arms gesture");
            Render(visual,output,"gesture-recording.png",860,666,96);
            using(var source=TrayController.CreateSink())
            {
                Check(edit.TestRouteKey(source,Key.F8,true)&&edit.TestGestureListening&&edit.TestGesture==null,
                    "keyboard cannot select gesture binding");
                Check(edit.TestRouteKey(source,Key.Escape,true)&&!edit.TestGestureListening&&edit.TestGesture==null,
                    "Esc cancels and preserves off");
                edit.TestRouteKey(source,Key.Escape,false);
            }
            edit.TestClickGesture();
            Check(edit.TestMouse(1,PointerButton.X1)&&edit.TestGesture=="Alt+Mouse4"&&edit.TestBinding==c.Hotkey,
                "separate mouse chord captured and normal trigger unchanged");
            Render(visual,output,"gesture-assigned.png",860,666,96);
            Render(visual,output,"gesture-compact125.png",640,500,120);
            edit.TestSave();
            var restored=store.Load(out var bad);
            Check(!bad && restored.GestureHotkey=="Alt+Mouse4" && restored.Hotkey==c.Hotkey &&
                  restored.ActiveCount==c.ActiveCount && restored.Theme==c.Theme,"gesture roundtrips without changing previous preferences");
            var conflicting=RingConfig.Defaults();conflicting.Hotkey="Alt+Mouse4";conflicting.GestureHotkey="alt+mouse4";
            Check(!Rules.Validate(conflicting,false,out _) && Rules.Validate(restored,false,out _),
                "normal mouse and gesture colliding exactly rejected");
            conflicting.GestureHotkey="Ctrl+Alt+K";
            Check(!Rules.Validate(conflicting,false,out _),"persisted keyboard-only gesture rejected");
            var copy=new SettingsWindow(restored,true,next=>{store.Save(next);return null;});
            copy.TestClearGesture();Check(copy.TestGesture==null,"explicit Disable clears draft");copy.TestSave();
            Check(store.Load(out bad).GestureHotkey==null && !bad,"disabled choice stays disabled");
            lines.Add("PASS actual WPF routing and screenshots: defaults, capture and Escape, separate saved binding, conflict, disable, existing settings and compact 125%; dummy profile only");
        }

        static void Render(FrameworkElement view,string output,string filename,double width,double height,int dpi)
        {
            view.Measure(new Size(width,height));view.Arrange(new Rect(0,0,width,height));view.UpdateLayout();
            var bitmap=new RenderTargetBitmap((int)Math.Round(width*dpi/96d),(int)Math.Round(height*dpi/96d),dpi,dpi,PixelFormats.Pbgra32);
            bitmap.Render(view);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using(var stream=File.Create(Path.Combine(output,filename)))encoder.Save(stream);
        }
    }
}
#endif
