using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace CommandRing
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct PixelPoint
    {
        internal int X, Y;
        internal PixelPoint(int x, int y) { X = x; Y = y; }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PixelRect
    {
        internal int Left, Top, Right, Bottom;
        internal PixelRect(int l, int t, int r, int b) { Left = l; Top = t; Right = r; Bottom = b; }
        internal int Width => Right - Left;
        internal int Height => Bottom - Top;
    }

    internal static class Native
    {
        internal const int HotkeyMessage = 0x0312;
        const uint NoRepeat = 0x4000;
        const uint NearestMonitor = 2;
        const uint NoActivate = 0x0010;
        const uint NoZOrder = 0x0004;
        const uint NoOwnerZOrder = 0x0200;
        static readonly int CurrentProcessId = System.Diagnostics.Process.GetCurrentProcess().Id;

        [StructLayout(LayoutKind.Sequential)]
        struct MonInfo
        {
            internal int Size;
            internal PixelRect Monitor, Work;
            internal uint Flags;
        }
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport("user32.dll")]
        internal static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")]
        static extern bool GetCursorPos(out PixelPoint p);
#if VALIDATE
        [DllImport("user32.dll")] internal static extern IntPtr WindowFromPoint(PixelPoint p);
        [DllImport("user32.dll")] internal static extern IntPtr GetAncestor(IntPtr hwnd,uint flags);
        internal static bool RaiseTestFixture(IntPtr hwnd) => SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x0213);
