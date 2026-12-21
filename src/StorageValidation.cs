#if VALIDATE
using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;

namespace CommandRing
{
    internal static class StorageValidation
    {
        internal static int Probe(string isolatedDirectory)
        {
            // QA build only. Report an exit status, never settings paths, URLs, values or labels.
            var store = new RingStore(isolatedDirectory);
            store.Load(out _);
            return store.LastLoad == StorageLoad.Primary ? 0 : 4;
        }

        internal static int Run(string output)
        {
            string root = Path.GetFullPath(output);
            Directory.CreateDirectory(root);
            string profile = Path.Combine(root, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(profile);
            string nativeFile = Path.Combine(profile, "settings.json");
            string backup = nativeFile + ".bak";
            string lockFile = nativeFile + ".lock";
            string log = Path.Combine(root, "storage-tests.txt");
            int count = 0;
            void Check(bool ok, string description)
            {
                if (!ok) throw new InvalidOperationException(description);
                File.AppendAllText(log, "OK " + ++count + ": " + description + Environment.NewLine);
            }

            try
            {
                var store = new RingStore(profile);
                store.Load(out bool recovered);
                Check(!recovered && store.LastLoad == StorageLoad.Empty, "new profile without files shows defaults without writing");
                Check(!File.Exists(nativeFile), "new profile read has no side effects");
                string letters = "ZYXWVUTSRQPONMLKJIHGFE";
                char spare = letters.First(c => !DriveInfo.GetDrives().Any(x => char.ToUpperInvariant(x.Name[0]) == c));
                string target = spare + @":\Unplugged\Tool.exe";
                var c = RingConfig.Defaults();
                c.Theme = SettingsTheme.Cyberpunk;
                c.Hotkey = "Ctrl+Shift+K";
                c.Slots[0].Label = "Offline disk";
                c.Slots[0].Kind = "app";
                c.Slots[0].Value = target;
                Check(Rules.AppPath(target,false,out _) && !Rules.AppPath(target,true,out _), "stored ordinary path is valid while actual launch refuses absent drive");
                Check(!Rules.Validate(c,true,out _), "new absent target is not accepted by UI validation");
                Check(Rules.Validate(c,true,out _,c), "existing absent target does not block unrelated settings changes");
                Check(!Rules.AppPath(@"Z:Tool.exe",false,out _) && !Rules.AppPath(@"\\host\share\x.exe",false,out _) &&
                      !Rules.AppPath(@"\\?\C:\bin\x.exe",false,out _) && !Rules.AppPath(@"C:\bin\x.exe:stream",false,out _) &&
                      !Rules.AppPath(@"C:\bin\x.cmd",false,out _), "drive relative, UNC, device paths, alternate streams and non-EXEs stay forbidden");
                Check(store.Save(c) && File.Exists(backup), "first save creates primary and backup");
                string oldCwd = Environment.CurrentDirectory;
                try
                {
                    Environment.CurrentDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32");
                    var restart = new RingStore(profile).Load(out recovered);
                    Check(!recovered && restart.Theme == c.Theme && restart.Slots[0].Value == target && restart.Hotkey == c.Hotkey,
                        "restart from System32 retains custom theme, key and absent-drive sector");
                }
                finally { Environment.CurrentDirectory = oldCwd; }

                c.Slots[0].Label = "Latest offline";
                Check(store.Save(c) && File.ReadAllText(backup) == File.ReadAllText(nativeFile),"later save mirrors the latest committed file");
                string invalid = "invalid synthetic config";
                File.WriteAllText(nativeFile, invalid);
                var afterDamage = new RingStore(profile);
                var fromBackup = afterDamage.Load(out recovered);
                Check(recovered && afterDamage.LastLoad == StorageLoad.Backup && fromBackup.Slots[0].Label == "Latest offline",
                    "malformed primary recovers latest good backup");
                Check(File.ReadAllText(nativeFile) == invalid, "backup load is read-only");
                c.Slots[0].Label = "After recovery";
                Check(afterDamage.Save(c), "saving recovered settings commits atomically");
                var corrupt = Directory.GetFiles(profile,"settings.json.corrupt-*");
                Check(corrupt.Length==1 && File.ReadAllText(corrupt[0])==invalid,"previous malformed bytes are kept separately");
                Check(afterDamage.Load(out recovered).Slots[0].Label == "After recovery" && !recovered,"saved recovery survives restart");
                using (new FileStream(lockFile,FileMode.Open,FileAccess.Write,FileShare.None))
                {
                    bool refused = false;
                    try { store.Save(c); } catch (IOException) { refused=true; }
                    Check(refused,"another writer cannot interleave saves");
                }
                RingStore blocked;
                using (new FileStream(nativeFile,FileMode.Open,FileAccess.Read,FileShare.None))
                {
                    blocked=new RingStore(profile);
                    blocked.Load(out recovered);
                    Check(recovered && blocked.LastLoad==StorageLoad.Unreadable,"busy primary does not silently show an outdated backup");
                }
                bool collision = false;
                try { blocked.Save(c); } catch (IOException) { collision=true; }
                Check(collision,"fallback editor cannot overwrite a newly accessible good primary");
                var relative=new RingStore("relative-config");
                relative.Load(out recovered);
                Check(recovered && relative.LastLoad==StorageLoad.Unreadable,"relative store cannot use working folder as a profile");
                bool refusedRelative=false;
                try{relative.Save(c);}catch(IOException){refusedRelative=true;}
                Check(refusedRelative,"missing canonical profile cannot create CWD config");

                File.WriteAllText(nativeFile, invalid);
                File.WriteAllText(backup, invalid);
                var noCopies=new RingStore(profile); noCopies.Load(out recovered);
                Check(recovered && noCopies.LastLoad==StorageLoad.Unreadable &&
                      File.ReadAllText(nativeFile)==invalid && File.ReadAllText(backup)==invalid,
                    "both files invalid: temporary defaults without writes");
                using (var stream = new FileStream(nativeFile,FileMode.Create))
                {
                    c.Slots=c.Slots.Take(RingConfig.DefaultActiveSlots).ToArray();
                    new DataContractJsonSerializer(typeof(RingConfig)).WriteObject(stream,c);
                }
                var legacy=new RingStore(profile).Load(out recovered);
                Check(!recovered && legacy.Slots.Length==RingConfig.MaxActiveSlots && legacy.Slots[0].Value==target,
                    "known eight-slot migration still keeps offline program and fills dormant slots");

                string local2=Path.Combine(root,Guid.NewGuid().ToString("N"));
                string external2=Path.Combine(root,Guid.NewGuid().ToString("N"));
                string externalFile=Path.Combine(external2,"settings.json");
                var newPair=new RingStore(local2,external2);
                var fresh=newPair.Load(out recovered);
                Check(!recovered && newPair.LastLoad==StorageLoad.Empty && !Directory.Exists(external2),
                    "never used profile does not seed the factory layout");
                var firstUser=new RingStore(local2);
                var user=RingConfig.Defaults(); user.Theme=SettingsTheme.Cyberpunk; user.Hotkey="Ctrl+Shift+K";
                user.Slots[0]=new Slot("Offline disk","app",target);
                for (int i=1;i<8;i++) user.Slots[i].Label="Custom "+i;
                Check(firstUser.Save(user),"legacy custom eight-sector configuration saved");
                string beforeMigration=File.ReadAllText(Path.Combine(local2,"settings.json"));
                RingConfig migrated=newPair.Load(out recovered);
                Check(!recovered && newPair.LastLoad==StorageLoad.Primary && migrated.Slots[7].Label=="Custom 7"
                    && !Directory.Exists(external2) && File.ReadAllText(Path.Combine(local2,"settings.json"))==beforeMigration,
                    "opening an existing 1.3.1 profile changes no files");
                Check(newPair.ProtectExisting() && !newPair.ProtectExisting() && File.Exists(externalFile),
                    "explicit upgrade seeds exactly once, never overwriting an existing external copy");
                user.Slots[7].Label="New seventh";
                Check(newPair.Save(user) && File.Exists(externalFile+".previous"),"explicit save protects two bounded external generations");
                Directory.Move(local2,local2+".parked"); // Simulate entire LocalAppData product folder gone; preserve evidence.
                var reboot=new RingStore(local2,external2);
                var lost=reboot.Load(out recovered);
                Check(recovered && reboot.LastLoad==StorageLoad.IndependentBackup && lost.Theme==user.Theme &&
                    lost.Hotkey==user.Hotkey && lost.ActiveCount==8 && lost.Slots.Take(8).Select(x=>x.Label)
                    .SequenceEqual(user.Slots.Take(8).Select(x=>x.Label)) && lost.Slots[0].Value==target && !Directory.Exists(local2),
                    "restart without the whole local directory retains latest commands, theme and trigger");
                Check(reboot.Save(lost) && File.Exists(Path.Combine(local2,"settings.json.bak")),
                    "next explicit save after restoration safely rebuilds local primary and backup");
                Directory.Move(local2,local2+".parked2");
                File.WriteAllText(externalFile,"bad synthetic");
                var previousPair=new RingStore(local2,external2); var older=previousPair.Load(out recovered);
                Check(recovered && previousPair.LastLoad==StorageLoad.IndependentBackup && older.Hotkey==user.Hotkey &&
                    older.Slots[0].Value==target && File.ReadAllText(externalFile)=="bad synthetic",
                    "corrupt newest external copy falls back to previous without modifying either");
                var untouched=File.ReadAllBytes(externalFile+".previous");
                using(var exclusive=new FileStream(externalFile+".previous",FileMode.Open,FileAccess.Read,FileShare.None))
                {
                    var allBusy=new RingStore(local2,external2); var temporary=allBusy.Load(out recovered);
                    bool rejected=false; try{allBusy.Save(temporary);}catch(IOException){rejected=true;}
                    Check(recovered && rejected && !File.Exists(Path.Combine(local2,"settings.json")),
                        "temporary defaults cannot be saved over an unreadable stored profile");
                }
                Check(untouched.SequenceEqual(File.ReadAllBytes(externalFile+".previous")),
                    "last good external bytes survive a failed boot read and attempted save");
                Check(RingStore.UserRecoveryDirectory(@"C:\Users\Tester",@"C:\Users\Other\AppData\Roaming")==null &&
                    RingStore.UserRecoveryDirectory(@"C:\Users\Tester",@"C:\")==null &&
                    RingStore.UserRecoveryDirectory(@"C:\",@"C:\Users\Tester\AppData\Roaming")==null &&
                    RingStore.UserRecoveryDirectory(@"C:\Users\Tester",@"\\host\share\roaming")==null &&
                    RingStore.UserRecoveryDirectory(@"C:\Users\Tester",@"C:\Users\Tester\AppData\Roaming")
                    ==@"C:\Users\Tester\AppData\Roaming\CommandRing\Recovery",
                    "no other user, network share, relative path or root-volume fallback");
                File.AppendAllText(log,"PASS " + count + Environment.NewLine);
                return 0;
            }
            catch(Exception e)
            {
                File.AppendAllText(log,e.ToString()+Environment.NewLine);
                return 1;
            }
        }
    }
}
#endif
