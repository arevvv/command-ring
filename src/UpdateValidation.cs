#if VALIDATE
using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Collections.Generic;

namespace CommandRing
{
    internal static class UpdateValidation
    {
        internal static int Run(string output)
        {
            Directory.CreateDirectory(output);
            var results = new List<string>();
            void Check(bool ok,string name) { if(!ok) throw new Exception(name); results.Add("PASS "+name); }
            void Reject(Action a,string name) { bool bad=false; try { a(); } catch { bad=true; } Check(bad,name); }
            var directory=Path.Combine(output,"fixtures-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try {
                var old=new Version(1,2,3);
                var latest = new Version(1,10,0);
                string zipname="CommandRing-1.10.0-win-x64.zip", root=UpdateService.Repo+"/releases/download/v1.10.0/";
                string zipUrl=root+zipname;
                string metadata="{\"draft\":false,\"prerelease\":false,\"tag_name\":\"v1.10.0\",\"html_url\":\""+
                    UpdateService.Repo+"/releases/tag/v1.10.0\",\"assets\":[{\"name\":\""+zipname+"\",\"browser_download_url\":\""+zipUrl+
                    "\",\"size\":100},{\"name\":\""+zipname+".sha256\",\"browser_download_url\":\""+zipUrl+".sha256\",\"size\":96}]}";
                byte[] B(string s) { return Encoding.UTF8.GetBytes(s); }
                UpdateRelease Read(string json) { return UpdateService.ParseMetadata(B(json),old); }
                var release=Read(metadata);
                Check(release.Version==latest && release.PageUrl==UpdateService.Repo+"/releases/tag/v1.10.0", "valid canonical newer release");
                Check(UpdateService.ParseMetadata(B(metadata),latest)==null,"equal version skipped");
                Check(UpdateService.ParseMetadata(B(metadata),new Version(2,0,0))==null,"downgrade skipped");
                Check(Read(metadata.Replace("\"draft\":false","\"draft\":true"))==null,"draft skipped");
                Check(Read(metadata.Replace("\"prerelease\":false","\"prerelease\":true"))==null,"prerelease skipped");
                foreach(var s in new[]{"1.2.3","v01.2.3","v1.2","v1.2.3.0","v1.2.3-beta","v1.70000.0","v1.002.3","v1.2.3\n","v-1.2.3"})
                    Check(UpdateService.Tag(s)==null,"noncanonical tag rejected: "+s.Trim());
                Reject(()=>Read(metadata.Replace(zipUrl,"https://outside.invalid/anything.zip")),"noncanonical asset rejected");
                Reject(()=>Read(metadata.Replace("releases/tag/v","releases/evil/v")),"untrusted release page denied");
                Reject(()=>Read(metadata.Replace("\"size\":100","\"size\":2147483648")),"oversize ZIP refused");
                Reject(()=>Read(metadata.Replace("\"draft\":false,","")),"malformed metadata missing flags refused");
                foreach(var url in new[]{"https://release-assets.githubusercontent.com/object?token=a","https://objects.githubusercontent.com/obj",
                    "https://github-releases.githubusercontent.com/obj"})
                    Check(UpdateService.AllowedRedirect(new Uri(url)),"official CDN allowed: "+new Uri(url).Host);
                foreach(var url in new[]{"http://release-assets.githubusercontent.com/obj","https://release-assets.githubusercontent.com.evil.invalid/",
                    "https://name@objects.githubusercontent.com/obj","https://objects.githubusercontent.com:8443/obj","file:///c:/test"})
                    Check(!UpdateService.AllowedRedirect(new Uri(url)),"invalid CDN redirect refused: "+url);
                string hash; using(var mem=new MemoryStream(B("test"))) hash=UpdateService.Hash(mem);
                Check(hash=="9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08","SHA256 fixture");
                Check(UpdateService.Checksum(B(hash+"  "+zipname+"\r\n"),zipname)==hash, "release-script checksum accepted");
                foreach(var bad in new[]{hash+", "+zipname,hash+"  another.zip\n",hash+"  "+zipname+"\nextra",hash.Substring(1)+"  "+zipname})
                    Reject(()=>UpdateService.Checksum(B(bad),zipname),"bad checksum rejected");
                byte[] Archive(params string[] names) {
                    using(var s=new MemoryStream()) {
                        using(var z=new ZipArchive(s,ZipArchiveMode.Create,true))foreach(var name in names) {
                            using(var entry=z.CreateEntry(name).Open()){var b=B("fixture");entry.Write(b,0,b.Length);}
                        }
                        return s.ToArray();
                    }
                }
                using(var dest=new MemoryStream()) {
                    UpdateService.Extract(Archive("CommandRing.exe","LICENSE","README.txt"),dest);
                    Check(Encoding.UTF8.GetString(dest.ToArray())=="fixture","only wanted EXE extracted");
                }
                foreach(var name in new[]{"../CommandRing.exe","..\\CommandRing.exe","C:/CommandRing.exe","commandring.exe","CommandRing.exe/","LICENSE"})
                    Reject(()=>{using(var dst=new MemoryStream()) UpdateService.Extract(Archive(name,"LICENSE","README.txt"),dst);}, "unexpected ZIP entry: "+name);
                Reject(()=>{using(var dst=new MemoryStream()) UpdateService.Extract(Archive("CommandRing.exe","LICENSE","README.txt","extra"),dst);},"extra entry rejected");
                Reject(()=>{using(var dst=new MemoryStream()) UpdateService.Extract(B("not a zip"),dst);},"bad ZIP refused");
                UpdateService.VerifyExe(typeof(UpdateService).Assembly.Location, UpdateService.Current);
                Check(true,"real local EXE matches AMD64, product, assembly, file and product version");
                Reject(()=>UpdateService.VerifyExe(typeof(UpdateService).Assembly.Location,new Version(99,99,99)),"mislabeled version denied");
                string next=Path.Combine(directory,"next.bin"),target=Path.Combine(directory,"existing.bin"),backup=Path.Combine(directory,"backup.bin");
                File.WriteAllText(next,"new data");File.WriteAllText(target,"old data");
                Reject(()=>UpdateService.VerifyExe(next,latest),"non-PE denied");
                Reject(()=>UpdateService.ReplaceAndStart(next,target,backup,()=>false),"startup failure reported");
                Check(File.ReadAllText(target)=="old data","old bytes restored after failed startup");
                File.WriteAllText(next,"new data");
                UpdateService.ReplaceAndStart(next,target,backup,()=>true);
                Check(File.ReadAllText(target)=="new data" && File.ReadAllText(backup)=="old data","atomic replace retains old bytes until success");
                int code;
                Check(UpdateService.TryHandleHelper(new[]{"--apply-ring-update","nonsense"},out code) && code!=0,"malformed helper call fails closed");
                Check(!UpdateService.TryHandleHelper(Array.Empty<string>(),out code),"ordinary startup unaffected");
                File.WriteAllLines(Path.Combine(output,"update-core.log"),results); return 0;
            } catch(Exception e) { results.Add("FAIL "+e);File.WriteAllLines(Path.Combine(output,"update-core.log"),results);return 1; }
            finally {
                foreach(var n in new[]{"next.bin","existing.bin","backup.bin"}) try{File.Delete(Path.Combine(directory,n));}catch{}
                try{Directory.Delete(directory,false);}catch{}
            }
        }
    }
}
#endif
