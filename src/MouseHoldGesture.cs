namespace CommandRing
{
    internal enum HoldDecision { Pass, Consume, Arm, Cancel, Complete }

    // One physical down owns its matching up, even if canceled or settings change meanwhile.
    // Called only for button messages; no pointer-move collection or key logger.
    internal sealed class MouseHoldGesture
    {
        internal const int HoldMilliseconds=160;
        PointerButton owner;
        uint downTime,requiredAge;
        bool canceled, shown;
        long serial;

        internal bool Pending=>owner!=PointerButton.None;
        internal long Token=>serial;
        internal bool Owns(PointerButton button)=>Pending && owner==button;
        internal bool CanShow(long token)=>Pending && token==serial && !canceled && !shown;
        internal bool CanContinue(long token)=>Pending && token==serial && !canceled;
        internal bool MarkShown(long token)
        {
            if(!CanShow(token))return false;
            shown=true;
            return true;
        }

        internal void Cancel(long token)
        {
            if(Pending && token==serial)canceled=true;
        }

        internal HoldDecision Feed(Trigger configured,PointerButton button,bool down,uint mods,bool injected,bool enabled,uint time,bool immediate=false)
        {
            if(injected || button==PointerButton.None)return HoldDecision.Pass;
            if(Owns(button))
            {
                if(down)return HoldDecision.Consume;
                var result=!canceled && shown && enabled && Age(downTime,time)>=requiredAge?
                    HoldDecision.Complete:HoldDecision.Cancel;
                owner=PointerButton.None;
                canceled=shown=false;
                return result;
            }
            if(Pending || !enabled || !down || !configured.IsMouse || configured.Mouse!=button || configured.Mods!=mods)
                return HoldDecision.Pass;
            owner=button;downTime=time;requiredAge=immediate?0u:(uint)HoldMilliseconds;serial++;
            canceled=shown=false;
            return HoldDecision.Arm;
        }

        internal static uint Age(uint first,uint now)=>unchecked(now-first);
    }

    internal readonly struct HoldActivation
    {
        internal readonly long Token;
        internal readonly PixelPoint Origin;
        internal readonly System.IntPtr Foreground;
        internal readonly Native.Foreground Target;
        internal HoldActivation(long token,PixelPoint origin,System.IntPtr foreground,Native.Foreground target)
        {Token=token;Origin=origin;Foreground=foreground;Target=target;}
    }
}
