using System;
using System.Globalization;
using System.Linq;

namespace CommandRing
{
    internal enum PointerButton { None=0, Left=1, Right=2, Middle=3, X1=4, X2=5 }

    internal readonly struct Trigger
    {
        internal readonly uint Mods, Key;
        internal readonly PointerButton Mouse;
        internal readonly string Display;
        internal Trigger(uint mods,uint key,PointerButton mouse,string display)
        {Mods=mods; Key=key; Mouse=mouse; Display=display;}
        internal bool IsMouse => Mouse != PointerButton.None;

        internal static bool Parse(string text,out Trigger binding)
        {
            binding=default;
            if(string.IsNullOrWhiteSpace(text)||text.Length>55) return false;
            var parts=text.Split('+').Select(p=>p.Trim().ToUpperInvariant()).ToArray();
            if(parts.Length==0 || parts.Length>4 || parts.Any(p=>p.Length==0))return false;
            uint mods=0;
            for(int i=0;i<parts.Length-1;i++)
            {
                uint bit=parts[i]=="CTRL"?2u:parts[i]=="ALT"?1u:parts[i]=="SHIFT"?4u:0u;
                if(bit==0 || (mods&bit)!=0)return false;
                mods|=bit;
            }
            string label;
            uint key=0;
            PointerButton mouse=PointerButton.None;
            string p=parts[parts.Length-1];
            switch(p)
            {
                case "MOUSE3": case "MIDDLE": mouse=PointerButton.Middle; label="Middle"; break;
                case "MOUSE4": case "X1": mouse=PointerButton.X1; label="Mouse4"; break;
                case "MOUSE5": case "X2": mouse=PointerButton.X2; label="Mouse5"; break;
                case "SPACE": case "ПРОБЕЛ": key=0x20; label="Space"; break;
                case "HOME": key=0x24; label="Home"; break;
                case "END": key=0x23; label="End"; break;
                case "PAGEUP": key=0x21; label="PageUp"; break;
                case "PAGEDOWN": key=0x22; label="PageDown"; break;
                case "LEFT": key=0x25; label="Left"; break;
                case "UP": key=0x26; label="Up"; break;
                case "RIGHT": key=0x27; label="Right"; break;
                case "DOWN": key=0x28; label="Down"; break;
                default:
                    if(p.Length==1 && ((p[0]>='A'&&p[0]<='Z')||(p[0]>='0'&&p[0]<='9')))
                    {key=p[0];label=p;}
                    else if(p.StartsWith("F",StringComparison.Ordinal) && int.TryParse(p.Substring(1),NumberStyles.None,CultureInfo.InvariantCulture,out int f)
                        && f>=1 && f<=24 && f!=12)
                    {key=(uint)(0x6F+f);label="F"+f.ToString(CultureInfo.InvariantCulture);}
                    else return false;
                    break;
            }
            if(mouse==PointerButton.Middle && mods==0)return false;
            if(mouse==PointerButton.None)
            {
                if(mods==0 && (key<0x70 || key>0x87))return false;
                if((mods&1)!=0 && key==0x73)return false; // Alt+F4 remains with Windows.
                if(mods==1 && key==0x20)return false; // Alt+Space system menu.
                if(mods==2 && Rules.Keys.ContainsValue((int)key))return false; // Don't consume an action this ring can send.
            }
            string prefix=((mods&2)!=0?"Ctrl+":"")+((mods&1)!=0?"Alt+":"")+((mods&4)!=0?"Shift+":"");
            binding=new Trigger(mods,key,mouse,prefix+label);
            return true;
        }
    }

    internal enum MouseDecision { Pass, Consume, Trigger }

    internal sealed class MousePair
    {
        Trigger held;
        bool abandoned;
        internal void Abandon() { if (Pending) abandoned=true; }
        internal bool Pending => held.IsMouse;
        internal bool Owns(PointerButton button) => Pending && held.Mouse==button;
        internal MouseDecision Feed(Trigger configured,PointerButton button,bool down,uint mods,bool injected,bool enabled)
        {
            if(injected || button==PointerButton.None) return MouseDecision.Pass;
            if(Owns(button))
            {
                if(down) return MouseDecision.Consume;
                var before=held; held=default;
                return !abandoned && enabled && before.Display==configured.Display ? MouseDecision.Trigger : MouseDecision.Consume;
            }
            if(Pending || !enabled || !down || !configured.IsMouse || configured.Mouse!=button || configured.Mods!=mods)
                return MouseDecision.Pass;
            held=configured;
            abandoned=false;
            return MouseDecision.Consume;
        }
    }
}