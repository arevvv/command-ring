#if VALIDATE
using System;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;
namespace CommandRing
{
    internal static class AppearanceStorageValidation
    {
        internal static int Run(string output)
        {
            Directory.CreateDirectory(output);
            string log=Path.Combine(output,"appearance-storage.log");
            int count=0;
            void Check(bool state,string text)
            {
                if(!state)throw new InvalidOperationException(text);
                File.AppendAllText(log,"OK "+(++count)+": "+text+Environment.NewLine);
            }
            try
            {
                var old=RingConfig.Defaults();
                old.Hotkey="Mouse5";old.Theme=SettingsTheme.Cyberpunk;
                old.ExcludedPrograms=new[]{"excluded.exe"};
                old.Slots[0].Label="General edit";
                old.Profiles=new[]{new AppProfile{Program="notepad.exe",Count=3,Slots=old.Slots}.Copy()};
                old.Profiles[0].Slots[0].Label="Editor edit";
                var store=new RingStore(Path.Combine(output,"fixture-"+Guid.NewGuid().ToString("N")));
                Check(store.Save(old),"1.5.1 settings save unchanged");
                var read=store.Load(out bool recovered);
                Check(!recovered && read.Appearance==null && read.EffectiveAppearance.SizePercent==100 &&
                    read.EffectiveAppearance.CornerRadius==0 && read.EffectiveAppearance.GapPercent==100 &&
                    read.EffectiveAppearance.OpacityPercent==100,"legacy file keeps original appearance");
                var draft=read.EffectiveAppearance;
                draft.SizePercent=140;draft.CornerRadius=10;draft.GapPercent=155;draft.OpacityPercent=85;
                Check(read.EffectiveAppearance.SizePercent==100,"draft has independent copy");
                read.Appearance=draft.Copy();
                Check(Rules.Validate(read,false,out _),"custom appearance is valid");
                Check(store.Save(read),"new appearance is saved with profiles");
                var reload=store.Load(out recovered);
                var app=reload.EffectiveAppearance;
                Check(!recovered && app.SizePercent==140 && app.CornerRadius==10 && app.GapPercent==155 &&
                    app.OpacityPercent==85,"all four settings survive restart");
                Check(reload.Theme==old.Theme && reload.Hotkey==old.Hotkey &&
                    reload.Slots[0].Label=="General edit" && reload.SlotsFor("notepad.exe")[0].Label=="Editor edit" &&
                    reload.ExcludedPrograms.Length==1,"old commands/profiles/hotkey/exclusions unchanged");
                app.SizePercent=79;reload.Appearance=app;
                Check(!Rules.Validate(reload,false,out _),"out-of-range size rejected");
                app.SizePercent=100;app.CornerRadius=13;Check(!Rules.Validate(reload,false,out _),"out-of-range rounding rejected");
                app.CornerRadius=0;app.GapPercent=181;Check(!Rules.Validate(reload,false,out _),"out-of-range gap rejected");
                app.GapPercent=100;app.OpacityPercent=79;Check(!Rules.Validate(reload,false,out _),"out-of-range opacity rejected");
                using(var data=new MemoryStream(Encoding.UTF8.GetBytes("{\"SizePercent\":125}")))
                {
                    var partial=(RingAppearance)new DataContractJsonSerializer(typeof(RingAppearance)).ReadObject(data);
                    Check(partial.IsValid && partial.SizePercent==125 && partial.CornerRadius==0 &&
                        partial.GapPercent==100 && partial.OpacityPercent==100,"partial future/migrated appearance uses sensible defaults");
                }
                File.AppendAllText(log,"PASS "+count+Environment.NewLine);
                return 0;
            }
            catch(Exception e){File.AppendAllText(log,e.ToString());return 1;}
        }
    }
}
#endif
