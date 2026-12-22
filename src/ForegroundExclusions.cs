using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;

namespace CommandRing
{
    // Observe only which window has focus. No injection, module inspection, or keyboard hook.
    internal sealed class ForegroundExclusions : IDisposable
    {
        const uint ForegroundEvent=3, QueryLimitedInformation=0x1000;
        readonly Action changed;
        readonly WinEvent callback;
        readonly Dispatcher ui;
        IntPtr hook;
        DispatcherTimer fallback;
        IntPtr lastWindow;
        uint lastPid, lastRead;
        string lastName;
        bool disposed;

        delegate void WinEvent(IntPtr hook,uint evt,IntPtr window,int obj,int child,uint tid,uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min,uint max,IntPtr module,WinEvent callback,uint pid,uint tid,uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint processId);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern bool QueryFullProcessImageNameW(IntPtr handle,uint flags,StringBuilder name,ref int length);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        static readonly uint ownPid=GetCurrentProcessId();

        internal ForegroundExclusions(Dispatcher ui,Action changed)
        {
            this.changed=changed;this.ui=ui;
            callback=OnForeground;
        }

        internal void Monitor(bool enabled)
        {
            if(disposed)return;
            if(!enabled) { StopMonitor(); return; }
            if(hook!=IntPtr.Zero || fallback!=null)return;
            hook=SetWinEventHook(ForegroundEvent,ForegroundEvent,IntPtr.Zero,callback,0,0,0); // WINEVENT_OUTOFCONTEXT
            if(hook==IntPtr.Zero)
            {
                fallback=new DispatcherTimer(DispatcherPriority.Input,ui){Interval=TimeSpan.FromMilliseconds(100)};
                fallback.Tick+=(_,__)=>{ if(!disposed)changed(); };
                fallback.Start();
            }
        }

        void OnForeground(IntPtr h,uint evt,IntPtr window,int obj,int child,uint thread,uint time)
        {
            // Do not trust a stale notification's HWND; check the actual foreground when it is delivered.
            if(!disposed)changed();
        }

        internal static bool Matches(string[] names,string basename)
        {
            if(names==null || string.IsNullOrEmpty(basename))return false;
            foreach(var name in names)
                if(string.Equals(name,basename,StringComparison.OrdinalIgnoreCase))return true;
            return false;
        }

        internal bool IsExcluded(string[] names) =>
            names!=null && names.Length!=0 && IsExcluded(names,Native.GetForegroundWindow());

        internal bool IsExcluded(string[] names,IntPtr window)
        {
            if(names==null || names.Length==0)return false;
            return Matches(names,ProgramAt(window));
        }

        internal string ProgramAt(IntPtr window)
        {
            if(window==IntPtr.Zero || GetWindowThreadProcessId(window,out uint pid)==0 || pid==0 || pid==ownPid)return null;
            uint now=unchecked((uint)Environment.TickCount);
            if(lastWindow!=window || lastPid!=pid || unchecked(now-lastRead)>=250)
            {
                lastWindow=window;lastPid=pid;lastRead=now;
                lastName=ProcessBasename(pid);
            }
            // Apply the exception only to an identified executable the user selected.
            return lastName;
        }

        static string ProcessBasename(uint pid)
        {
            IntPtr process=OpenProcess(QueryLimitedInformation,false,pid);
            if(process!=IntPtr.Zero)
            {
                try
                {
                    var name=new StringBuilder(1024);
                    int length=name.Capacity;
                    if(QueryFullProcessImageNameW(process,0,name,ref length))
                    {
                        string basename=Path.GetFileName(name.ToString());
                        if(!string.IsNullOrEmpty(basename))return basename;
                    }
                }
                catch(ArgumentException) { }
                finally { CloseHandle(process); }
            }
            // Some protected applications expose a system process name but not an executable path.
            // Use Windows' process name only, not modules, memory or debug permissions.
            try
            {
                using(var info=Process.GetProcessById(unchecked((int)pid)))
                {
                    string basename=info.ProcessName;
                    if(string.IsNullOrEmpty(basename))return null;
                    return basename.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?basename:basename+".exe";
                }
            }
            catch(Exception e) when(e is ArgumentException || e is InvalidOperationException || e is Win32Exception || e is NotSupportedException || e is System.Security.SecurityException)
            { return null; }
        }

        void StopMonitor()
        {
            fallback?.Stop();fallback=null;
            if(hook!=IntPtr.Zero){UnhookWinEvent(hook);hook=IntPtr.Zero;}
            lastWindow=IntPtr.Zero;lastPid=0;lastName=null;
        }

