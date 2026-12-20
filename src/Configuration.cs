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
    internal sealed class RingConfig
    {
        internal const int MinActiveSlots = 3, DefaultActiveSlots = 8, MaxActiveSlots = 12;

        [DataMember(Name="ActiveCount",EmitDefaultValue=false)] int? activeCount;
        [DataMember] public int Version = 1;
        [DataMember] public string Hotkey = "Ctrl+Alt+Space";
        [DataMember(EmitDefaultValue=false)] public string GestureHotkey;
        [DataMember(EmitDefaultValue=false)] public string Theme = SettingsTheme.Graphite;
        [DataMember] public Slot[] Slots;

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
                var type = new DriveInfo(Path.GetPathRoot(full)).DriveType;
                if (type != DriveType.Fixed && type != DriveType.Removable && type != DriveType.CDRom) return false;
                if (requireFile)
                {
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

        internal static bool Validate(RingConfig input, bool requireFiles, out string error)
        {
            error = null;
            if (input == null || input.Version != 1 || input.Slots?.Length != RingConfig.MaxActiveSlots)
            { error = "Некорректные настройки кольца."; return false; }
            if (!RingConfig.IsActiveCount(input.ActiveCount))
            { error = "Количество секторов должно быть от 3 до 12."; return false; }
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
            for (int i = 0; i < input.Slots.Length; i++)
            {
                var s = input.Slots[i];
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
                    string location = i >= input.ActiveCount ? "Скрытый сектор " : "Сектор ";
                    error = location + (i + 1) + ": эта комбинация уже открывает кольцо.";
                    return false;
                }
                // Validate every stored command; a dormant app need not exist until its sector is activated.
                if (s != null && !string.IsNullOrWhiteSpace(s.Label) && s.Label.Length <= 18 &&
                    !s.Label.Any(char.IsControl) && (keyValid || registeredApp ||
                    (s.Kind == "app" && AppPath(s.Value, requireFiles && i < input.ActiveCount, out _)) ||
                    (s.Kind == "url" && Url(s.Value, out _)) ||
                    (s.Kind == "off" && string.IsNullOrEmpty(s.Value))))
                    continue;
                error = "Проверьте название и действие в секторе " + (i + 1) + ".";
                return false;
            }
            return true;
        }
    }

    internal sealed class RingStore
    {
        const int MaxSettingsBytes = 256 * 1024;
        readonly string file;
        readonly DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(RingConfig));
        internal RingStore(string directory) { file = Path.Combine(directory, "settings.json"); }

        internal RingConfig Load(out bool recovered)
        {
            recovered = false;
            try
            {
                if (!File.Exists(file)) return RingConfig.Defaults();
                using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (stream.Length > MaxSettingsBytes) throw new InvalidDataException();
                    var c = serializer.ReadObject(stream) as RingConfig;
                    if (c != null)
                    {
                        // A missing theme or the old eight-slot format doesn't discard existing commands.
                        c.Theme = SettingsTheme.Normalize(c.Theme);
                        if (c.Slots?.Length == RingConfig.DefaultActiveSlots && c.ActiveCount <= RingConfig.DefaultActiveSlots)
                            c.Slots = RingConfig.ExtendLegacySlots(c.Slots);
                    }
                    if (!Rules.Validate(c, false, out _)) throw new InvalidDataException();
                    return c;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is SerializationException ||
                 ex is UnauthorizedAccessException || ex is ArgumentException || ex is FormatException)
            { recovered = true; return RingConfig.Defaults(); }
        }

        internal void Save(RingConfig config)
        {
            if (!Rules.Validate(config, true, out var error)) throw new InvalidDataException(error);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var s = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    serializer.WriteObject(s, config);
                    if (s.Length > MaxSettingsBytes) throw new InvalidDataException("Настройки кольца слишком велики.");
                    s.Flush(true);
                }
                if (File.Exists(file))
                    File.Replace(temp, file, null);
                else
                    File.Move(temp, file);
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}