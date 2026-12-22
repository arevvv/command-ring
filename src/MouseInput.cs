using System;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace CommandRing
{
    // One scoped mouse-only observation. Nothing monitors keyboard messages or records mouse input.
    internal sealed class MouseInput : IDisposable
    {
        #pragma warning disable CS0649 // Filled by the native hook argument.
        [StructLayout(LayoutKind.Sequential)]
        struct MouseData
        {
            internal PixelPoint Point;
            internal uint Data, Flags, Time;
            internal IntPtr Extra;
        }
        #pragma warning restore CS0649
        delegate IntPtr Proc(int code,IntPtr wp,IntPtr data);
        [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr SetWindowsHookEx(int type,Proc callback,IntPtr module,uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr handle);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr handle,int code,IntPtr wp,IntPtr data);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);

        static readonly Func<uint> ModifierReader=Native.TriggerModifiers;
        readonly Dispatcher dispatcher;
        readonly Action<Native.Foreground> toggle;
        readonly Func<bool> foregroundExcluded;
        readonly Proc callback;
        readonly MousePair pair=new MousePair();
        readonly MouseHoldGesture hold=new MouseHoldGesture();
        readonly Func<HoldActivation,bool> startHold;
        readonly Action<long,PixelPoint,bool> endHold;
        DispatcherTimer holdTimer;
        long holdTimerToken;
        Action exitAfterRelease;
        IntPtr handle;
        Trigger binding,gestureBinding;
        Action outside;
        PixelRect ringRect;
        Native.Foreground captured;
        bool enabled=true, disposed,holdPrimary;
        long generation;
        uint excludedDown;
        internal bool Active => handle!=IntPtr.Zero;

        internal MouseInput(Dispatcher dispatcher,Action<Native.Foreground> toggle,
            Func<HoldActivation,bool> startHold=null,Action<long,PixelPoint,bool> endHold=null,Func<bool> foregroundExcluded=null)
        {
            this.dispatcher=dispatcher;this.toggle=toggle;this.startHold=startHold;this.endHold=endHold;
            this.foregroundExcluded=foregroundExcluded;
            callback=Hook;
        }

        internal bool Ensure()
        {
            if(disposed)return false;
            if(handle==IntPtr.Zero) handle=SetWindowsHookEx(14,callback,GetModuleHandle(null),0);
            return Active;
        }

        internal void Configure(Trigger value,Trigger holdBinding=default,bool holdToOpen=false)
        {
            generation++;pair.Abandon();AbandonCurrentHold();
            binding=value.IsMouse?value:default;holdPrimary=holdToOpen;
            gestureBinding=holdBinding.IsMouse?holdBinding:default;
            Trim();
        }

        internal void SetEnabled(bool allowed)
        {
            generation++;pair.Abandon();enabled=allowed;
            if(!allowed)AbandonCurrentHold();
            Trim();
        }

        internal void SuspendActivation()
        {
            // An already consumed down still owns its matching up; cancel actions, not the physical pair.
            generation++;pair.Abandon();AbandonCurrentHold();
        }

        bool Excluded()=>foregroundExcluded?.Invoke()==true;

        internal void CancelGesture(long token)
        {
            hold.Cancel(token);
            StopHoldTimer(token);
        }

        void AbandonCurrentHold()
        {
            if(!hold.Pending)return;
            long token=hold.Token;
            hold.Cancel(token);
            StopHoldTimer(token);
            endHold?.Invoke(token,default,false);
        }

        internal void BeforeExit(Action exit)
        {
            if(!pair.Pending && !hold.Pending){exit();return;}
            // Wait for the owned physical release before unhooking; don't leak an orphaned button-up.
            exitAfterRelease=exit;
            SetEnabled(false);
        }

        void MaybeExit()
        {
            if(pair.Pending || hold.Pending || exitAfterRelease==null)return;
            var exit=exitAfterRelease;exitAfterRelease=null;
            exit();
        }

        void QueueHoldArm(HoldActivation activation,bool immediate)
        {
            dispatcher.BeginInvoke(new Action(()=>
            {
                if(disposed || !enabled || !hold.CanShow(activation.Token) || Excluded())return;
                StopHoldTimer(holdTimerToken);
                void Show()
                {
                    if(startHold==null || !startHold(activation) || !hold.MarkShown(activation.Token))
                    {
                        hold.Cancel(activation.Token);
                        endHold?.Invoke(activation.Token,default,false);
                    }
                }
                if(immediate)
                {
                    if(EscapeDuringHold() || ForegroundAt()!=activation.Foreground){hold.Cancel(activation.Token);return;}
                    Show();
                    return;
                }
                uint began=unchecked((uint)Environment.TickCount);
                var timer=new DispatcherTimer(DispatcherPriority.Input,dispatcher){Interval=TimeSpan.FromMilliseconds(20)};
                holdTimer=timer;holdTimerToken=activation.Token;
                timer.Tick+=(_,__)=>
                {
                    if(holdTimer!=timer || disposed || !enabled || !hold.CanShow(activation.Token) ||
                       EscapeDuringHold() || ForegroundAt()!=activation.Foreground || Excluded())
                    {
                        hold.Cancel(activation.Token);
                        StopHoldTimer(activation.Token);
                        return;
                    }
                    if(MouseHoldGesture.Age(began,unchecked((uint)Environment.TickCount))<MouseHoldGesture.HoldMilliseconds)return;
                    StopHoldTimer(activation.Token);
                    Show();
                };
                timer.Start();
            }),DispatcherPriority.Input);
        }

        void StopHoldTimer(long token)
        {
            if(holdTimer==null || holdTimerToken!=token)return;
            holdTimer.Stop();holdTimer=null;holdTimerToken=0;
        }

        void QueueHoldEnd(long token,PixelPoint pointer,bool execute)
        {
            long epoch=generation;
            dispatcher.BeginInvoke(new Action(()=>
            {
                StopHoldTimer(token);
                if(!disposed)endHold?.Invoke(token,pointer,execute && enabled && generation==epoch && !Excluded());
                Trim();MaybeExit();
            }),DispatcherPriority.Input);
        }


        internal bool WatchOutside(PixelRect rect,Action dismiss)
        {
            if(!Ensure())return false;
            ringRect=rect; outside=dismiss;return true;
        }

        internal void StopOutside()
        {outside=null; Trim();}

        void Trim()
        {
            if(handle!=IntPtr.Zero && outside==null && !binding.IsMouse && !gestureBinding.IsMouse && !pair.Pending && !hold.Pending && excludedDown==0)
            {
                UnhookWindowsHookEx(handle); handle=IntPtr.Zero;
            }
        }

        internal static bool InCircle(PixelRect bounds,PixelPoint pointer)
        {
            if(bounds.Width<=0 || bounds.Height<=0)return false;
            double radius=Math.Min(bounds.Width,bounds.Height)*164d/RingWindow.Side;
            double x=pointer.X-(bounds.Left+bounds.Width/2d),y=pointer.Y-(bounds.Top+bounds.Height/2d);
            return x*x+y*y<=radius*radius;
        }

        bool ObserveOutsidePress(PixelPoint point)
        {
            if(outside==null || InCircle(ringRect,point))return false;
            var dismiss=outside;
            outside=null;
            dispatcher.BeginInvoke(new Action(() => {dismiss(); Trim();}),DispatcherPriority.Input);
            return true;
        }

#if VALIDATE
        internal bool TestOutsidePress(PixelPoint point) => ObserveOutsidePress(point);
#endif

        // Keep ordinary clicks on the same zero-allocation path as motion when the popup is closed.
        // Never skip an owned/excluded release, or a press that may dismiss the popup or cancel a hold.
        bool NeedsButtonPayload(PointerButton button,bool down) =>
            (excludedDown & (1u<<(int)button))!=0 || hold.Owns(button) || pair.Owns(button) ||
            (down && (outside!=null || hold.Pending ||
                (enabled && (binding.Mouse==button || gestureBinding.Mouse==button))));

        IntPtr Hook(int code,IntPtr wp,IntPtr ptr)
        {
            // CallNextHookEx even for unhandled movement/wheel; do not read payload unless a supported button is involved.
            if(code != 0 || ptr==IntPtr.Zero || disposed)return CallNextHookEx(handle,code,wp,ptr);
            int message=unchecked((int)wp.ToInt64());
            PointerButton button;
            bool down;
            switch(message)
            {
                case 0x0201:button=PointerButton.Left; down=true;break;
                case 0x0202:button=PointerButton.Left; down=false;break;
                case 0x0204:button=PointerButton.Right; down=true;break;
                case 0x0205:button=PointerButton.Right; down=false;break;
                case 0x0207:button=PointerButton.Middle; down=true;break;
                case 0x0208:button=PointerButton.Middle; down=false;break;
                case 0x020B:case 0x020C:button=PointerButton.X1;down=message==0x020B;break;
                default:return CallNextHookEx(handle,code,wp,ptr);
            }
            // Both thumb buttons use the same message; only the payload identifies which one.
            bool thumb=message==0x020B || message==0x020C;
            if(!NeedsButtonPayload(button,down) && !(thumb && NeedsButtonPayload(PointerButton.X2,down)))
                return CallNextHookEx(handle,code,wp,ptr);
            try
            {
                var data=Marshal.PtrToStructure<MouseData>(ptr);
                if((data.Flags&3)!=0) return CallNextHookEx(handle,code,wp,ptr);
                if(thumb)
                {
                    uint x=data.Data>>16;
                    if(x!=1 && x!=2)return CallNextHookEx(handle,code,wp,ptr);
                    button=x==2?PointerButton.X2:PointerButton.X1;
                }
                return HandleButton(button,down,data,ModifierReader)?new IntPtr(1):CallNextHookEx(handle,code,wp,ptr);
            }
            catch(Exception) { return CallNextHookEx(handle,code,wp,ptr); }
        }

        bool HandleButton(PointerButton button,bool down,MouseData data,Func<uint> readModifiers)
        {
            uint buttonBit=1u<<(int)button;
            if((excludedDown&buttonBit)!=0)
            {
                if(!down){excludedDown&=~buttonBit;Trim();}
                return false; // The app that received the down owns the matching up, even after focus changes.
            }
            bool alreadyOwned=hold.Owns(button) || pair.Owns(button);
            bool mightActivate=enabled && down && (binding.Mouse==button || gestureBinding.Mouse==button);
            if((alreadyOwned || mightActivate) && Excluded())
            {
                if(!alreadyOwned){excludedDown|=buttonBit;return false;}
                generation++;pair.Abandon();
                if(hold.Pending)hold.Cancel(hold.Token); // No UI work from the low-level callback.
            }
            if(hold.Owns(button))
            {
                long token=hold.Token;
                var held=hold.Feed(gestureBinding,button,down,0,false,enabled,data.Time);
                if(held==HoldDecision.Complete || held==HoldDecision.Cancel)
                    QueueHoldEnd(token,data.Point,held==HoldDecision.Complete);
                return true;
            }
            if(hold.Pending)
            {
                if(down && hold.CanContinue(hold.Token))
                {
                    long token=hold.Token;
                    hold.Cancel(token);
                    QueueHoldEnd(token,data.Point,false);
                }
                // Unrelated buttons remain native, including outside clicks.
                if(down)ObserveOutsidePress(data.Point);
                return false;
            }
            if(down && !pair.Owns(button) && ObserveOutsidePress(data.Point))
                // The click goes to its actual destination, even if it is the trigger button.
                return false;
            uint? sampledMods=null;
            if(!pair.Pending && enabled && down && startHold!=null && (gestureBinding.Mouse==button || (holdPrimary && binding.Mouse==button)))
            {
                uint mods=readModifiers();sampledMods=mods;
                bool immediate=holdPrimary && binding.Mouse==button && binding.Mods==mods;
                var selected=immediate ? binding : gestureBinding;
                if(hold.Feed(selected,button,true,mods,false,enabled,data.Time,immediate)==HoldDecision.Arm)
                {
                    var fg=ForegroundAt();
                    var target=CaptureForHold();
                    if(target.Valid && target.Handle!=fg)target=default;
                    QueueHoldArm(new HoldActivation(hold.Token,data.Point,fg,target),immediate);
                    return true;
                }
            }

            if(holdPrimary && !pair.Pending)return false; // A non-matching hold never falls back to a normal toggle.
            bool wasPending=pair.Pending;
            if(!wasPending && (!binding.IsMouse || binding.Mouse!=button || !enabled || !down))
                return false;
            // A consumed down owns its release regardless of current modifier state.
            var result=pair.Feed(binding,button,down,wasPending?0:(sampledMods ?? readModifiers()),false,enabled);
            if(result==MouseDecision.Pass)return false;
            if(!wasPending && pair.Pending) captured=CaptureForHold();
            if(!pair.Pending)
            {
                var chosen=captured; captured=default;
                long epoch=generation;
                dispatcher.BeginInvoke(new Action(() =>
                {
                    if(result==MouseDecision.Trigger && !disposed && enabled && generation==epoch && !Excluded())
                        toggle(chosen);
                    Trim();MaybeExit();
                }),DispatcherPriority.Input);
            }
            return true;
        }

        bool EscapeDuringHold()
        {
#if VALIDATE
            if(TestUseDesktop)return TestEscape;
#endif
            return Native.EscapeDown();
        }

        IntPtr ForegroundAt()
        {
#if VALIDATE
            if(TestUseDesktop)return TestForeground;
#endif
            return Native.GetForegroundWindow();
        }

        Native.Foreground CaptureForHold()
        {
#if VALIDATE
            if(TestUseDesktop)return default;
#endif
            return Native.CaptureForeground();
        }

#if VALIDATE
        internal bool TestUseDesktop,TestEscape;
        internal IntPtr TestForeground;
        internal bool TestRouteButton(PointerButton button,bool down,uint mods,bool injected,uint time,PixelPoint pointer) =>
            !injected && NeedsButtonPayload(button,down) && HandleButton(button,down,new MouseData {Time=time,Point=pointer},()=>mods);
#endif

        public void Dispose()
        {
            disposed=true;
            StopHoldTimer(holdTimerToken);
            outside=null;
            if(handle!=IntPtr.Zero){UnhookWindowsHookEx(handle);handle=IntPtr.Zero;}
        }
    }
}