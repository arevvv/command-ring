#if VALIDATE
using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Reflection;
using System.Windows.Controls.Primitives;
using System.Windows.Controls;
using System.Collections;

namespace CommandRing
{
    internal static class UpdateSettingsValidation
    {
        static readonly DataContractJsonSerializer Serializer=new DataContractJsonSerializer(typeof(RingConfig));
        static byte[] Encode(RingConfig config)
        {
            using(var buffer=new MemoryStream()){Serializer.WriteObject(buffer,config);return buffer.ToArray();}
        }
        static RingConfig Decode(byte[] encoded)
        {
            using(var buffer=new MemoryStream(encoded))return (RingConfig)Serializer.ReadObject(buffer);
        }
        static void Toggle(CheckBox box)
        {
            typeof(ToggleButton).GetMethod("OnClick",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(box,null);
        }
        static Button FindButton(DependencyObject node,string caption)
        {
            var found=node as Button;if(found!=null&&Equals(found.Content,caption))return found;
            foreach(object child in LogicalTreeHelper.GetChildren(node))
            {
                if(child is DependencyObject d){var b=FindButton(d,caption);if(b!=null)return b;}
            }
            return null;
        }
        internal static int Run(string output)
        {
            // Only the test log is written. WPF edits, serializer and callbacks operate on synthetic state.
            Directory.CreateDirectory(output);string log=Path.Combine(output,"update-settings-qa.log");
            File.WriteAllText(log,"");int count=0;
            Action<bool,string> check=(ok,name)=>{if(!ok)throw new InvalidOperationException(name);count++;File.AppendAllText(log,"OK "+name+Environment.NewLine);};
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
            app.Startup+=(_,__)=> {
                try
                {
                    var legacy=RingConfig.Defaults();legacy.Hotkey="Mouse5";legacy.HoldToOpen=true;
                    legacy.Theme=SettingsTheme.Cyberpunk;legacy.Appearance=new RingAppearance {SizePercent=124,CornerRadius=6,GapPercent=135,OpacityPercent=91};
                    legacy.Profiles=new[]{new AppProfile{Program="notepad.exe",Count=6,Slots=RingConfig.Defaults().Slots}};
                    legacy.ExcludedPrograms=new[]{"calc.exe"};
                    byte[] oldJson=Encode(legacy);string oldText=Encoding.UTF8.GetString(oldJson);
                    check(!oldText.Contains("AutoUpdate")&&!oldText.Contains("DisableUpdateCheck"),"legacy fixture contains neither update field");
                    var old=Decode(oldJson);
                    check(!old.DisableUpdateCheck&&!old.AutoUpdate,"migration checks at startup and never installs silently by default");
                    RingConfig saved=null;
                    var w=new SettingsWindow(old,true,c=>{saved=c;return null;});
                    check(!w.TestIsUpdates,"default Commands layout unchanged");
                    w.TestUpdatesTab();check(w.TestIsUpdates,"actual Updates tab displays options alone");
                    check(w.TestStartupUpdate.IsChecked==true&&w.TestAutomaticUpdate.IsChecked==false,"old config populates true/false controls");
                    check(AutomationProperties.GetAutomationId(w.TestStartupUpdate)=="CheckUpdatesAtStartup"&&
                        AutomationProperties.GetAutomationId(w.TestAutomaticUpdate)=="AutoInstallUpdates","accessible update choices identified");
                    Toggle(w.TestStartupUpdate);Toggle(w.TestAutomaticUpdate);
                    w.TestAppearanceTab(true);check(w.TestIsAppearance&&!w.TestIsUpdates,"Appearance tab hides update section");
                    w.TestAppearanceTab(false);w.TestSwitchProfile(0);w.TestSwitchProfile(-1);
                    w.TestUpdatesTab();check(w.TestIsUpdates,"returning to Updates restores its layout");
                    check(!old.DisableUpdateCheck&&!old.AutoUpdate&&saved==null,"clicking edits only draft until Save");
                    check(w.TestStartupUpdate.IsChecked==false&&w.TestAutomaticUpdate.IsChecked==true,"choices survive switching profiles and tabs");
                    w.TestSave();check(saved!=null&&saved.DisableUpdateCheck&&saved.AutoUpdate,"save commits both choices independently");
                    var stored=Decode(Encode(saved));
                    check(stored.DisableUpdateCheck&&stored.AutoUpdate,"signed-in user's choices survive serialization");
                    check(stored.Hotkey=="Mouse5"&&stored.HoldToOpen&&stored.ExcludedPrograms.SequenceEqual(old.ExcludedPrograms)&&
                        stored.Theme==old.Theme&&stored.EffectiveAppearance.SizePercent==124&&
                        stored.Profiles[0].Program=="notepad.exe"&&stored.Profiles[0].Count==6&&stored.Slots[0].Label==old.Slots[0].Label,"preserves binding, hold mode, exclusions, theme, appearance and personal profiles");
                    bool canceledSave=false;var cancel=new SettingsWindow(stored,true,c=>{canceledSave=true;return null;});
                    cancel.TestUpdatesTab();Toggle(cancel.TestAutomaticUpdate);Toggle(cancel.TestStartupUpdate);
                    var btn=FindButton(cancel,"Отмена");check(btn!=null,"real Cancel action present");
                    btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,btn));
                    check(!canceledSave&&stored.DisableUpdateCheck&&stored.AutoUpdate,"Cancel does not persist any draft");
                    check(TrayController.CanAutoInstall(stored,StorageLoad.Primary,true,false),"healthy primary with explicit consent allows staging");
                    foreach(StorageLoad state in Enum.GetValues(typeof(StorageLoad)))if(state!=StorageLoad.Primary)
                        check(!TrayController.CanAutoInstall(stored,state,true,false),"automatic installation blocked for "+state);
                    check(!TrayController.CanAutoInstall(stored,StorageLoad.Primary,false,false)&&
                        !TrayController.CanAutoInstall(old,StorageLoad.Primary,true,false)&&
                        !TrayController.CanAutoInstall(stored,StorageLoad.Primary,true,true),"failed backup, missing consent or shutdown block auto install");
                    File.AppendAllText(log,"PASS "+count+" update settings checks"+Environment.NewLine);app.Shutdown(0);
                }
                catch(Exception e){File.AppendAllText(log,e.ToString());app.Shutdown(1);}
            };
            return app.Run();
        }
    }
}
#endif