#endif
        [DllImport("user32.dll")]
        static extern IntPtr MonitorFromPoint(PixelPoint p, uint flags);
        [DllImport("user32.dll", EntryPoint="GetMonitorInfoW", ExactSpelling=true)]
        static extern bool GetMonitorInfo(IntPtr monitor, ref MonInfo info);
        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")]
        internal static extern bool GetWindowRect(IntPtr hwnd, out PixelRect rect);
        [DllImport("Shcore.dll")]
        static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);
        [DllImport("user32.dll")]
        static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")]
        internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        internal static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")]
        static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll", EntryPoint="GetClassNameW", CharSet=CharSet.Unicode)]
        static extern int GetClassName(IntPtr hwnd, StringBuilder text, int length);
        [DllImport("user32.dll")]
        static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll", SetLastError=true)]
        static extern uint SendInput(uint count, Input[] events, int size);

        [StructLayout(LayoutKind.Sequential)] struct KeyInput
        { internal ushort Key, Scan; internal uint Flags, Time; internal IntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)] struct MouseInput
        { internal int X, Y; internal uint Data, Flags, Time; internal IntPtr Extra; }
        [StructLayout(LayoutKind.Explicit)] struct InputUnion
        { [FieldOffset(0)] internal KeyInput Key; [FieldOffset(0)] internal MouseInput Mouse; }
        [StructLayout(LayoutKind.Sequential)] struct Input
        { internal uint Kind; internal InputUnion Data; }

        internal static bool TryRegister(IntPtr hwnd, int id, string hotkey) =>
            Rules.GetHotkey(hotkey, out uint modifiers, out uint key) && RegisterHotKey(hwnd, id, modifiers | NoRepeat, key);

        internal static PixelPoint Cursor()
        {
            if (GetCursorPos(out var p)) return p;
            return new PixelPoint(0,0);
        }

        internal static PixelRect PositionFor(PixelPoint cursor, PixelRect work, int dip, uint dpi)
        {
            int side = Math.Max(1, Math.Min(Math.Min(work.Width, work.Height), (int)Math.Round(dip * dpi / 96d)));
            int x = Math.Max(work.Left, Math.Min(cursor.X - side / 2, work.Right - side));
            int y = Math.Max(work.Top, Math.Min(cursor.Y - side / 2, work.Bottom - side));
            return new PixelRect(x,y,x+side,y+side);
        }

        internal static PixelRect WorkAt(PixelPoint pointer) => WorkAt(pointer, out _);
        static PixelRect WorkAt(PixelPoint pointer, out IntPtr monitor)
        {
            monitor = MonitorFromPoint(pointer, NearestMonitor);
            var info = new MonInfo { Size = Marshal.SizeOf(typeof(MonInfo)) };
            if (monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info) && info.Work.Width > 0 && info.Work.Height > 0)
                return info.Work;
            var fallback = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(pointer.X,pointer.Y)).WorkingArea;
            return new PixelRect(fallback.Left,fallback.Top,fallback.Right,fallback.Bottom);
        }

        internal static void Place(IntPtr hwnd, PixelPoint pointer, int dip)
        {
            var work = WorkAt(pointer, out var monitor);
            uint dpi = 96;
            try
            {
                if (monitor != IntPtr.Zero && GetDpiForMonitor(monitor, 0, out uint value, out _) == 0 && value > 0)
                    dpi = value;
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            void Move(uint scale)
            {
                var r = PositionFor(pointer, work, dip, scale);
                SetWindowPos(hwnd, IntPtr.Zero, r.Left, r.Top, r.Width, r.Height, NoActivate | NoZOrder | NoOwnerZOrder);
            }
            Move(dpi);
            // Once the real HWND is on the target monitor, Windows supplies its effective DPI.
            try { uint actual = GetDpiForWindow(hwnd); if (actual > 0 && actual != dpi) Move(actual); }
            catch (EntryPointNotFoundException) { }
        }

        internal readonly struct Foreground
        {
            internal readonly IntPtr Handle;
            internal readonly uint ProcessId;
            internal Foreground(IntPtr hwnd, uint pid) { Handle=hwnd; ProcessId=pid; }
            internal bool Valid => Handle != IntPtr.Zero && ProcessId != 0 && IsWindow(Handle) &&
                IsWindowVisible(Handle) && GetWindowThreadProcessId(Handle, out uint now) != 0 && now == ProcessId;
        }

        internal static Foreground CaptureForeground()
        {
            var hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero || GetWindowThreadProcessId(hwnd, out uint pid) == 0 || pid == CurrentProcessId)
                return default;
            var name = new StringBuilder(128);
            if (GetClassName(hwnd, name, name.Capacity) == 0)
                return default;
            string cls = name.ToString();
            if (cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd" || cls == "Progman" || cls == "WorkerW")
                return default;
            var result = new Foreground(hwnd, pid);
            return result.Valid ? result : default;
        }

        internal static void RestoreFromRing(IntPtr ring, Foreground target)
        {
            if (ring != IntPtr.Zero && GetForegroundWindow() == ring && target.Valid)
                SetForegroundWindow(target.Handle);
        }

        static bool Down(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;
        internal static bool EscapeDown()=>Down(0x1B);
        internal static PixelPoint? ReleasePointer()=>GetCursorPos(out var p)?p:(PixelPoint?)null;
        internal static bool KeyboardBindingDown(Trigger t) =>
            !t.IsMouse && t.Key!=0 && Down((int)t.Key) &&
            ((t.Mods&1)==0 || Down(0x12)) && ((t.Mods&2)==0 || Down(0x11)) && ((t.Mods&4)==0 || Down(0x10));
        internal static uint TriggerModifiers() =>
            (Down(0x12)?1u:0u)|(Down(0x11)?2u:0u)|(Down(0x10)?4u:0u)|((Down(0x5B)||Down(0x5C))?8u:0u);
        static bool UserInputHeld(ActionShortcut chord,uint releaseKey) => (releaseKey!=0 && Down((int)releaseKey)) || TriggerModifiers()!=0 || Down((int)chord.Key) ||
            Down(0x01) || Down(0x02) || Down(0x04) || Down(0x05) || Down(0x06) ||
            Down(0x0D) || Down(0x20); // Mouse click and keyboard selection should finish before replay.

        static Input Event(ushort key,bool up)
        {
            const uint extended=1,keyUp=2;
            uint flags=((key>=0x21 && key<=0x28)?extended:0u)|(up?keyUp:0u);
            return new Input {Kind=1,Data=new InputUnion {Key=new KeyInput {Key=key,Flags=flags}}};
        }

        static Input[] BuildShortcutInput(ActionShortcut chord)
        {
            var held=new List<ushort>(4);
            // Left modifiers avoid generating AltGr or extended right-modifier variants.
            if((chord.Mods&2)!=0)held.Add(0xA2);
            if((chord.Mods&1)!=0)held.Add(0xA4);
            if((chord.Mods&4)!=0)held.Add(0xA0);
            held.Add((ushort)chord.Key);
            var events=new Input[held.Count*2];
            for(int i=0;i<held.Count;i++)
            {
                events[i]=Event(held[i],false);
                events[events.Length-1-i]=Event(held[i],true);
            }
            return events;
        }

        static Input[] ReleaseAfterPrefix(Input[] events,int accepted)
        {
            var held=new List<ushort>(4);
            for(int i=0;i<Math.Min(accepted,events.Length);i++)
            {
                var key=events[i].Data.Key;
                if((key.Flags&2)==0)held.Add(key.Key); else held.Remove(key.Key);
            }
            var releases=new Input[held.Count];
            for(int i=0;i<held.Count;i++)releases[i]=Event(held[held.Count-1-i],true);
            return releases;
        }

        internal static Task<bool> SendShortcut(Foreground target,ActionShortcut chord,Trigger trigger,Func<bool> stillAllowed=null,bool waitForTriggerUp=false) =>
            SendShortcutCore(target,chord,trigger,stillAllowed,IntPtr.Zero,waitForTriggerUp?trigger.Key:0);

#if VALIDATE
        internal static Task<bool> SendShortcutToFixture(Foreground target,ActionShortcut chord,Func<bool> ownsFocus) =>
            ownsFocus!=null && target.Handle!=IntPtr.Zero && target.ProcessId==CurrentProcessId?
            SendShortcutCore(target,chord,default,ownsFocus,target.Handle):Task.FromResult(false);
#endif

        static async Task<bool> SendShortcutCore(Foreground target,ActionShortcut chord,Trigger trigger,Func<bool> stillAllowed,IntPtr fixture,uint releaseKey=0)
        {
            bool TargetReady()=>(target.ProcessId!=CurrentProcessId || target.Handle==fixture) &&
                target.Valid && GetForegroundWindow()==target.Handle &&
                (stillAllowed==null || stillAllowed());
            if(!chord.IsValid || chord.Conflicts(trigger) || !TargetReady())return false;
            // Do not steal focus or release physical keys. Wait briefly for the selecting gesture to finish.
            for(int i=0;i<10 && UserInputHeld(chord,releaseKey);i++)
            {
                if(!TargetReady())return false;
                await Task.Delay(25);
            }
            if(!TargetReady() || UserInputHeld(chord,releaseKey))return false;
            int size=Marshal.SizeOf(typeof(Input));
            if(size!=(IntPtr.Size==8?40:28))return false;
            var events=BuildShortcutInput(chord);
            if(!TargetReady() || UserInputHeld(chord,releaseKey))return false;
            uint sent=SendInput((uint)events.Length,events,size);
            if(sent==(uint)events.Length)return true;
            if(sent>0)
            {
                // On an accepted prefix, send only corresponding releases in reverse press order.
                // A short second attempt handles partial cleanup without replaying the action.
                var release=ReleaseAfterPrefix(events,(int)sent);
                for(int attempt=0;attempt<2 && release.Length>0;attempt++)
                {
                    uint done=SendInput((uint)release.Length,release,size);
                    if(done>=(uint)release.Length)break;
                    if(done==0)continue;
                    var remaining=new Input[release.Length-(int)done];
                    Array.Copy(release,(int)done,remaining,0,remaining.Length);
                    release=remaining;
                }
            }
            return false;
        }

#if VALIDATE
        internal static string TestShortcutEvents(ActionShortcut chord,int previouslyAccepted=-1)
        {
            var events=BuildShortcutInput(chord);
            if(previouslyAccepted>=0)events=ReleaseAfterPrefix(events,previouslyAccepted);
            return string.Join(" ",Array.ConvertAll(events,item=>
                item.Data.Key.Key.ToString("X2")+":"+item.Data.Key.Flags.ToString()));
        }
#endif
    }
}
