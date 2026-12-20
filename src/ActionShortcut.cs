namespace CommandRing
{
    // One bounded, explicit keyboard action. No text, sequences, shell, or simulated mouse input.
    internal readonly struct ActionShortcut
    {
        internal readonly uint Mods, Key;
        internal readonly string Display;
        ActionShortcut(uint mods,uint key,string display){Mods=mods; Key=key; Display=display;}
        internal bool IsValid=>!string.IsNullOrEmpty(Display);

        internal bool Conflicts(Trigger trigger)=>IsValid && !trigger.IsMouse && Key==trigger.Key && Mods==trigger.Mods;

        internal static bool Parse(string text,out ActionShortcut shortcut)
        {
            shortcut=default;
            return Trigger.TrySplit(text,out uint mods,out string token) && Trigger.TryKey(token,out uint vk) &&
                TryFromKeyboard(mods,vk,out shortcut);
        }

        internal static bool TryFromKeyboard(uint mods,uint key,out ActionShortcut shortcut)
        {
            shortcut=default;
            if(!Trigger.TryKeyboardLabel(mods,key,out string label))return false;
            const uint alt=1,ctrl=2;
            bool function=key>=0x70 && key<=0x87;
            bool letter=(key>='A'&&key<='Z');
            bool digit=(key>='0'&&key<='9')||(key>=0x60&&key<=0x69);
            bool navigation=(key>=0x21&&key<=0x28);
            bool normalChord=(mods&(alt|ctrl))!=0 && (letter||digit||navigation||key==0x20);
            if(!function && !normalChord)return false;
            // Keep protected system/menu commands and common close-window/document combinations out.
            if(key==0x7B || (key==0x73 && (mods&(alt|ctrl))!=0) ||
               (key=='W' && (mods&ctrl)!=0) || (key==0x20 && (mods&(alt|ctrl))==alt))return false;
            shortcut=new ActionShortcut(mods,key,label);
            return true;
        }
    }
}
