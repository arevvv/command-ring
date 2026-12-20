using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CommandRing
{
    internal enum PointerButton { None=0, Left=1, Right=2, Middle=3, X1=4, X2=5 }

    internal readonly struct Trigger
    {
        const uint Alt = 1, Control = 2, Shift = 4;
        const uint SupportedModifiers = Alt | Control | Shift;

        static readonly Dictionary<uint,string> NamedKeys = new Dictionary<uint,string>
        {
            [0x08]="Backspace", [0x0D]="Enter", [0x13]="Pause", [0x20]="Space",
            [0x21]="PageUp", [0x22]="PageDown", [0x23]="End", [0x24]="Home",
            [0x25]="Left", [0x26]="Up", [0x27]="Right", [0x28]="Down",
            [0x2D]="Insert", [0x2E]="Delete", [0x91]="ScrollLock",
        };

        internal readonly uint Mods, Key;
        internal readonly PointerButton Mouse;
        internal readonly string Display;
        internal Trigger(uint mods,uint key,PointerButton mouse,string display)
        {Mods=mods; Key=key; Mouse=mouse; Display=display;}
        internal bool IsMouse => Mouse != PointerButton.None;

        // A bare letter or number is still legitimate, but the settings UI must warn
        // before saving: the global shortcut replaces that ordinary typing key.
        internal bool RequiresPlainKeyConfirmation => !IsMouse && Mods == 0 && IsTypingKey(Key);
        internal bool RequiresPlainMouseConfirmation => Mods == 0 && Mouse == PointerButton.Middle;

        static bool IsLetterOrNumber(uint key) =>
            (key >= 'A' && key <= 'Z') || (key >= '0' && key <= '9');

        static bool IsNumpadNumber(uint key) => key >= 0x60 && key <= 0x69;
        static bool IsTypingKey(uint key) => IsLetterOrNumber(key) || IsNumpadNumber(key);
        static bool IsFunction(uint key) => key >= 0x70 && key <= 0x87;

        static string Prefix(uint mods) =>
            ((mods & Control) != 0 ? "Ctrl+" : "") +
            ((mods & Alt) != 0 ? "Alt+" : "") +
            ((mods & Shift) != 0 ? "Shift+" : "");

        internal static bool TryFromKeyboard(uint mods, uint virtualKey, out Trigger binding)
        {
            binding=default;
            if ((mods & ~SupportedModifiers) != 0 || virtualKey == 0x7B) return false; // Windows / F12.
            if (mods == 0 && !IsTypingKey(virtualKey) && !IsFunction(virtualKey) &&
                virtualKey != 0x13 && virtualKey != 0x2D && virtualKey != 0x91) return false;
            if (((mods & Alt) != 0 && virtualKey == 0x73) || // Alt+F4
                (mods == Alt && virtualKey == 0x20) || // system menu
                ((mods & (Control | Alt)) == (Control | Alt) && virtualKey == 0x2E) ||
                (mods == Control && Rules.Keys.ContainsValue((int)virtualKey))) return false;

            if(!TryKeyboardLabel(mods,virtualKey,out string label))return false;
            binding=new Trigger(mods,virtualKey,PointerButton.None,label);
            return true;
        }

        internal static bool TryFromMouse(uint mods,PointerButton mouse,out Trigger binding)
        {
            binding=default;
            if ((mods & ~SupportedModifiers) != 0) return false;
            string label;
            switch(mouse)
            {
                case PointerButton.X1: label="Mouse4"; break;
                case PointerButton.X2: label="Mouse5"; break;
                case PointerButton.Middle: label="Middle"; break;
                default: return false;
            }
            binding=new Trigger(mods,0,mouse,Prefix(mods)+label);
            return true;
        }

        internal static bool TryKeyboardLabel(uint mods,uint key,out string display)
        {
            display=null;
            if((mods&~SupportedModifiers)!=0)return false;
            string label;
            if(IsLetterOrNumber(key))label=((char)key).ToString();
            else if(IsNumpadNumber(key))label="Num"+(key-0x60).ToString(CultureInfo.InvariantCulture);
            else if(IsFunction(key))label="F"+(key-0x6F).ToString(CultureInfo.InvariantCulture);
            else if(!NamedKeys.TryGetValue(key,out label))return false;
            display=Prefix(mods)+label;
            return true;
        }

        internal static bool TrySplit(string text,out uint mods,out string token)
        {
            mods=0;token=null;
            if(string.IsNullOrWhiteSpace(text)||text.Length>55)return false;
            var parts=text.Split('+').Select(p=>p.Trim().ToUpperInvariant()).ToArray();
            if(parts.Length==0 || parts.Length>4 || parts.Any(p=>p.Length==0))return false;
            for(int i=0;i<parts.Length-1;i++)
            {
                uint bit=parts[i]=="CTRL"?Control:parts[i]=="ALT"?Alt:parts[i]=="SHIFT"?Shift:0u;
                if(bit==0 || (mods&bit)!=0)return false;
                mods|=bit;
            }
            token=parts[parts.Length-1];
            return true;
        }

        internal static bool TryKey(string token,out uint key)
        {
            if(token=="ПРОБЕЛ")key=0x20;
            else if(token.Length==1 && IsLetterOrNumber(token[0]))key=token[0];
            else if(token.Length==4 && token.StartsWith("NUM",StringComparison.Ordinal) && token[3]>='0' && token[3]<='9')
                key=(uint)(0x60+token[3]-'0');
            else if(token.StartsWith("F",StringComparison.Ordinal) &&
                int.TryParse(token.Substring(1),NumberStyles.None,CultureInfo.InvariantCulture,out int f) && f>=1 && f<=24)
                key=(uint)(0x6F+f);
            else key=NamedKeys.FirstOrDefault(e=>string.Equals(e.Value,token,StringComparison.OrdinalIgnoreCase)).Key;
            return key!=0;
        }

        internal static bool Parse(string text,out Trigger binding)
        {
            binding=default;
            if(!TrySplit(text,out uint mods,out string token))return false;
            switch(token)
            {
                case "MOUSE3": case "MIDDLE": return TryFromMouse(mods,PointerButton.Middle,out binding);
                case "MOUSE4": case "X1": return TryFromMouse(mods,PointerButton.X1,out binding);
                case "MOUSE5": case "X2": return TryFromMouse(mods,PointerButton.X2,out binding);
            }
            return TryKey(token,out uint key) && TryFromKeyboard(mods,key,out binding);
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
