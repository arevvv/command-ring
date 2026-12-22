#if VALIDATE
using System;
using System.IO;
using System.Linq;
namespace CommandRing
{
    internal static class HoldModeStorageValidation
    {
        internal static int Run(string output)
        {
            Directory.CreateDirectory(output);
            string log=Path.Combine(output,"hold-mode-storage.log");
            int count=0;
            void Check(bool state,string text)
            {
                if(!state)throw new InvalidOperationException(text);
                File.AppendAllText(log,"OK "+(++count)+": "+text+Environment.NewLine);
            }
            try
            {
                var old=RingConfig.Defaults();
                old.Hotkey="Mouse5";old.GestureHotkey="Mouse4";old.Theme=SettingsTheme.Amber;
                old.ExcludedPrograms=new[]{"excluded.exe"};
                old.Appearance=new RingAppearance{SizePercent=125,CornerRadius=6,GapPercent=130,OpacityPercent=91};
                old.Slots[0].Label="General edit";
                old.Profiles=new[]{new AppProfile{Program="notepad.exe",Count=3,Slots=old.Slots}.Copy()};
                old.Profiles[0].Slots[0].Label="Editor edit";
                var store=new RingStore(Path.Combine(output,"fixture-"+Guid.NewGuid().ToString("N")));
                Check(store.Save(old),"legacy configuration stores without hold flag");
                var read=store.Load(out bool recovered);
                Check(!recovered && !read.HoldToOpen,"missing flag defaults to prior toggle mode");
                read.HoldToOpen=true;
                Check(Rules.Validate(read,false,out _),"mouse hold and separate gesture coexist");
                Check(store.Save(read),"hold mode saved");
                var reopened=store.Load(out recovered);
                Check(!recovered && reopened.HoldToOpen,"hold mode survives reload");
                Check(reopened.Hotkey==old.Hotkey && reopened.GestureHotkey==old.GestureHotkey &&
                    reopened.Theme==old.Theme && reopened.ExcludedPrograms.SequenceEqual(old.ExcludedPrograms) &&
                    reopened.Slots[0].Label=="General edit" && reopened.SlotsFor("notepad.exe")[0].Label=="Editor edit" &&
                    reopened.EffectiveAppearance.SizePercent==125 && reopened.EffectiveAppearance.CornerRadius==6 &&
                    reopened.EffectiveAppearance.GapPercent==130 && reopened.EffectiveAppearance.OpacityPercent==91,
                    "profiles, commands, appearance, shortcuts, exclusions preserved");
                reopened.Hotkey="Ctrl+Shift+K";
                Check(Rules.Validate(reopened,false,out _),"keyboard hold with separate mouse gesture");
                reopened.HoldToOpen=false;
                Check(store.Save(reopened) && !store.Load(out _).HoldToOpen,"toggle mode saved and restored");
                File.AppendAllText(log,"PASS "+count+Environment.NewLine);
                return 0;
            }
            catch(Exception e){File.AppendAllText(log,e.ToString());return 1;}
        }
    }
}
#endif
