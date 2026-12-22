using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace CommandRing
{
    [DataContract]
    internal sealed class Slot
    {
        [DataMember] public string Label;
        [DataMember] public string Kind;
        [DataMember] public string Value;
        [DataMember(EmitDefaultValue=false)] public string TargetName;

        internal Slot() { }
        internal Slot(string label, string kind, string value)
        { Label = label; Kind = kind; Value = value; }
    }

    [DataContract]
    internal sealed class AppProfile
    {
        [DataMember] public string Program;
        [DataMember] public int Count;
        [DataMember] public Slot[] Slots;

        internal AppProfile Copy() => new AppProfile { Program=Program, Count=Count,
            Slots=Slots.Select(s=>new Slot(s.Label,s.Kind,s.Value){TargetName=s.TargetName}).ToArray() };
    }

    [DataContract]
    internal sealed class RingConfig
    {
        internal const int MinActiveSlots = 3, DefaultActiveSlots = 8, MaxActiveSlots = 12;
        internal const int MaxExcludedPrograms = 64;
        internal const int MaxProfiles = 16;

        [DataMember(Name="ActiveCount",EmitDefaultValue=false)] int? activeCount;
        [DataMember] public int Version = 1;
        [DataMember] public string Hotkey = "Ctrl+Alt+Space";
        [DataMember(EmitDefaultValue=false)] public bool HoldToOpen;
        // Absent in older configurations: check once at launch, never install without consent.
        [DataMember(EmitDefaultValue=false)] public bool DisableUpdateCheck;
        [DataMember(EmitDefaultValue=false)] public bool AutoUpdate;
        [DataMember(EmitDefaultValue=false)] public string GestureHotkey;
        [DataMember(EmitDefaultValue=false)] public string Theme = SettingsTheme.Graphite;
        [DataMember] public Slot[] Slots;
        [DataMember(EmitDefaultValue=false)] public string[] ExcludedPrograms = Array.Empty<string>();

        [DataMember(EmitDefaultValue=false)] public AppProfile[] Profiles;
        [DataMember(EmitDefaultValue=false)] public RingAppearance Appearance;
        internal RingAppearance EffectiveAppearance=>Appearance?.Copy()??RingAppearance.Defaults();

        internal Slot[] SlotsFor(string program)
        {
            var profile=Profiles?.FirstOrDefault(p=>string.Equals(p.Program,program,StringComparison.OrdinalIgnoreCase));
            return profile==null?ActiveSlots:profile.Slots.Take(profile.Count).ToArray();
        }

        internal int ActiveCount { get => activeCount ?? DefaultActiveSlots; set => activeCount = value; }

        internal Slot[] ActiveSlots
        {
            get
            {
                var active = new Slot[ActiveCount];
                Array.Copy(Slots, active, active.Length);
                return active;
            }
        }

        internal static bool IsActiveCount(int count) => count >= MinActiveSlots && count <= MaxActiveSlots;

        internal static Slot[] ExtendLegacySlots(Slot[] slots)
        {
            // Eight-slot versions had no count and no place to store the four extra commands.
            var result = new Slot[MaxActiveSlots];
            Array.Copy(slots, result, DefaultActiveSlots);
            for (int i = DefaultActiveSlots; i < MaxActiveSlots; i++)
                result[i] = new Slot("Сектор " + (i + 1), "off", "");
            return result;
        }

        internal static RingConfig Defaults()
        {
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            return new RingConfig
            {
                Slots = ExtendLegacySlots(new[]
                {
                    new Slot("Копировать", "key", "Ctrl+C"),
                    new Slot("Вставить", "key", "Ctrl+V"),
                    new Slot("Проводник", "app", Path.Combine(windows, "explorer.exe")),
                    new Slot("Блокнот", "app", Path.Combine(windows, "System32", "notepad.exe")),
                    new Slot("Калькулятор", "app", Path.Combine(windows, "System32", "calc.exe")),
                    new Slot("Найти", "key", "Ctrl+F"),
                    new Slot("Выделить всё", "key", "Ctrl+A"),
                    new Slot("Отменить", "key", "Ctrl+Z"),
                }),
            };
        }
    }

    internal static class Rules
    {
        internal static readonly Dictionary<string, int> Keys = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["Ctrl+C"] = 'C', ["Ctrl+V"] = 'V', ["Ctrl+F"] = 'F',
            ["Ctrl+A"] = 'A', ["Ctrl+Z"] = 'Z', ["Ctrl+Y"] = 'Y',
        };
        internal static readonly string[] Hotkeys = { "Ctrl+Alt+Space", "Ctrl+Shift+Space", "Ctrl+Alt+F9", "Ctrl+Shift+F10", "Alt+Shift+F9" };

        internal static bool GetHotkey(string text, out uint modifiers, out uint key)
        {
            modifiers=0; key=0;
            if(!Trigger.Parse(text,out var binding) || binding.IsMouse) return false;
            modifiers=binding.Mods; key=binding.Key; return true;
        }

        internal static bool Url(string text, out string canonical)
        {
            canonical = null;
            if (string.IsNullOrEmpty(text) || text.Length > 3000 ||
                text.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)) ||
                text.IndexOf('\\') >= 0 || !text.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                !Uri.TryCreate(text, UriKind.Absolute, out var u) || u.Scheme != "https" ||
                u.UserInfo.Length != 0 || string.IsNullOrEmpty(u.Host) ||
                (u.HostNameType != UriHostNameType.Dns && u.HostNameType != UriHostNameType.IPv4 &&
                    u.HostNameType != UriHostNameType.IPv6))
                return false;
            int end = text.IndexOfAny(new[] {'/', '?', '#'}, 8);
            var authority = end < 0 ? text.Substring(8) : text.Substring(8, end-8);
            if (authority.IndexOf('@') >= 0 || authority.IndexOf('%') >= 0) return false;
            canonical = u.AbsoluteUri;
            return true;
        }

        internal static bool AppPath(string text, bool requireFile, out string canonical)
        {
            canonical = null;
            if (string.IsNullOrWhiteSpace(text) || text.Length < 7 || text.Length > 1000 ||
                text.Any(char.IsControl) || text[1] != ':' || (text[2] != '\\' && text[2] != '/') ||
                char.ToUpperInvariant(text[0]) < 'A' || char.ToUpperInvariant(text[0]) > 'Z' ||
                text.IndexOf(':', 2) != -1 || text.IndexOfAny(new[] {'"', '*', '?', '<', '>', '|'}) >= 0)
                return false;
            try
            {
                var full = Path.GetFullPath(text);
                if (!string.Equals(Path.GetExtension(full), ".exe", StringComparison.OrdinalIgnoreCase)) return false;
                // A stored path is not a launch. At login a fixed/removable drive can still be offline.
                if (requireFile)
                {
                    var type = new DriveInfo(Path.GetPathRoot(full)).DriveType;
                    if (type != DriveType.Fixed && type != DriveType.Removable && type != DriveType.CDRom) return false;
                    if (!File.Exists(full)) return false;
                    // Do not follow an executable or a directory redirect to another location.
                    if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) return false;
                    for (var dir = Directory.GetParent(full); dir != null; dir = dir.Parent)
                        if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) return false;
                }
                canonical = full;
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is ArgumentException ||
                ex is UnauthorizedAccessException || ex is NotSupportedException || ex is System.Security.SecurityException)
            { return false; }
        }

        static readonly char[] InvalidExecutableNameChars=Path.GetInvalidFileNameChars()
            .Concat(new[]{'\\','/',':','"','<','>','|','*','?'}).Distinct().ToArray();

        internal static bool ExecutableName(string text,out string name)
        {
            name=null;
            string candidate=text?.Trim();
            if(string.IsNullOrEmpty(candidate) || candidate.Length<=4 || candidate.Length>255 ||
                !candidate.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) ||
                candidate.IndexOfAny(InvalidExecutableNameChars)>=0 || candidate.Any(char.IsControl))return false;
            name=candidate;
            return true;
        }

        internal static string[] NormalizeExcludedPrograms(IEnumerable<string> programs)
        {
            if(programs==null)return Array.Empty<string>();
            var result=new List<string>();
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(string program in programs)
            {
                if(ExecutableName(program,out var name) && seen.Add(name))result.Add(name);
                if(result.Count==RingConfig.MaxExcludedPrograms)break;
            }
            return result.ToArray();
        }

        internal static bool Validate(RingConfig input, bool requireFiles, out string error, RingConfig previous = null)
        {
            error = null;
            if (input == null || input.Version != 1 || input.Slots?.Length != RingConfig.MaxActiveSlots)
            { error = "Некорректные настройки кольца."; return false; }
            if (!RingConfig.IsActiveCount(input.ActiveCount))
            { error = "Количество секторов должно быть от 3 до 12."; return false; }
            if(input.Appearance!=null && !input.Appearance.IsValid)
            {error="Некорректные параметры внешнего вида.";return false;}
            if (!SettingsTheme.IsKnown(input.Theme))
            { error = "Неизвестная тема оформления."; return false; }
            if (!Trigger.Parse(input.Hotkey,out var trigger))
            { error = "Неподдерживаемое сочетание. Примеры: Ctrl+Shift+K, Alt+F9, Mouse4, Shift+Middle. Некоторые стандартные сочетания защищены."; return false; }
            if(!string.IsNullOrEmpty(input.GestureHotkey))
            {
                if(!Trigger.Parse(input.GestureHotkey,out var hold) || !hold.IsMouse)
                {error="Для жеста выберите боковую кнопку мыши или нажатие колёсика.";return false;}
                if(trigger.IsMouse && trigger.Mouse==hold.Mouse && trigger.Mods==hold.Mods)
                {error="Обычный вызов и жест удержания должны использовать разные кнопки или сочетания.";return false;}
            }
            var profiles=input.Profiles??Array.Empty<AppProfile>();
            if(profiles.Length>RingConfig.MaxProfiles || profiles.Any(p=>p==null ||
                !ExecutableName(p.Program,out var normalized) || normalized!=p.Program || !ExclusionCatalog.IsProfileProgram(normalized) ||
                !RingConfig.IsActiveCount(p.Count) || p.Slots?.Length!=RingConfig.MaxActiveSlots) ||
                profiles.Select(p=>p.Program).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=profiles.Length)
            {error="Некорректные профили приложений.";return false;}
            var previousSlots=previous==null?Enumerable.Empty<Slot>():
                previous.Slots.Concat((previous.Profiles??Array.Empty<AppProfile>()).SelectMany(p=>p.Slots));
            if(!ValidateSlots(input.Slots,input.ActiveCount,trigger,requireFiles,previousSlots,out error))return false;
            foreach(var p in profiles)
                if(!ValidateSlots(p.Slots,p.Count,trigger,requireFiles,previousSlots,out error))
                {error=p.Program+": "+error;return false;}
            return true;
        }

        static bool ValidateSlots(Slot[] slots,int count,Trigger trigger,bool requireFiles,IEnumerable<Slot> previousSlots,out string error)
        {
            error=null;
            for (int i = 0; i < slots.Length; i++)
            {
                var s = slots[i];
                bool registeredApp = s?.Kind == InstalledApps.Kind && InstalledApps.IsId(s.Value) && InstalledApps.IsName(s.TargetName);
                if(s?.Kind==InstalledApps.Kind && !registeredApp)
                {
                    error="Сектор "+(i+1)+": выберите приложение из меню «Пуск».";
                    return false;
                }
                ActionShortcut action = default;
                bool keyValid = s?.Kind == "key" && ActionShortcut.Parse(s.Value, out action);
                if (keyValid && action.Conflicts(trigger))
                {
                    string location = i >= count ? "Скрытый сектор " : "Сектор ";
                    error = location + (i + 1) + ": эта комбинация уже открывает кольцо.";
                    return false;
                }
                // Keep an already-saved command when its drive is temporarily absent.
                bool unchangedApp = s?.Kind == "app" && previousSlots.Any(old =>
                    old?.Kind == "app" && string.Equals(old.Value, s.Value, StringComparison.OrdinalIgnoreCase));
                if (s != null && !string.IsNullOrWhiteSpace(s.Label) && s.Label.Length <= 18 &&
                    !s.Label.Any(char.IsControl) && (keyValid || registeredApp ||
                    (s.Kind == "app" && AppPath(s.Value, requireFiles && !unchangedApp && i < count, out _)) ||
                    (s.Kind == "url" && Url(s.Value, out _)) ||
                    (s.Kind == "off" && string.IsNullOrEmpty(s.Value))))
                    continue;
                error = "Проверьте название и действие в секторе " + (i + 1) + ".";
                return false;
            }
            return true;
        }
    }

    internal enum StorageLoad { Primary, Backup, IndependentBackup, Empty, Unreadable }
    internal sealed class RingStore
    {
        const int MaxSettingsBytes = 256 * 1024;
        enum ReadState { Missing, Valid, Invalid, Busy }
        readonly string file, backup, lockFile, recovery;
        readonly bool wantRecovery;
        readonly DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(RingConfig));
        internal StorageLoad LastLoad { get; private set; }
        ReadState? lastPrimary;

        internal static RingStore ForCurrentUser()
        {
            string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolderOption.DoNotVerify);
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile,
                Environment.SpecialFolderOption.DoNotVerify);
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData,
                Environment.SpecialFolderOption.DoNotVerify);
            string external = UserRecoveryDirectory(profile, roaming);
            if (external!=null && AbsolutePath(root))
            {
                string localProduct=Path.Combine(Path.GetFullPath(root),"CommandRing")+Path.DirectorySeparatorChar;
                if(external.StartsWith(localProduct,StringComparison.OrdinalIgnoreCase)) external=null;
            }
            return new RingStore(AbsolutePath(root) && !IsVolumeRoot(root) ? Path.Combine(root,"CommandRing") : null, external, true);
        }

        static bool AbsolutePath(string path)
        {
            return !string.IsNullOrWhiteSpace(path) && Path.IsPathRooted(path) && Path.GetPathRoot(path).Length >= 3;
        }

        static bool IsVolumeRoot(string path) => string.Equals(
            Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar),
            Path.GetPathRoot(path).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);

        internal static string UserRecoveryDirectory(string profile, string roaming)
        {
            // Do not guess USERPROFILE, search for other users, or use a redirected network or volume root.
            if (!AbsolutePath(profile) || !AbsolutePath(roaming) || profile.StartsWith(@"\\") || roaming.StartsWith(@"\\")
                || IsVolumeRoot(profile) || IsVolumeRoot(roaming)) return null;
            string home = Path.GetFullPath(profile).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string appData = Path.GetFullPath(roaming);
            if (!appData.StartsWith(home, StringComparison.OrdinalIgnoreCase)) return null;
            return Path.Combine(appData, "CommandRing", "Recovery");
        }

        internal RingStore(string directory) : this(directory,null,false) { }

        internal RingStore(string directory,string recoveryDirectory,bool wantRecovery=true)
        {
            this.wantRecovery=wantRecovery;
            if(AbsolutePath(recoveryDirectory) && !IsVolumeRoot(recoveryDirectory))
                recovery = Path.Combine(Path.GetFullPath(recoveryDirectory),"settings.json");
            // No fallback to a shortcut's Start in directory, Windows' current folder, or another user.
            if (!AbsolutePath(directory)) return;
            file = Path.Combine(Path.GetFullPath(directory), "settings.json");
            backup = file + ".bak";
            lockFile = file + ".lock";
        }

        ReadState Read(string path, out RingConfig result)
        {
            result = null;
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                    {
                        if (stream.Length == 0 || stream.Length > MaxSettingsBytes) return ReadState.Invalid;
                        var c = serializer.ReadObject(stream) as RingConfig;
                        if (c != null)
                        {
                            c.Theme = SettingsTheme.Normalize(c.Theme);
                            c.ExcludedPrograms=Rules.NormalizeExcludedPrograms(c.ExcludedPrograms);
                            if (c.Slots?.Length == RingConfig.DefaultActiveSlots && c.ActiveCount <= RingConfig.DefaultActiveSlots)
                                c.Slots = RingConfig.ExtendLegacySlots(c.Slots);
                        }
                        if (!Rules.Validate(c, false, out _)) return ReadState.Invalid;
                        result = c;
                        return ReadState.Valid;
                    }
                }
                catch (FileNotFoundException) { return ReadState.Missing; }
                catch (DirectoryNotFoundException) { return ReadState.Missing; }
                catch (IOException e)
                {
                    int winError = e.HResult & 0xFFFF;
                    if ((winError == 32 || winError == 33) && attempt < 4)
                        System.Threading.Thread.Sleep(35);
                    else
                        return ReadState.Busy;
                }
                catch (UnauthorizedAccessException) { return ReadState.Busy; }
                catch (System.Security.SecurityException) { return ReadState.Busy; }
                catch (Exception e) when (e is SerializationException || e is System.Xml.XmlException ||
                    e is ArgumentException || e is FormatException || e is OverflowException)
                { return ReadState.Invalid; }
            }
        }

        internal RingConfig Load(out bool recovered)
        {
            LastLoad = StorageLoad.Unreadable;
            recovered = true;
            RingConfig c = null;
            var primaryState = file == null ? ReadState.Busy : Read(file, out c);
            lastPrimary = primaryState;
            if (primaryState == ReadState.Valid)
            {
                recovered = false; LastLoad = StorageLoad.Primary;
                return c;
            }

            if (primaryState==ReadState.Busy) return RingConfig.Defaults();
            var backupState = backup == null ? ReadState.Busy : Read(backup, out c);
            if (backupState == ReadState.Valid)
            { LastLoad = StorageLoad.Backup; return c; }

            if (backupState==ReadState.Busy) return RingConfig.Defaults();
            ReadState external = ReadState.Missing, previous = ReadState.Missing;
            if (recovery != null)
            {
                external=Read(recovery,out c);
                if (external==ReadState.Busy) return RingConfig.Defaults();
                if (external!=ReadState.Valid) previous=Read(recovery+".previous",out c);
                if (external==ReadState.Valid || previous==ReadState.Valid)
                { LastLoad=StorageLoad.IndependentBackup; return c; }
            }
            if (primaryState == ReadState.Missing && backupState == ReadState.Missing &&
                external==ReadState.Missing && previous==ReadState.Missing)
            { recovered = false; LastLoad = StorageLoad.Empty; }
            return RingConfig.Defaults();
        }

        // Deliberate one-time migration: only a valid local primary, no guessed path,
        // never replace an existing external generation. Normal startup is read-only.
        internal bool ProtectExisting()
        {
            if(file==null || recovery==null || Read(file,out var c)!=ReadState.Valid) return false;
            if(Read(recovery,out _)!=ReadState.Missing || Read(recovery+".previous",out _)!=ReadState.Missing) return false;
            return WriteRecovery(c,true);
        }

        bool WriteRecovery(RingConfig config, bool seedOnly)
        {
            if (recovery==null) return !wantRecovery;
            string stage = recovery + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(recovery));
                Stage(stage, config);
                // Move is no-overwrite; a concurrently seeded file always wins.
                if (seedOnly) File.Move(stage, recovery);
                else
                {
                    ReadState old=Read(recovery,out _);
                    if (old==ReadState.Busy) return false;
                    if (old==ReadState.Missing) File.Move(stage,recovery);
                    else File.Replace(stage,recovery,old==ReadState.Valid ? recovery+".previous" : null);
                }
                return true;
            }
            catch(Exception e) when (e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException)
            { return false; }
            finally { Cleanup(stage); }
        }

        // true only if the primary and both configured backups were published.
        // If a second promotion fails, the primary is already saved and remains valid.
        internal bool Save(RingConfig config)
        {
            if (file == null) throw new IOException("Windows не указала папку профиля.");
            if (!Rules.Validate(config, false, out var error)) throw new InvalidDataException(error);
            config.ExcludedPrograms=Rules.NormalizeExcludedPrograms(config.ExcludedPrograms);
            if (LastLoad==StorageLoad.Unreadable && lastPrimary.HasValue)
                throw new IOException("Хранилище недоступно. Временная раскладка не будет сохранена.");
            Directory.CreateDirectory(Path.GetDirectoryName(file));

            // Only one writer at a time even across sessions. Readers see either complete file.
            using (new FileStream(lockFile, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
            {
                var old = Read(file, out _);
                if (LastLoad==StorageLoad.Empty && recovery!=null &&
                    (Read(recovery,out _)==ReadState.Valid || Read(recovery+".previous",out _)==ReadState.Valid))
                    throw new IOException("Появилась сохранённая раскладка. Перезапустите приложение.");
                if (old == ReadState.Busy || (old == ReadState.Valid && lastPrimary.HasValue && lastPrimary.Value != ReadState.Valid))
                    throw new IOException("Настройки изменились или заняты. Перезапустите приложение перед сохранением.");

                string suffix = "." + Guid.NewGuid().ToString("N") + ".tmp";
                string stage = file + suffix, stageBackup = backup + suffix;
                try
                {
                    Stage(stage, config);
                    Stage(stageBackup, config);

                    if (old == ReadState.Missing)
                        File.Move(stage, file);
                    else if (old == ReadState.Invalid)
                        File.Replace(stage, file, file + ".corrupt-" + Guid.NewGuid().ToString("N"));
                    else
                        File.Replace(stage, file, backup);

                    LastLoad = StorageLoad.Primary;
                    lastPrimary = ReadState.Valid;
                    bool externalSaved = WriteRecovery(config,false);
                    try
                    {
                        if (File.Exists(backup)) File.Replace(stageBackup, backup, null);
                        else File.Move(stageBackup, backup);
                        return externalSaved;
                    }
                    catch (IOException) { return false; }
                    catch (UnauthorizedAccessException) { return false; }
                }
                finally
                {
                    Cleanup(stage);
                    Cleanup(stageBackup);
                }
            }
        }

        void Stage(string path, RingConfig config)
        {
            using (var s = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                serializer.WriteObject(s, config);
                if (s.Length > MaxSettingsBytes) throw new InvalidDataException("Настройки кольца слишком велики.");
                s.Flush(true);
            }
        }

        static void Cleanup(string path)
        {
            try { File.Delete(path); } catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
        }
    }
}