        public void Dispose()
        {
            if(disposed)return;
            disposed=true;
            StopMonitor();
        }
    }
}

#if VALIDATE
namespace CommandRing
{
    internal static class ForegroundExclusionValidation
    {
        static void Check(bool success,string detail)
        { if(!success)throw new InvalidOperationException(detail); }

        internal static int Run(string output)
        {
            Directory.CreateDirectory(output);
            string log=Path.Combine(output,"exclusions-routing.log");
            var app=new System.Windows.Application { ShutdownMode=System.Windows.ShutdownMode.OnExplicitShutdown };
            int code=1;
            app.Startup+=async (_,__)=>
            {
                try
                {
                    Check(ForegroundExclusions.Matches(new[]{"fixture.exe"},"FIXTURE.EXE"),"case-insensitive executable match");
                    Check(!ForegroundExclusions.Matches(new[]{"fixture.exe"},"other-fixture.exe") &&
                        !ForegroundExclusions.Matches(Array.Empty<string>(),"fixture.exe"),"exact basename and empty defaults");
                    Check(Trigger.Parse("Mouse5",out var normal) && Trigger.Parse("Mouse4",out var parsedOff),"parse test bindings");
                    Trigger.Parse("Mouse4",out var gesture);
                    bool excluded=true;
                    int normalOpens=0,holdOpens=0,holdActions=0;
                    using(var mouse=new MouseInput(app.Dispatcher,_=>normalOpens++,activation=>{holdOpens++;return true;},
                        (token,p,execute)=>{if(execute)holdActions++;},()=>excluded))
                    {
                        mouse.TestUseDesktop=true;mouse.TestForeground=(IntPtr)23;
                        mouse.Configure(normal,gesture);
                        bool Feed(PointerButton b,bool down,uint ticks)=>mouse.TestRouteButton(b,down,0,false,ticks,default);
                        Check(!Feed(PointerButton.Left,true,1) && !Feed(PointerButton.Left,false,2) &&
                            !Feed(PointerButton.Right,true,3) && !Feed(PointerButton.Right,false,4) &&
                            !Feed(PointerButton.Middle,true,5) && !Feed(PointerButton.Middle,false,6),"native mouse buttons pass");
                        Check(!Feed(PointerButton.X1,true,10) && !Feed(PointerButton.X1,false,200) &&
                            !Feed(PointerButton.X2,true,210) && !Feed(PointerButton.X2,false,220),"both bindings pass when excluded");
                        Check(!Feed(PointerButton.X2,true,230),"excluded down passes");
                        excluded=false;
                        Check(!Feed(PointerButton.X2,true,233) && !Feed(PointerButton.X2,false,240),"repeat and release pass after leaving excluded foreground");
                        Check(Feed(PointerButton.X2,true,250),"allowed app owns down");
                        excluded=true;
                        Check(Feed(PointerButton.X2,false,260),"owned up remains paired after entering excluded foreground");
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        Check(normalOpens==0 && holdActions==0 && holdOpens==0,"blocked transitions did not open ring");
                        excluded=false;
                        Check(Feed(PointerButton.X2,true,270) && Feed(PointerButton.X2,false,280),"normal path resumes");
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        Check(normalOpens==1,"exactly one normal activation");
                        Check(Feed(PointerButton.X1,true,300),"allowed gesture owns down");
                        excluded=true;
                        mouse.SuspendActivation();
                        await System.Threading.Tasks.Task.Delay(210);
                        Check(Feed(PointerButton.X1,false,550),"cancelled gesture still owns up");
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        Check(holdOpens==0 && holdActions==0,"excluded focus cancelled queued gesture");
                        excluded=false;
                        Check(Feed(PointerButton.X1,true,600),"allowed gesture can start after focus returns");
                        await System.Threading.Tasks.Task.Delay(250);
                        Check(holdOpens==1 && Feed(PointerButton.X1,false,900),"allowed hold reaches normal activation");
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        Check(holdActions==1,"one allowed gesture completes");
                    }
                    File.WriteAllText(log,"PASS exact process matching, native mouse pass-through, held focus transitions, and non-excluded mouse/gesture activation. No physical input sent.");
                    code=0;
                }
                catch(Exception error){File.WriteAllText(log,"ERROR "+error);}
                finally{app.Shutdown();}
            };
            app.Run();
            return code;
        }
    }
}
#endif
