#if VALIDATE
using System;
using System.IO;
using System.Linq;
using System.Windows;

namespace CommandRing
{
    internal static class ProfileValidation
    {
        internal static int Run(string output)
        {
            Directory.CreateDirectory(output);
            string log=Path.Combine(output,"profiles.log");
            int count=0;
            void Check(bool ok,string name)
            {
                if(!ok)throw new InvalidOperationException(name);
                File.AppendAllText(log,"OK "+(++count)+": "+name+Environment.NewLine);
            }
            try
            {
                var general=RingConfig.Defaults();
                general.Hotkey="Mouse5";
                general.GestureHotkey="Mouse4";
                general.ExcludedPrograms=new[]{"excluded.exe"};
                general.Theme=SettingsTheme.Cyberpunk;
                general.Slots[0].Label="General";
                var store=new RingStore(Path.Combine(output,"fixture-"+Guid.NewGuid().ToString("N")));
                Check(store.Save(general),"old config saves");
                var config=store.Load(out bool recovered);
                Check(!recovered && config.Profiles==null && config.SlotsFor("notepad.exe")[0].Label=="General","legacy settings preserve general profile");
                var a=new AppProfile{Program="notepad.exe",Count=3,Slots=config.Slots}.Copy();
                var b=new AppProfile{Program="other.exe",Count=12,Slots=config.Slots}.Copy();
                a.Slots[0].Label="Editor";
                b.Slots[0].Label="Other";
                config.Profiles=new[]{a,b};
                Check(config.SlotsFor("NOTEPAD.EXE").Length==3 && config.SlotsFor("notepad.exe")[0].Label=="Editor","exact case-insensitive profile and independent count");
                Check(config.SlotsFor("other.exe").Length==12 && config.SlotsFor("other.exe")[0].Label=="Other","second profile count and command");
                Check(config.SlotsFor("notepad2.exe")[0].Label=="General" && config.SlotsFor(null)[0].Label=="General","unknown or missing target uses general");
                Check(config.Slots[0].Label=="General" && a.Slots[0].Label=="Editor","no shared mutable commands");
                Check(Rules.Validate(config,false,out _),"valid config");
                b.Program="NOTEPAD.exe";
                Check(!Rules.Validate(config,false,out _),"duplicate rejected");
                b.Program="ApplicationFrameHost.exe";
                Check(!Rules.Validate(config,false,out _),"generic shared host rejected");
                b.Program="other.exe";
                b.Count=13;
                Check(!Rules.Validate(config,false,out _),"out of range count rejected");
                b.Count=12;
                b.Slots[11]=new Slot("Bad","key","Mouse5");
                Check(!Rules.Validate(config,false,out _),"invalid command in profile rejected");
                b.Slots[11]=new Slot("Hidden","off","");
                Check(store.Save(config),"profiles saved in same recoverable file");
                var next=store.Load(out recovered);
                Check(!recovered && next.Profiles.Length==2 && next.SlotsFor("other.exe")[11].Label=="Hidden","profiles persist across reload");
                Check(next.Theme==config.Theme && next.Hotkey==config.Hotkey && next.GestureHotkey==config.GestureHotkey &&
                    next.ExcludedPrograms.SequenceEqual(config.ExcludedPrograms),"theme trigger gesture exclusions preserved");

                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                RingConfig draft=null;
                var fresh=new SettingsWindow(general,true,c=>{draft=c;return "QA no write";});
                fresh.TestProfilePrograms("fresh.exe");
                Check(fresh.TestName=="General" && fresh.TestActiveCount==8,"new profile copies current general commands");
                fresh.TestName="Fresh edit";
                fresh.TestSwitchProfile(-1);
                Check(fresh.TestName=="General","new profile edit does not affect general");
                fresh.TestProfilePrograms("fresh.exe","second.exe");
                Check(fresh.TestName=="General","additional profile copies general commands");
                fresh.TestSwitchProfile(0);
                Check(fresh.TestName=="Fresh edit","old custom profile preserved when adding");
                fresh.TestProfilePrograms("second.exe");
                fresh.TestSave();
                Check(draft.Profiles.Length==1 && draft.Profiles[0].Program=="second.exe" && draft.Slots[0].Label=="General","remove only the selected app profile");
                fresh.Close();draft=null;
                var window=new SettingsWindow(next,true,c=>{draft=c;return "QA no write";});
                Check(window.TestName=="General" && window.TestActiveCount==8,"settings opens common profile");
                window.TestName="General edit";
                window.TestSwitchProfile(0);
                Check(window.TestName=="Editor" && window.TestActiveCount==3,"switch to first app");
                window.TestName="Editor edit";
                window.TestSetCount(4);
                window.TestSwitchProfile(1);
                Check(window.TestName=="Other" && window.TestActiveCount==12,"switch to second app");
                window.TestName="Other edit";
                window.TestSwitchProfile(-1);
                Check(window.TestName=="General edit" && window.TestActiveCount==8,"unsaved common draft retained");
                window.TestSwitchProfile(0);
                Check(window.TestName=="Editor edit" && window.TestActiveCount==4,"unsaved app draft and size retained");
                window.TestSave();
                Check(draft!=null && draft.Slots[0].Label=="General edit" && draft.SlotsFor("notepad.exe")[0].Label=="Editor edit" &&
                    draft.SlotsFor("other.exe")[0].Label=="Other edit", "save from an app profile saves all independent drafts");
                Check(next.Slots[0].Label=="General" && next.Profiles[0].Slots[0].Label=="Editor","cancel/unsaved settings do not mutate runtime");
                window.Close();
                app.Shutdown();
                File.AppendAllText(log,"PASS "+count+Environment.NewLine);
                return 0;
            }
            catch(Exception e){File.AppendAllText(log,e.ToString());return 1;}
        }
    }
}
#endif
