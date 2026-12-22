#if VALIDATE
using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace CommandRing
{
    internal static class HoldModeValidation
    {
        internal static int Run(string output)
        {
            Directory.CreateDirectory(output);
            string log=Path.Combine(output,"hold-mode.log");
            File.WriteAllText(log,"");
            int n=0,status=1;
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
            void Check(bool success,string detail)
            {
                if(!success)throw new InvalidOperationException(detail);
                File.AppendAllText(log,"PASS "+(++n)+" "+detail+Environment.NewLine);
            }
            app.Startup+=async (_,__)=> {
                try
                {
                    Trigger.Parse("Mouse5",out var primary);Trigger.Parse("Alt+Mouse5",out var separate);
                    Trigger.Parse("Ctrl+F8",out var chord);
                    int toggles=0,opens=0,runs=0,cancels=0;
                    long last=0;
                    bool excluded=false;
                    using(var m=new MouseInput(app.Dispatcher,_=>toggles++,a=>{opens++;last=a.Token;return true;},
                          (token,point,go)=>{if(go)runs++;else cancels++;},()=>excluded))
                    {
                        m.TestUseDesktop=true;m.TestForeground=(IntPtr)11;m.Configure(primary,separate,true);
                        bool Feed(PointerButton b,bool d,uint mods=0,uint time=10,bool inject=false)=>
                            m.TestRouteButton(b,d,mods,inject,time,new PixelPoint(128,128));
                        Check(!Feed(PointerButton.Left,true) && !Feed(PointerButton.Left,false),"unbound buttons pass unchanged");
                        Check(!Feed(PointerButton.X2,true,2) && !Feed(PointerButton.X2,false) && !Feed(PointerButton.X2,true,0,10,true),"unbound modifiers/injected down pass");
                        Check(Feed(PointerButton.X2,true) && Feed(PointerButton.X2,true),"primary down/repeat owned");
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        Check(opens==1 && runs==0 && last>0,"opens in first dispatcher turn without waiting for 160ms");
                        Check(Feed(PointerButton.X2,false,0,20) && !Feed(PointerButton.X2,false,0,21),"primary pairs up, duplicate passes");
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        Check(runs==1 && toggles==0,"one release action with only 10ms physical hold");
                        Feed(PointerButton.X2,true);Feed(PointerButton.X2,false);
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        Check(opens==1 && runs==1,"up delivered before UI cannot make hidden selection");
                        Feed(PointerButton.X2,true);m.TestForeground=(IntPtr)12;
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        Feed(PointerButton.X2,false);await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        Check(opens==1 && runs==1,"focus change before open cancels");
                        excluded=true;
                        Check(!Feed(PointerButton.X2,true),"exclusion receives native down");excluded=false;
                        Check(!Feed(PointerButton.X2,false),"exclusion-owned up passes after focus returns");
                        Feed(PointerButton.X2,true);await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        m.CancelGesture(last);
                        Check(Feed(PointerButton.X2,false),"dismissed ring still owns its matching up");
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        Check(runs==1,"Esc/closed popup cannot dispatch");
                        Feed(PointerButton.X2,true,1);await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        Check(opens==2,"separate gesture with same button but different modifiers remains delayed");
                        await Task.Delay(260);Check(opens==3,"separate 160ms gesture can open");
                        Feed(PointerButton.X2,false,0,300);await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        Check(runs==2,"separate gesture still completes once");
                        m.Configure(primary,separate,false);Feed(PointerButton.X2,true);await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        Check(opens==3 && toggles==0,"old click mode does not open on down");
                        Feed(PointerButton.X2,false);await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        Check(toggles==1 && runs==2,"old mode still toggles on up");
                    }

                    bool physical=false,safe=true;int samples=0;long owner=0;int selected=0,aborted=0;
                    var k=new KeyboardHold(app.Dispatcher,t=>{samples++;return physical;},()=>safe,
                        ()=>new PixelPoint(700,300),(id,pt,go)=>{if(go)selected++;else aborted++;});
                    bool Open(long token){owner=token;return true;}
                    Check(!k.Begin(chord,Open) && !k.Active,"stale WM_HOTKEY after up ignored");
                    physical=true;Check(k.Begin(chord,Open) && owner<0 && !k.Begin(chord,Open),"keyboard opens immediately, duplicate WM_HOTKEY ignored");
                    k.OnKeyUp(0x41);Check(k.Active,"unrelated key does not release");
                    k.OnKeyUp(chord.Key);k.OnKeyUp(chord.Key);k.Check();
                    Check(!k.Active && selected==1,"routed primary up dispatches once even between ticks");
                    k.Begin(chord,Open);physical=false;await Task.Delay(100);
                    Check(!k.Active && selected==2,"active-only timer observes a release");
                    int before=samples;await Task.Delay(70);Check(samples==before,"no idle foreground/key-state polling");
                    physical=true;k.Begin(chord,Open);physical=false;k.OnKeyUp(0xa2);
                    Check(!k.Active && selected==3,"required modifier release ends the chord");
                    physical=true;k.Begin(chord,Open);safe=false;k.Check();k.OnKeyUp(chord.Key);
                    Check(!k.Active && aborted==1 && selected==3,"focus/exclusion loss cancels and late key-up is ignored");
                    safe=true;k.Begin(chord,Open);k.Closed(owner);k.OnKeyUp(chord.Key);
                    Check(!k.Active && selected==3,"Esc/close stops keyboard release path");
                    physical=true;Check(!k.Begin(chord,_=>false) && !k.Active,"failed open leaves no timer");
                    var origin=new PixelPoint(600,400);var rect=new PixelRect{Left=430,Top=230,Right=770,Bottom=570};
                    Check(RingWindow.GestureSector(origin,origin,rect,8)<0 &&
                        RingWindow.GestureSector(origin,new PixelPoint(810,400),rect,8)<0,"center/outside cancel");
                    Check(RingWindow.GestureSector(origin,new PixelPoint(600,300),rect,8)>=0,"wedge release has a single target");

                    // Bring up our own WPF ring, not an installed tray instance; picked only increments a counter.
                    var area=System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
                    var c=new PixelPoint(area.Left+area.Width/2,area.Top+area.Height/2);
                    var slots=new[]{new Slot("Fixture A","url","https://example.invalid"),new Slot("Fixture B","url","https://example.invalid"),new Slot("Fixture C","url","https://example.invalid")};
                    var frame=new PixelRect{Left=c.X-170,Top=c.Y-170,Right=c.X+170,Bottom=c.Y+170};
                    var top=new PixelPoint(c.X,c.Y-100);
                    void Fixture(string name,PixelPoint release,Slot[] content,int expected)
                    {
                        int fired=0;
                        var fixture=new RingWindow(content,c,true,null,-99);
                        fixture.Picked=(_,i)=>fired++;
                        fixture.TestReleaseInFixture(release,frame);fixture.TestReleaseInFixture(top,frame);
                        Check(fired==expected,"WPF hold window fixture "+name+"; late second release ignored");
                    }
                    Fixture("selected wedge dispatches",top,slots,1);
                    Fixture("center cancels",c,slots,0);
                    Fixture("outside cancels",new PixelPoint(frame.Right+10,c.Y),slots,0);
                    Fixture("disabled wedge cancels",top,new[]{new Slot("Off","off",""),slots[1],slots[2]},0);
                    var ownerWindow=(IntPtr)101;var popupWindow=(IntPtr)102;
                    Check(RingWindow.HoldFocusPermitted(1,ownerWindow,popupWindow,ownerWindow,false,false),"mouse hold does not require foreground activation");
                    Check(!RingWindow.HoldFocusPermitted(1,ownerWindow,popupWindow,popupWindow,true,false),"mouse hold rejects unexpected popup focus");
                    Check(!RingWindow.HoldFocusPermitted(1,ownerWindow,popupWindow,(IntPtr)103,false,false),"mouse hold rejects changed application");
                    Check(!RingWindow.HoldFocusPermitted(1,ownerWindow,popupWindow,ownerWindow,false,true),"mouse hold cancels Escape");
                    Check(RingWindow.HoldFocusPermitted(-1,ownerWindow,popupWindow,popupWindow,true,false) && !RingWindow.HoldFocusPermitted(-1,ownerWindow,popupWindow,ownerWindow,false,false),"keyboard hold retains strict focus check");
                    var foreground=Native.GetForegroundWindow();
                    if(foreground!=IntPtr.Zero && !Native.EscapeDown())
                    {
                        int fired=0;var mouseWindow=new RingWindow(slots,c,true,null,101,null,foreground);
                        mouseWindow.Picked=(_,i)=>fired++;
                        mouseWindow.Display();
                        Check(mouseWindow.IsVisible && !mouseWindow.IsActive && Native.GetForegroundWindow()==foreground,"actual mouse popup stays visible without stealing focus");
                        await Task.Delay(180);
                        if(Native.GetForegroundWindow()==foreground && !Native.EscapeDown())
                        {
                            Check(mouseWindow.IsVisible,"mouse popup survives opening animation with original foreground");
                            Check(Native.GetWindowRect(mouseWindow.Handle,out var mouseBounds),"mouse popup bounds available");
                            var hit=new PixelPoint(mouseBounds.Left+mouseBounds.Width/2,mouseBounds.Top+(int)Math.Round(mouseBounds.Height*.20));
                            mouseWindow.ReleaseGesture(hit);mouseWindow.ReleaseGesture(hit);
                            Check(fired==1 && !mouseWindow.IsVisible,"mouse popup release dispatches exactly once without focus change");
                        }
                        else mouseWindow.Dismiss();
                    }
                    int actual=0;
                    var w=new RingWindow(slots,c,true,null,-100);
                    w.Picked=(window,index)=>actual++;w.Display();
                    if(w.IsActive && Native.GetForegroundWindow()==w.Handle && Native.GetWindowRect(w.Handle,out var b))
                    {
                        var hit=new PixelPoint(b.Left+b.Width/2,b.Top+(int)Math.Round(b.Height*.20));
                        w.ReleaseGesture(hit);w.ReleaseGesture(hit);
                        Check(actual==1 && !w.IsVisible,"actual WPF hold ring: wedge release calls the fixture once and closes");
                    }
                    else {w.Dismiss();File.AppendAllText(log,"SKIP actual foreground window not granted by current desktop; no user input sent."+Environment.NewLine);}
                    File.AppendAllText(log,"DONE "+n+Environment.NewLine);status=0;
                }
                catch(Exception e){File.AppendAllText(log,"ERROR "+e.ToString()+Environment.NewLine);}
                finally{app.Shutdown();}
            };
            app.Run();return status;
        }
    }
}
#endif
