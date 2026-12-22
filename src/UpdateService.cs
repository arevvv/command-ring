using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace CommandRing
{
    internal sealed class UpdateRelease
    {
        internal Version Version { get; private set; }
        internal string PageUrl { get { return UpdateService.Repo + "/releases/tag/v" + Version; } }
        internal string Zip { get { return "CommandRing-" + Version + "-win-x64.zip"; } }
        internal string Asset(string name) { return UpdateService.Repo + "/releases/download/v" + Version + "/" + name; }
        internal readonly long ZipBytes, SumBytes;
        internal readonly string ApiDigest;
        internal UpdateRelease(Version v, long zipBytes, long sumBytes, string digest)
        { Version = v; ZipBytes = zipBytes; SumBytes = sumBytes; ApiDigest = digest; }
    }

    internal sealed class PreparedUpdate : IDisposable
    {
        private readonly string directory, digest;
        private readonly Version version;
        private bool launched, disposed;
        internal PreparedUpdate(string dir, string sha, Version v) { directory = dir; digest = sha; version = v; }
        internal bool TryLaunch()
        {
            lock (this) {
                if (disposed || launched) return false;
                try { launched = UpdateService.Launch(directory, digest, version); } catch { return false; }
                return launched;
            }
        }
        public void Dispose()
        {
            lock (this) {
                if (!launched && !disposed) UpdateService.CleanStage(directory, false);
                disposed = true;
            }
        }
    }

    internal static class UpdateService
    {
        internal const string Repo = "https://github.com/arevvv/command-ring";
        private const string Api = "https://api.github.com/repos/arevvv/command-ring/releases/latest";
        private const string Apply = "--apply-ring-update", Restart = "--ring-updated";
        private const string Exe = "CommandRing.exe", Helper = "CommandRing.UpdateHelper.exe", StagePrefix = ".commandring-update-";
        private const int MaxZip = 16 * 1024 * 1024, MaxExe = 32 * 1024 * 1024;
        internal static bool SkipStartupCheck { get; private set; }
        private static string readyOnRestart;
        internal static void MarkReady()
        {
            var name=Interlocked.Exchange(ref readyOnRestart,null);
            if(name==null) return;
            try { using(var signal=EventWaitHandle.OpenExisting(name)) signal.Set(); } catch { }
        }
        private static string Self { get { return Path.GetFullPath(typeof(UpdateService).Assembly.Location); } }
        internal static Version Current { get { var v = typeof(UpdateService).Assembly.GetName().Version; return new Version(v.Major, v.Minor, v.Build); } }
        internal static void Require(bool good) { if (!good) throw new InvalidDataException("Проверка обновления не пройдена."); }
        internal static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        internal static Version Tag(string tag)
        {
            Version v;
            if (tag == null || tag.Length > 20 || !tag.StartsWith("v", StringComparison.Ordinal) ||
                !Version.TryParse(tag.Substring(1), out v) || v.Build < 0 || v.Revision != -1 ||
                v.Major > 65534 || v.Minor > 65534 || v.Build > 65534 || tag != "v" + v.ToString(3)) return null;
            return v;
        }
        #pragma warning disable 0649 // Fields populated by DataContractJsonSerializer.
        [DataContract] private sealed class ReleaseDto {
            [DataMember(IsRequired=true)] public string tag_name, html_url;
            [DataMember(IsRequired=true)] public bool prerelease, draft;
            [DataMember(IsRequired=true)] public AssetDto[] assets;
        }
        [DataContract] private sealed class AssetDto {
            [DataMember(IsRequired=true)] public string name, browser_download_url;
            [DataMember(IsRequired=true)] public long size;
            [DataMember] public string digest;
        }
        #pragma warning restore 0649
        internal static UpdateRelease ParseMetadata(byte[] bytes, Version current)
        {
            Require(bytes != null && bytes.Length <= 256 * 1024);
            ReleaseDto data;
            using (var stream = new MemoryStream(bytes, false))
                data = (ReleaseDto)new DataContractJsonSerializer(typeof(ReleaseDto)).ReadObject(stream);
            Require(data != null);
            var v = Tag(data.tag_name);
            if (data.draft || data.prerelease || v == null || v <= current) return null;
            var expected = new UpdateRelease(v, 0, 0, null);
            Require(data.html_url == expected.PageUrl && data.assets != null && data.assets.Length <= 128);
            var archive = data.assets.Single(a => a.name == expected.Zip);
            var sum = data.assets.Single(a => a.name == expected.Zip + ".sha256");
            Require(archive.browser_download_url == expected.Asset(archive.name) && sum.browser_download_url == expected.Asset(sum.name));
            Require(archive.size > 0 && archive.size <= MaxZip && sum.size > 0 && sum.size <= 1024);
            if (archive.digest != null) Require(Regex.IsMatch(archive.digest, @"\Asha256:[0-9a-f]{64}\z"));
            return new UpdateRelease(v, archive.size, sum.size, archive.digest == null ? null : archive.digest.Substring(7));
        }
        internal static Task<UpdateRelease> CheckAsync()
        {
            return Task.Run(() => ParseMetadata(Get(new Uri(Api), 256 * 1024, true, 12), Current));
        }
        internal static bool AllowedRedirect(Uri next)
        {
            return next != null && next.Scheme == "https" && next.IsDefaultPort && next.UserInfo.Length == 0 &&
                next.Fragment.Length == 0 && (next.Host == "release-assets.githubusercontent.com" ||
                next.Host == "objects.githubusercontent.com" || next.Host == "github-releases.githubusercontent.com");
        }
        private static byte[] Get(Uri initial, int limit, bool metadata, int seconds)
        {
            var uri = initial;
            using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(seconds))) {
                for (int i=0; i<5; ++i) {
                    deadline.Token.ThrowIfCancellationRequested();
                    var req = (HttpWebRequest)WebRequest.Create(uri);
                    req.Method = "GET"; req.UserAgent = "CommandRing-Updater/" + Current;
                    req.Accept = metadata ? "application/vnd.github+json" : "application/octet-stream";
                    req.AllowAutoRedirect = false; req.Credentials = null; req.UseDefaultCredentials = false;
                    req.Timeout = req.ReadWriteTimeout = seconds * 1000;
                    using (deadline.Token.Register(req.Abort))
                    using (var response = (HttpWebResponse)req.GetResponse()) {
                        int code = (int)response.StatusCode;
                        if (code == 301 || code == 302 || code == 303 || code == 307 || code == 308) {
                            Uri next;
                            if(metadata || !Uri.TryCreate(uri,response.Headers[HttpResponseHeader.Location],out next))
                                throw new InvalidDataException("Недопустимое перенаправление.");
                            Require(AllowedRedirect(next)); uri = next; continue;
                        }
                        Require(code == 200 && (response.ContentLength < 0 || response.ContentLength <= limit));
                        using (var input = response.GetResponseStream()) using (var output = new MemoryStream()) {
                            CopyBound(input, output, limit, deadline.Token);
                            Require(output.Length > 0 && (response.ContentLength < 0 || output.Length == response.ContentLength));
                            return output.ToArray();
                        }
                    }
                }
            }
            throw new InvalidDataException("Слишком много перенаправлений.");
        }
        private static void CopyBound(Stream input, Stream output, int limit, CancellationToken token)
        {
            var buf = new byte[16384]; int n; long total = 0;
            while ((n = input.Read(buf, 0, buf.Length)) > 0) {
                token.ThrowIfCancellationRequested(); total += n; Require(total <= limit); output.Write(buf, 0, n);
            }
        }
        internal static string Hash(Stream stream) { using (var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant(); }
        private static string FileHash(string path) { using (var s=File.OpenRead(path)) return Hash(s); }
        internal static string Checksum(byte[] bytes, string name)
        {
            Require(bytes != null && bytes.Length > 0 && bytes.Length <= 1024);
            var text = Encoding.ASCII.GetString(bytes);
            var m = Regex.Match(text, @"\A([a-fA-F0-9]{64})  " + Regex.Escape(name) + @"(?:\r?\n)?\z");
            Require(m.Success); return m.Groups[1].Value.ToLowerInvariant();
        }
        internal static void Extract(byte[] zip, Stream destination)
        {
            Require(zip != null && zip.Length > 0 && zip.Length <= MaxZip);
            using (var bytes = new MemoryStream(zip, false))
            using (var archive = new ZipArchive(bytes, ZipArchiveMode.Read)) {
                Require(archive.Entries.Count == 3);
                var names = new HashSet<string>(StringComparer.Ordinal) { Exe, "LICENSE", "README.txt" };
                foreach (var e in archive.Entries) {
                    Require(names.Remove(e.FullName) && e.Length > 0 && e.Length <= (e.FullName == Exe ? MaxExe : 1024*1024));
                    int type=(e.ExternalAttributes >> 16) & 0xF000;
                    Require((type == 0 || type == 0x8000) && (e.ExternalAttributes & ((int)FileAttributes.ReparsePoint | (int)FileAttributes.Directory)) == 0);
                }
                var entry = archive.GetEntry(Exe);
                using (var input = entry.Open()) CopyBound(input, destination, checked((int)entry.Length), CancellationToken.None);
                Require(destination.Length == entry.Length);
            }
        }
        internal static void VerifyExe(string path, Version version)
        {
            var expected = new Version(version.Major, version.Minor, version.Build, 0);
            using (var s = File.OpenRead(path)) using (var r = new BinaryReader(s)) {
                Require(s.Length >= 128 && s.Length <= MaxExe && r.ReadUInt16() == 0x5a4d);
                s.Position=0x3c; int offset=r.ReadInt32(); Require(offset >= 64 && offset <= s.Length-6);
                s.Position=offset; Require(r.ReadUInt32()==0x4550 && r.ReadUInt16()==0x8664);
            }
            var name = AssemblyName.GetAssemblyName(path);
            var meta = FileVersionInfo.GetVersionInfo(path);
            Require(name.Name == "CommandRing" && name.Version == expected && meta.ProductName == "Кольцо команд" &&
                meta.FileVersion == expected.ToString() && meta.ProductVersion == version.ToString(3));
        }
        internal static Task<PreparedUpdate> PrepareAsync(UpdateRelease release)
        {
            return Task.Run(() => {
                Require(release != null && release.Version > Current);
                string target = Self, dir = Path.GetDirectoryName(target);
                AssertLocation(target); VerifyExe(target,Current);
                string stage = Path.Combine(dir, StagePrefix + Guid.NewGuid().ToString("N"));
                Require(!Directory.Exists(stage) && !File.Exists(stage)); Directory.CreateDirectory(stage);
                try {
                    Plain(stage);
                    var sum = Get(new Uri(release.Asset(release.Zip+".sha256")), 1024, false, 15);
                    var zip = Get(new Uri(release.Asset(release.Zip)), MaxZip, false, 45);
                    Require(sum.Length == release.SumBytes && zip.Length == release.ZipBytes);
                    string hash=Checksum(sum, release.Zip);
                    using(var s = new MemoryStream(zip,false)) Require(Hash(s)==hash && (release.ApiDigest==null || release.ApiDigest==hash));
                    string next=Path.Combine(stage,Exe);
                    using (var f=new FileStream(next, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                        Extract(zip, f); f.Flush(true);
                    }
                    VerifyExe(next, release.Version);
                    return new PreparedUpdate(stage, FileHash(next), release.Version);
                } catch { CleanStage(stage,false); throw; }
            });
        }
        // Only local, non-elevated, writable portable installations may be replaced. No shell/elevation fallback.
        private static void AssertLocation(string target)
        {
            Require(Same(Path.GetFileName(target), Exe) && !target.StartsWith(@"\\",StringComparison.Ordinal) &&
                new DriveInfo(Path.GetPathRoot(target)).DriveType == DriveType.Fixed &&
                (File.GetAttributes(target) & FileAttributes.ReadOnly)==0);
            using (var id = WindowsIdentity.GetCurrent())
                Require(!new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator));
            foreach (var special in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.Windows }) {
                string p=Environment.GetFolderPath(special).TrimEnd('\\');
                if(p.Length>0) Require(!target.StartsWith(p+"\\", StringComparison.OrdinalIgnoreCase));
            }
            Plain(target);
        }
        private static void Plain(string path)
        {
            for (var p=Path.GetFullPath(path); p!=null; p=Path.GetDirectoryName(p))
                Require((File.GetAttributes(p)&FileAttributes.ReparsePoint)==0);
        }
        private static string StageId(string path)
        {
            string name=Path.GetFileName(path);
            Require(Regex.IsMatch(name, @"\A\.commandring-update-[0-9a-f]{32}\z")); return name.Substring(StagePrefix.Length);
        }
        internal static void CleanStage(string stage, bool helperOnly)
        {
            try {
                StageId(stage); Plain(stage);
                // No recursion or wildcard cleanup; a failed replacement's backup is never removed here.
                foreach(var name in helperOnly ? new[]{Helper} : new[]{Exe,Helper}) {
                    string p=Path.Combine(stage,name);
                    if(File.Exists(p)) { Plain(p); File.Delete(p); }
                }
                Directory.Delete(stage,false);
            } catch { }
        }
        private static Process StartExact(string path,string args,string cwd)
        {
            return Process.Start(new ProcessStartInfo(path,args){ WorkingDirectory=cwd, UseShellExecute=false });
        }
        private static string Num(long n) { return n.ToString(CultureInfo.InvariantCulture); }
        private static string EventName(string id) { return @"Local\CommandRing.UpdateReady." + id; }
        internal static bool Launch(string stage,string digest,Version version)
        {
            string id=StageId(stage), self=Self, dir=Path.GetDirectoryName(self), helper=Path.Combine(stage,Helper), next=Path.Combine(stage,Exe);
            AssertLocation(self); Plain(stage); Plain(next);
            Require(Same(Path.GetDirectoryName(stage),dir) && version>Current && FileHash(next)==digest);
            VerifyExe(next,version); VerifyExe(self,Current);
            File.Copy(self,helper,false);
            try {
                bool fresh;
                using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,EventName(id),out fresh))
                using(var parent=Process.GetCurrentProcess()) {
                    Require(fresh && FileHash(helper)==FileHash(self));
                    string args=Apply+" "+Num(parent.Id)+" "+Num(parent.StartTime.ToUniversalTime().Ticks)+" "+version+" "+digest;
                    using(var child=StartExact(helper,args,stage)) {
                        if(child == null || !ready.WaitOne(4500)) return false;
                        // This second signal is necessary: if the parent timed out, helper must not replace the app later.
                        using(var accept=EventWaitHandle.OpenExisting(EventName(id)+".accepted")) accept.Set();
                        return true;
                    }
                }
            } finally { /* The running helper and its staging area are cleaned by the restart or Dispose path. */ }
        }
        [StructLayout(LayoutKind.Sequential)] private struct BasicInfo { internal IntPtr Reserved1,Peb,Reserved2,Reserved3,Pid,Parent; }
        [DllImport("ntdll.dll")] private static extern int NtQueryInformationProcess(IntPtr process,int cls,out BasicInfo info,int length,out int used);
        private static int ActualParent()
        {
            BasicInfo b; int n;
            using(var me=Process.GetCurrentProcess()) Require(NtQueryInformationProcess(me.Handle,0,out b,Marshal.SizeOf(typeof(BasicInfo)),out n)==0);
            return checked((int)b.Parent.ToInt64());
        }
        private static Process BoundParent(string pid,string ticks,string path)
        {
            int id; long started;
            Require(int.TryParse(pid,NumberStyles.None,CultureInfo.InvariantCulture,out id) && id>0 && id==ActualParent());
            Require(long.TryParse(ticks,NumberStyles.None,CultureInfo.InvariantCulture,out started));
            var p=Process.GetProcessById(id);
            try { var handle=p.Handle; Require(p.StartTime.ToUniversalTime().Ticks==started && Same(p.MainModule.FileName,path)); return p; }
            catch { p.Dispose(); throw; }
        }
        internal static bool TryHandleHelper(string[] args, out int exitCode)
        {
            exitCode=0;
            if(args==null || args.Length==0) return false;
            if(args[0]==Restart) {
                SkipStartupCheck=true; // No re-download loop if the new version fails and the old one is restored.
                try {
                    Require(args.Length==4 && Regex.IsMatch(args[1],@"\A[0-9a-f]{32}\z") && Same(Path.GetFileName(Self),Exe));
                    string stage=Path.Combine(Path.GetDirectoryName(Self),StagePrefix+args[1]);
                    Plain(stage);
                    var p=BoundParent(args[2],args[3],Path.Combine(stage,Helper));
                    readyOnRestart=EventName(args[1])+".online";
                    Task.Run(()=>{using(p) if(p.WaitForExit(30000)) CleanStage(stage,false);});
                } catch { }
                return false;
            }
            if(args[0]!=Apply) return false;
            try { ApplyUpdate(args); }
            catch { exitCode=1; }
            return true;
        }
        private static void ApplyUpdate(string[] args)
        {
            Require(args.Length==5 && Regex.IsMatch(args[4],@"\A[0-9a-f]{64}\z"));
            string stage=Path.GetDirectoryName(Self), id=StageId(stage), dir=Path.GetDirectoryName(stage), target=Path.Combine(dir,Exe);
            var version=Tag("v"+args[3]); string next=Path.Combine(stage,Exe), backup=Path.Combine(stage,"previous.bak");
            Require(Same(Path.GetFileName(Self),Helper) && version!=null && version>Current && !File.Exists(backup));
            Plain(Self); Plain(next); AssertLocation(target);
            using(var parent=BoundParent(args[1],args[2],target)) {
                VerifyExe(target,Current); VerifyExe(next,version);
                Require(FileHash(Self)==FileHash(target) && FileHash(next)==args[4]);
                bool fresh;
                using(var ack=new EventWaitHandle(false,EventResetMode.ManualReset,EventName(id)+".accepted",out fresh))
                using(var ready=EventWaitHandle.OpenExisting(EventName(id))) {
                    Require(fresh); ready.Set(); Require(ack.WaitOne(8000));
                }
                Require(parent.WaitForExit(20000));
            }
            Plain(target); Plain(next); Require(!File.Exists(backup) && FileHash(Self)==FileHash(target) && FileHash(next)==args[4]);
            string restart;
            using(var p=Process.GetCurrentProcess()) restart=Restart+" "+id+" "+Num(p.Id)+" "+Num(p.StartTime.ToUniversalTime().Ticks);
            try {
                bool proven=false, fresh;
                using(var online=new EventWaitHandle(false,EventResetMode.ManualReset,EventName(id)+".online",out fresh)) {
                    Require(fresh);
                    ReplaceAndStart(next,target,backup,()=> {
                    Plain(target); Require(FileHash(target)==args[4]); VerifyExe(target,version);
                    using(var app=StartExact(target,restart,dir)) {
                        if(app==null) return false;
                        var limit=Stopwatch.StartNew();
                        while(limit.ElapsedMilliseconds<15000) {
                            if(app.HasExited) return false;
                            if(online.WaitOne(100)) { proven=!app.HasExited; return proven; }
                        }
                        // Live but unconfirmed: never kill a user's running process. Keep previous.bak.
                        return !app.HasExited;
                    }
                }); }
                if(proven) try { Plain(backup); File.Delete(backup); } catch { }
            } catch {
                // Restart only a positively identified old binary. Retain the backup on any rollback error.
                if (File.Exists(target) && FileHash(target)==FileHash(Self))
                    using(var old=StartExact(target,restart,dir)) { if(old!=null) old.WaitForExit(1000); }
                throw;
            }
        }
        internal static void ReplaceAndStart(string next,string target,string backup,Func<bool> start)
        {
            Require(!File.Exists(backup));
            File.Replace(next,target,backup);
            try { Require(start()); }
            catch { File.Replace(backup,target,null); throw; }
        }
    }
}
