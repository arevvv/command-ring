using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Кольцо команд")]
[assembly: System.Reflection.AssemblyProduct("Кольцо команд")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace CommandRing
{
    internal static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            if(UpdateService.TryHandleHelper(args,out int helperExit))
            {Environment.ExitCode=helperExit;return;}
            AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges", false);
#if VALIDATE
            if(args.Length==2 && args[0]=="--qa-update")
            {Environment.ExitCode=UpdateValidation.Run(args[1]);return;}
            if(args.Length==2 && args[0]=="--qa-update-settings")
            {Environment.ExitCode=UpdateSettingsValidation.Run(args[1]);return;}
            if (args.Length == 2 && args[0] == "--qa-hold-mode-settings")
            {
                Environment.ExitCode = HoldModeSettingsValidation.Run(args[1]);
                return;
            }
            if (args.Length == 2 && args[0] == "--qa-hold-storage")
            {
                Environment.ExitCode = HoldModeStorageValidation.Run(args[1]);
                return;
            }
            if (args.Length == 2 && args[0] == "--qa-appearance-render")
            {
                Environment.ExitCode = AppearanceRenderValidation.Run(args[1]);
                return;
            }
            if (args.Length == 2 && args[0] == "--qa-appearance-settings")
            {
                Environment.ExitCode = AppearanceSettingsValidation.Run(args[1]);
                return;
            }
            if (args.Length == 2 && args[0] == "--qa-appearance-storage")
            {
                Environment.ExitCode = AppearanceStorageValidation.Run(args[1]);
                return;
            }
            if (args.Length == 2 && args[0] == "--qa-motion")
            {
                Environment.ExitCode = MotionValidation.Run(args[1]);
                return;
            }
            if (args.Length == 2 && args[0] == "--qa-hold-mode")
            {
                Environment.ExitCode=HoldModeValidation.Run(args[1]);
                return;
            }
            if (args.Length == 2 && args[0] == "--qa-profiles")
            {
                Environment.ExitCode=ProfileValidation.Run(args[1]);
                return;
            }
            if (args.Length == 2 && args[0] == "--qa-storage")
            {
                Environment.ExitCode = StorageValidation.Run(args[1]);
                return;
            }
            if (args.Length == 2 && args[0] == "--qa-storage-read")
            {
                Environment.ExitCode = StorageValidation.Probe(args[1]);
                return;
            }
            if (args.Length == 2 && args[0] == "--qa-exclusions-routing")
            {
                Environment.ExitCode = ForegroundExclusionValidation.Run(args[1]);
                return;
            }
            if (args.Length == 2 && args[0] == "--qa-gesture")
            {
                GestureValidation.Run(args[1]);
                return;
            }
            if (args.Length == 2 && args[0] == "--qa-settings")
            {
                SettingsValidation.Run(args[1]);
                return;
            }
            if (args.Length == 2 && args[0] == "--qa")
            {
                Validation.Run(args[1]);
                return;
            }
#endif
            if(args.Length==1 && args[0]=="--protect-current-settings")
            {
                Environment.ExitCode=RingStore.ForCurrentUser().ProtectExisting()?0:3;
                return;
            }
            using (var identity = WindowsIdentity.GetCurrent())
            using (var mutex = new Mutex(true, @"Local\CommandRing." + identity.User.Value, out bool first))
            {
                if (!first)
                {
                    MessageBox.Show("Кольцо уже запущено. Его значок находится возле часов.", "Кольцо команд",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                using (var controller = new TrayController(app))
                {
                    controller.Start();
                    UpdateService.MarkReady();
                    app.Run();
                }
            }
        }
    }

    internal sealed class TrayController : IDisposable
    {
        readonly Application app;
        readonly RingStore store;
        HwndSource sink;
        Forms.NotifyIcon tray;
        Forms.ContextMenuStrip trayMenu;
        Icon glyph;
        RingConfig config;
        RingWindow ring;
        SettingsWindow settings;
        int registeredId, nextRegistration;
        MouseInput mouse;
        KeyboardHold keyboardHold;
        ForegroundExclusions exclusions;
        Trigger trigger,gestureTrigger;
        bool busy, disposed, inputSuspended;
        Forms.ToolStripMenuItem checkUpdates,releasePage;
        System.Windows.Threading.DispatcherTimer startupCheck,pendingCheck;
        UpdateRelease latest,balloonRelease;
        PreparedUpdate staged;
        bool checking,stagedManually,backupHealthy=true;
        int consentEpoch;
        internal static bool CanAutoInstall(RingConfig current,StorageLoad storage,bool goodBackup,bool stopping)=>
            !stopping && current!=null && current.AutoUpdate && goodBackup && storage==StorageLoad.Primary;
        bool MayAutoInstall=>CanAutoInstall(config,store.LastLoad,backupHealthy,disposed);
        bool TriggerActive => trigger.IsMouse ? mouse != null && mouse.Active : registeredId != 0 || inputSuspended;

        internal TrayController(Application app)
        {
            this.app=app;
            store=RingStore.ForCurrentUser();
        }

        internal void Start()
        {
            config=store.Load(out _);
            sink=CreateSink();
            sink.AddHook(Messages);
            exclusions=new ForegroundExclusions(app.Dispatcher,RefreshForeground);
            mouse=new MouseInput(app.Dispatcher,Toggle,BeginHeldGesture,EndHeldGesture,BlocksForeground);
            keyboardHold=new KeyboardHold(app.Dispatcher,Native.KeyboardBindingDown,
                ()=>ring!=null && ring.GestureToken<0 && ring.IsActive && Native.GetForegroundWindow()==ring.Handle &&
                    !disposed && !busy && settings==null && !Native.EscapeDown() && !BlocksForeground(),
                Native.ReleasePointer,EndHeldGesture);
            if(Trigger.Parse(config.Hotkey,out trigger))
            {
                config.Hotkey=trigger.Display;
            }
            if(Trigger.Parse(config.GestureHotkey,out gestureTrigger) && gestureTrigger.IsMouse)
                config.GestureHotkey=gestureTrigger.Display;
            if((trigger.IsMouse || gestureTrigger.IsMouse) && mouse.Ensure())mouse.Configure(trigger,gestureTrigger,config.HoldToOpen);
            glyph=CreateGlyph();
            trayMenu=new Forms.ContextMenuStrip();
            trayMenu.Items.Add("Открыть кольцо",null,(_,__)=>Toggle(false));
            trayMenu.Items.Add("Настройки…",null,(_,__)=>ShowSettings());
            trayMenu.Items.Add(new Forms.ToolStripSeparator());
            checkUpdates=new Forms.ToolStripMenuItem("Проверить обновления",null,(_,__)=>CheckForUpdate(true));
            releasePage=new Forms.ToolStripMenuItem("Страница обновления",null,(_,__)=>OpenRelease(latest)){Visible=false};
            trayMenu.Items.Add(checkUpdates);trayMenu.Items.Add(releasePage);trayMenu.Items.Add(new Forms.ToolStripSeparator());
            trayMenu.Items.Add("Выход",null,(_,__)=>mouse.BeforeExit(app.Shutdown));
            tray=new Forms.NotifyIcon {Visible=true,Icon=glyph,ContextMenuStrip=trayMenu};
            tray.DoubleClick+=(_,__)=>Toggle(false);
            tray.BalloonTipClicked+=(_,__)=>{if(balloonRelease!=null && balloonRelease==latest)OpenRelease(latest);};
            if(!UpdateService.SkipStartupCheck && !config.DisableUpdateCheck)
            {
                startupCheck=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromSeconds(5)};
                startupCheck.Tick+=(_,__)=>{startupCheck.Stop();if(!disposed&&!config.DisableUpdateCheck)CheckForUpdate(false);};
                startupCheck.Start();
            }
            exclusions.Monitor(config.ExcludedPrograms?.Length>0);
            RefreshForeground();
            if(!TriggerActive)
                Tell("Не удалось подключить сочетание. Откройте настройки через значок возле часов.");
            else if(gestureTrigger.IsMouse && !mouse.Active)
                Tell("Не удалось подключить жест удержания. Обычный вызов доступен.");
            if(store.LastLoad==StorageLoad.IndependentBackup)
                Tell("Раскладка восстановлена из отдельной копии профиля.");
            else if(store.LastLoad==StorageLoad.Backup)
                Tell("Настройки открыты из резервной копии. Исходный файл не изменён.");
            else if(store.LastLoad==StorageLoad.Unreadable)
                Tell("Настройки пока не читаются. Перезапустите кольцо, когда файл станет доступен. Данные не изменены.");
        }

        internal static HwndSource CreateSink() =>
            new HwndSource(new HwndSourceParameters("CommandRingHotkey")
            { ParentWindow = new IntPtr(-3), WindowStyle=0, Width=0, Height=0 });

        void Tooltip()
        {
            if(tray!=null)tray.Text=inputSuspended ? "Кольцо команд · пауза в активной программе" :
                !TriggerActive ? "Кольцо команд · вызов недоступен" : "Кольцо команд · " + config.Hotkey;
        }

        bool BlocksForeground()=>exclusions?.IsExcluded(config.ExcludedPrograms)==true;
        bool BlocksTarget(Native.Foreground target)=>target.Handle!=IntPtr.Zero &&
            exclusions?.IsExcluded(config.ExcludedPrograms,target.Handle)==true;

        int NewRegistration()=>nextRegistration=nextRegistration>=0xBFFF?1:nextRegistration+1;

        void RefreshForeground()
        {
            if(disposed || config==null || sink==null)return;
            bool blocked=BlocksForeground();
            if(blocked)
            {
                if(!inputSuspended)
                {
                    inputSuspended=true;
                    mouse?.SuspendActivation();
                    ring?.Dismiss();
                }
                if(registeredId!=0)
                {
                    Native.UnregisterHotKey(sink.Handle,registeredId);
                    registeredId=0;
                }
            }
            else
            {
                inputSuspended=false;
                if(!trigger.IsMouse && trigger.Key!=0 && registeredId==0)
                {
                    int id=NewRegistration();
                    if(Native.TryRegister(sink.Handle,id,trigger.Display))registeredId=id;
                }
            }
            Tooltip();
        }

        IntPtr Messages(IntPtr hwnd,int message,IntPtr wp,IntPtr lp,ref bool handled)
        {
            if(message==Native.HotkeyMessage && wp.ToInt64()==registeredId && registeredId!=0)
            {
                handled=true;
                // Foreground notifications are asynchronous; do not open even during a focus transition.
                if(BlocksForeground()) { RefreshForeground(); return IntPtr.Zero; }
                if(settings!=null) settings.AcceptRegisteredTrigger(trigger.Display);
                else if(config.HoldToOpen)
                {
                    if(ring==null && !disposed && !busy && !trigger.IsMouse && !Native.EscapeDown())
                    {
                        var fg=Native.GetForegroundWindow();
                        var target=Native.CaptureForeground();
                        var origin=Native.ReleasePointer();
                        if(fg!=IntPtr.Zero && (!target.Valid || target.Handle==fg) && origin.HasValue)
                            keyboardHold.Begin(trigger,token=>fg==Native.GetForegroundWindow() &&
                                BeginHeldGesture(new HoldActivation(token,origin.Value,fg,target)));
                    }
                }
                else Toggle(true);
            }
            return IntPtr.Zero;
        }

        void Toggle(bool hotkey) => Toggle(hotkey?Native.CaptureForeground():default(Native.Foreground));

        void Toggle(Native.Foreground target)
        {
            if(BlocksForeground() || BlocksTarget(target))return;
            if(ring!=null) {ring.Dismiss();return;}
            OpenRing(target,Native.Cursor(),0);
        }

        bool BeginHeldGesture(HoldActivation activation)
        {
            try {return OpenRing(activation.Target,activation.Origin,activation.Token,activation.Foreground);}
            catch(InvalidOperationException)
            {
                if(ring?.GestureToken==activation.Token)ring.Dismiss();
                return false;
            }
        }

        void EndHeldGesture(long token,PixelPoint release,bool execute)
        {
            var popup=ring;
            if(popup==null || popup.GestureToken!=token)return;
            if(execute && !busy && !disposed && settings==null && !BlocksForeground())popup.ReleaseGesture(release);
            else popup.Dismiss();
        }

        bool OpenRing(Native.Foreground target,PixelPoint pointer,long heldToken,IntPtr heldForeground=default)
        {
            if(ring!=null || busy || disposed || settings!=null) return false;
            if(BlocksForeground() || BlocksTarget(target) || !CanOpenProfile()) return false;
            // Resolve once using the actual target captured before the popup takes focus.
            // Keep the selected commands pinned to that window until the popup closes.
            var visible=config.Profiles?.Length>0 && target.Valid ? config.SlotsFor(exclusions.ProgramAt(target.Handle)) : config.ActiveSlots;
            var popup=new RingWindow(visible,pointer,target.Valid,SettingsTheme.Resolve(config.Theme),heldToken,config.EffectiveAppearance,heldForeground);
            if(heldToken<0)popup.HoldKeyUp=keyboardHold.OnKeyUp;
            popup.Picked=(window,index)=>
            {
                if(index>=0 && index<visible.Length)Dispatch(window,visible[index],target);
            };
            popup.Closed+=(_,__)=>
            {
                if(ring!=popup)return;
                ring=null;
                mouse.StopOutside();
                if(heldToken>0)mouse.CancelGesture(heldToken);
                else if(heldToken<0)keyboardHold.Closed(heldToken);
            };
            ring=popup; popup.Display();
            if(heldToken!=0 && (ring!=popup || !popup.HoldContextValid()))
            {
                popup.Dismiss();
                return false;
            }
            if(ring==popup && Native.GetWindowRect(popup.Handle,out PixelRect rect))
                mouse.WatchOutside(rect,()=>{if(ring==popup) popup.Dismiss();});
            return ring==popup;
        }

        async void Dispatch(RingWindow menu,Slot slot,Native.Foreground target)
        {
            if(busy || disposed || slot.Kind=="off" || BlocksForeground() || BlocksTarget(target)) return;
            busy=true;
            mouse.SetEnabled(false);
            try
            {
                switch(slot.Kind)
                {
                    case "key":
                        if(!ActionShortcut.Parse(slot.Value,out var shortcut) || shortcut.Conflicts(trigger)) return;
                        Native.RestoreFromRing(menu.Handle,target);
                        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Input);
                        if (!disposed && settings==null && !await Native.SendShortcut(target,shortcut,trigger,()=>!disposed && settings==null && !BlocksForeground(),menu.GestureToken<0))
                            Tell("Сочетание не отправлено. Вызовите кольцо из нужного окна.");
                        break;
                    case "app":
                        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Input);
                        if (disposed || BlocksForeground()) return;
                        if (!Rules.AppPath(slot.Value,true,out string path)) {Tell("Программа недоступна. Подключите её диск или укажите другой файл .exe.");break;}
                        using (Process.Start(new ProcessStartInfo(path){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)})) { }
                        break;
                    case InstalledApps.Kind:
                        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Input);
                        if (disposed || BlocksForeground()) return;
                        var opened=await InstalledApps.LaunchAsync(slot.Value);
                        if(!disposed && !opened)Tell("Не удалось открыть приложение из меню «Пуск». Проверьте, что оно установлено, или выберите его заново.");
                        break;
                    case "url":
                        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Input);
                        if (disposed || BlocksForeground()) return;
                        if (!Rules.Url(slot.Value,out string url)) {Tell("Разрешены только корректные HTTPS-ссылки.");break;}
                        using (Process.Start(new ProcessStartInfo(url){UseShellExecute=true})) { }
                        break;
                }
            }
            catch(Exception e) when (e is Win32Exception || e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException)
            {Tell("Не удалось выполнить команду. Проверьте её настройки.");}
            finally{busy=false;if(!disposed && settings==null)mouse.SetEnabled(true);}
        }

        bool CanOpenProfile()
        {
            if(store.LastLoad!=StorageLoad.Unreadable) return true;
            Tell("Настройки недоступны. После освобождения файла перезапустите кольцо через значок возле часов.");
            return false;
        }

        void ShowSettings()
        {
            if(!CanOpenProfile()) return;
            ring?.Dismiss();
            if(settings!=null){settings.Activate();return;}
            mouse.SetEnabled(false);
            settings=new SettingsWindow(config,TriggerActive,Save,!gestureTrigger.IsMouse || mouse.Active);
            settings.Closed+=(_,__)=>{settings=null;if(!disposed && !busy)mouse.SetEnabled(true);};
            settings.Show();
        }

        string Save(RingConfig next)
        {
            if(!Rules.Validate(next,true,out string error,config) || !Trigger.Parse(next.Hotkey,out var parsed)) return error;
            next.Hotkey=parsed.Display;
            Trigger.Parse(next.GestureHotkey,out var parsedGesture);
            next.GestureHotkey=parsedGesture.IsMouse?parsedGesture.Display:null;
            int candidate=0;
            if((parsed.IsMouse || parsedGesture.IsMouse) && !mouse.Ensure())
                return "Windows не подключила кнопку мыши. Прежние привязки не изменились.";
            bool blockedNext=exclusions.IsExcluded(next.ExcludedPrograms);
            if(!blockedNext && !parsed.IsMouse && (registeredId==0 || next.Hotkey!=config.Hotkey))
            {
                candidate=NewRegistration();
                if(!Native.TryRegister(sink.Handle,candidate,next.Hotkey))
                    return "Это сочетание занято. Прежняя привязка не изменилась.";
            }
            bool backupSaved;
            try {backupSaved=store.Save(next);}
            catch(Exception e) when(e is IOException || e is InvalidDataException || e is UnauthorizedAccessException || e is System.Runtime.Serialization.SerializationException)
            {
                if(candidate!=0) Native.UnregisterHotKey(sink.Handle,candidate);
                mouse.Configure(trigger,gestureTrigger,config.HoldToOpen);
                return "Windows не сохранила настройки. Прежние команды не изменились.";
            }
            if(candidate!=0)
            {
                if(registeredId!=0) Native.UnregisterHotKey(sink.Handle,registeredId);
                registeredId=candidate;
            }
            if((parsed.IsMouse || blockedNext) && registeredId!=0)
            {Native.UnregisterHotKey(sink.Handle,registeredId);registeredId=0;}
            mouse.Configure(parsed,parsedGesture,next.HoldToOpen);
            trigger=parsed;gestureTrigger=parsedGesture;
            bool canceled=config.AutoUpdate!=next.AutoUpdate || (!config.DisableUpdateCheck && next.DisableUpdateCheck);
            if(canceled)consentEpoch++;
            config=next;
            backupHealthy=backupSaved;
            if(canceled || !MayAutoInstall)DiscardStage();
            exclusions.Monitor(config.ExcludedPrograms?.Length>0);
            RefreshForeground();
            if(!backupSaved)Tell("Настройки сохранены. Не удалось обновить резервную копию.");
            return null;
        }

        [StructLayout(LayoutKind.Sequential)] struct LastInputInfo {internal uint cbSize,tick;}
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInputInfo info);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);

        // Only queried while an opted-in update is already prepared. No keyboard or mouse hooks.
        bool SessionIsIdle()
        {
            var info=new LastInputInfo {cbSize=(uint)Marshal.SizeOf(typeof(LastInputInfo))};
            if(!GetLastInputInfo(ref info) || unchecked((uint)Environment.TickCount-info.tick)<60000)return false;
            // Do not sample unrelated keys. Avoid interrupting an unusually long physical hold or drag.
            return !Native.KeyboardBindingDown(trigger) && Native.TriggerModifiers()==0 &&
                (GetAsyncKeyState(1)&0x8000)==0 && (GetAsyncKeyState(2)&0x8000)==0 &&
                (GetAsyncKeyState(4)&0x8000)==0 && (GetAsyncKeyState(5)&0x8000)==0 && (GetAsyncKeyState(6)&0x8000)==0;
        }

        void OpenRelease(UpdateRelease release)
        {
            if(disposed || release==null)return;
            // PageUrl is reconstructed by UpdateService, never an URL supplied by release text.
            try {using(Process.Start(new ProcessStartInfo(release.PageUrl){UseShellExecute=true})){}}
            catch(Exception e) when(e is Win32Exception || e is InvalidOperationException)
            {Tell("Не удалось открыть GitHub в браузере.");}
        }

        async void CheckForUpdate(bool manual)
        {
            if(disposed || checking)return;
            checking=true;checkUpdates.Enabled=false;
            try
            {
                var release=await UpdateService.CheckAsync();
                if(disposed || (!manual && config.DisableUpdateCheck))return;
                if(release==null)
                {
                    latest=null;balloonRelease=null;releasePage.Visible=false;DiscardStage();
                    if(manual)Tell("Установлена актуальная версия.");
                    return;
                }
                bool isNew=latest==null || latest.Version!=release.Version;
                latest=release;releasePage.Text="Скачать версию "+release.Version+" на GitHub";releasePage.Visible=true;
                if(isNew)DiscardStage();
                if(manual || isNew)
                {
                    Tell("Доступна версия "+release.Version+". Нажмите, чтобы открыть релиз на GitHub.");
                    balloonRelease=release;
                }
                if(staged!=null || !MayAutoInstall)return;
                int epoch=consentEpoch;
                var ready=await UpdateService.PrepareAsync(release);
                if(!MayAutoInstall || epoch!=consentEpoch || (!manual && config.DisableUpdateCheck))
                {ready?.Dispose();return;}
                staged=ready;stagedManually=manual;
                if(staged!=null)
                {
                    if(pendingCheck==null)
                    {
                        pendingCheck=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromSeconds(5)};
                        pendingCheck.Tick+=(_,__)=>InstallWhenIdle();
                    }
                    pendingCheck.Start();
                }
            }
            catch(Exception)
            {
                if(manual && !disposed)Tell("Не удалось проверить или загрузить обновление. Текущая версия не изменена.");
            }
            finally {checking=false;if(!disposed)checkUpdates.Enabled=true;}
        }

        void DiscardStage()
        {
            pendingCheck?.Stop();
            var old=staged;staged=null;stagedManually=false;old?.Dispose();
        }

        void InstallWhenIdle()
        {
            if(!MayAutoInstall || staged==null){DiscardStage();return;}
            if(settings!=null || ring!=null || busy || inputSuspended || BlocksForeground() ||
                Native.GetForegroundWindow()==IntPtr.Zero || trayMenu.Visible || !SessionIsIdle())return;
            pendingCheck.Stop();
            // The helper waits for this process to exit before atomically exchanging the program.
            // If launch fails or ownership is lost we never close the current usable copy.
            var ready=staged;staged=null;
            try
            {
                if(ready.TryLaunch())mouse.BeforeExit(app.Shutdown);
                else if(stagedManually)Tell("Не удалось запустить обновление. Текущая версия не изменена.");
            }
            catch (Exception) {if(stagedManually)Tell("Не удалось запустить обновление. Текущая версия не изменена.");}
            finally {stagedManually=false;ready.Dispose();}
        }

        void Tell(string description)
        {
            balloonRelease=null;
            if(!disposed && tray!=null)tray.ShowBalloonTip(2200,"Кольцо команд",description,Forms.ToolTipIcon.Info);
        }

        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);

        internal static Icon CreateGlyph()
        {
            using(var image=new Bitmap(32,32))
            using(var draw=Graphics.FromImage(image))
            using(var back=new SolidBrush(Color.FromArgb(31,32,42)))
            using(var violet=new Pen(Color.FromArgb(184,151,248),2.0f))
            using(var dot=new SolidBrush(Color.FromArgb(221,207,250)))
            {
                draw.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                draw.FillEllipse(back,1,1,30,30); draw.DrawEllipse(violet,6,6,20,20);
                for(int i=0;i<8;i++)
                {
                    double a=i*Math.PI/4; float x=16+(float)Math.Sin(a)*10, y=16+(float)Math.Cos(a)*10;
                    draw.FillEllipse(dot,x-1.6f,y-1.6f,3.2f,3.2f);
                }
                var h=image.GetHicon();
                try {return (Icon)Icon.FromHandle(h).Clone();}
                finally {DestroyIcon(h);}
            }
        }

        public void Dispose()
        {
            if(disposed)return;disposed=true;startupCheck?.Stop();DiscardStage();
            if(tray!=null){tray.Visible=false;tray.Dispose();}
            keyboardHold?.Stop();exclusions?.Dispose();trayMenu?.Dispose();glyph?.Dispose();mouse?.Dispose();
            if(sink!=null)
            {
                if(registeredId!=0)Native.UnregisterHotKey(sink.Handle,registeredId);
                sink.Dispose();
            }
        }
    }
}