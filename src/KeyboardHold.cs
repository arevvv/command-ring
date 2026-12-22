using System;
using System.Windows.Threading;

namespace CommandRing
{
    // WM_HOTKEY has no key-up partner. Sample only this registered chord, and only while its ring is open.
    // Mouse holds use positive tokens; keyboard holds use negative tokens.
    internal sealed class KeyboardHold
    {
        readonly Func<Trigger,bool> pressed;
        readonly Func<bool> canSelect;
        readonly Func<PixelPoint?> cursor;
        readonly Action<long,PixelPoint,bool> end;
        readonly DispatcherTimer timer;
        Trigger binding;
        long serial,active;
        internal bool Active=>active!=0;

        internal KeyboardHold(Dispatcher ui,Func<Trigger,bool> pressed,Func<bool> canSelect,
            Func<PixelPoint?> cursor,Action<long,PixelPoint,bool> end)
        {
            this.pressed=pressed;this.canSelect=canSelect;this.cursor=cursor;this.end=end;
            timer=new DispatcherTimer(DispatcherPriority.Input,ui){Interval=TimeSpan.FromMilliseconds(16)};
            timer.Tick+=(_,__)=>Check();
        }

        internal bool Begin(Trigger value,Func<long,bool> open)
        {
            if(Active || value.IsMouse || value.Key==0 || !pressed(value))return false;
            long token=--serial;
            active=token;binding=value;
            try
            {
                if(!open(token) || active!=token){Closed(token);return false;}
                timer.Start();
                return true;
            }
            catch {Closed(token);throw;}
        }

        internal void Closed(long token)
        {
            if(active!=0 && active==token){timer.Stop();active=0;binding=default;}
        }

        internal void Stop()=>Closed(active);

        internal void Check()
        {
            if(!Active)return;
            if(!canSelect()){Finish(false);return;}
            if(!pressed(binding))Finish(true);
        }

        // A routed main-key release also catches a quick release/repress between two timer ticks.
        internal void OnKeyUp(uint vk)
        {
            if(!Active)return;
            if(vk==binding.Key)Finish(canSelect());
            else if(((vk==0x10 || vk==0xa0 || vk==0xa1) && (binding.Mods&4)!=0) ||
                    ((vk==0x11 || vk==0xa2 || vk==0xa3) && (binding.Mods&2)!=0) ||
                    ((vk==0x12 || vk==0xa4 || vk==0xa5) && (binding.Mods&1)!=0))Check();
        }

        void Finish(bool choose)
        {
            long token=active;
            Closed(token); // close may synchronously re-enter through popup.Closed.
            var point=choose?cursor():null;
            end(token,point.GetValueOrDefault(),point.HasValue);
        }
    }
}
