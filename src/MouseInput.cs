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

        readonly Dispatcher dispatcher;
        readonly Action<Native.Foreground> toggle;
        readonly Proc callback;
        readonly MousePair pair=new MousePair();
        IntPtr handle;
        Trigger binding;
        Action outside;
        PixelRect ringRect;
        Native.Foreground captured;
        bool enabled=true, disposed;
        long generation;
        internal bool Active => handle!=IntPtr.Zero;

        internal MouseInput(Dispatcher dispatcher,Action<Native.Foreground> toggle)
        {this.dispatcher=dispatcher;this.toggle=toggle;callback=Hook;}

        internal bool Ensure()
        {
            if(disposed)return false;
            if(handle==IntPtr.Zero) handle=SetWindowsHookEx(14,callback,GetModuleHandle(null),0);
            return Active;
        }

        internal void Configure(Trigger value)
        {generation++; pair.Abandon(); binding=value.IsMouse?value:default; Trim();}

        internal void SetEnabled(bool allowed)
        {generation++;pair.Abandon();enabled=allowed;Trim();}

        internal bool WatchOutside(PixelRect rect,Action dismiss)
        {
            if(!Ensure())return false;
            ringRect=rect; outside=dismiss;return true;
        }

        internal void StopOutside()
        {outside=null; Trim();}

        void Trim()
        {
            if(handle!=IntPtr.Zero && outside==null && !binding.IsMouse && !pair.Pending)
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
            try
            {
                var data=Marshal.PtrToStructure<MouseData>(ptr);
                if((data.Flags&3)!=0) return CallNextHookEx(handle,code,wp,ptr);
                if(message==0x020B || message==0x020C)
                {
                    uint x=data.Data>>16;
                    if(x!=1 && x!=2)return CallNextHookEx(handle,code,wp,ptr);
                    button=x==2?PointerButton.X2:PointerButton.X1;
                }
                if(down && !pair.Owns(button) && ObserveOutsidePress(data.Point))
                    // The click goes to its actual destination, even if it is the trigger button.
                    return CallNextHookEx(handle,code,wp,ptr);
                bool wasPending=pair.Pending;
                if(!wasPending && (!binding.IsMouse || binding.Mouse!=button || !enabled || !down))
                    return CallNextHookEx(handle,code,wp,ptr);
                var result=pair.Feed(binding,button,down,Native.TriggerModifiers(),false,enabled);
                if(result==MouseDecision.Pass)return CallNextHookEx(handle,code,wp,ptr);
                if(!wasPending && pair.Pending) captured=Native.CaptureForeground();
                if(!pair.Pending)
                {
                    var chosen=captured; captured=default;
                    long epoch=generation;
                    dispatcher.BeginInvoke(new Action(() =>
                    {
                        if(result==MouseDecision.Trigger && !disposed && enabled && generation==epoch)
                            toggle(chosen);
                        Trim();
                    }),DispatcherPriority.Input);
                }
                return new IntPtr(1);
            }
            catch(Exception) { return CallNextHookEx(handle,code,wp,ptr); }
        }

        public void Dispose()
        {
            disposed=true;
            outside=null;
            if(handle!=IntPtr.Zero){UnhookWindowsHookEx(handle);handle=IntPtr.Zero;}
        }
    }
}