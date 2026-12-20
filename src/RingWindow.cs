using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Controls;

namespace CommandRing
{
    internal sealed class RingWindow : Window
    {
        internal const int Side = 340;
        readonly RingSurface surface;
        readonly PixelPoint pointer;
        readonly long gestureToken;
        readonly int visibleCount;
        bool finished;
        internal Action<RingWindow, int> Picked;
        internal IntPtr Handle => new WindowInteropHelper(this).Handle;

        internal RingWindow(Slot[] slots, PixelPoint pointer, bool keyCommands, SettingsTheme theme = null,long gestureToken=0)
        {
            this.pointer = pointer;
            this.gestureToken=gestureToken;visibleCount=slots.Length;
            Title = "Кольцо команд";
            Width = Height = Side;
            WindowStartupLocation = WindowStartupLocation.Manual;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            surface = new RingSurface(slots, keyCommands, theme) { Width = Side, Height = Side, ReleaseMode=gestureToken!=0 };
            System.Windows.Automation.AutomationProperties.SetName(surface,
                gestureToken==0?"Кольцо команд. Стрелки и Tab выбирают сектор, Enter выполняет, Esc закрывает.":
                "Жест кольца. Наведите на сектор и отпустите кнопку мыши. Esc отменяет.");
            var box = new Viewbox { Child = surface, Stretch = Stretch.Uniform };
            Content = box;
            surface.Pick = Choose;
            Loaded += (_, __) =>
            {
                Native.Place(Handle, pointer, Side);
                surface.Focus();
            };
            Deactivated += (_, __) => Dismiss();
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) { e.Handled = true; Dismiss(); }
                else if(gestureToken!=0)e.Handled=true;
            };
            if(gestureToken!=0)
            {
                PreviewMouseDown+=(_,e)=>{e.Handled=true;Dismiss();};
                PreviewMouseUp+=(_,e)=>e.Handled=true;
            }
        }

        internal long GestureToken=>gestureToken;

        internal void ReleaseGesture(PixelPoint release)
        {
            if(finished || gestureToken==0)return;
            if(!IsActive || Native.GetForegroundWindow()!=Handle || !Native.GetWindowRect(Handle,out var bounds))
            {Dismiss();return;}
            int slot=GestureSector(pointer,release,bounds,visibleCount);
            if(slot>=0 && surface.CanExecute(slot))Choose(slot); else Dismiss();
        }

        internal static int GestureSector(PixelPoint origin,PixelPoint release,PixelRect bounds,int count)
        {
            double side=Math.Min(bounds.Width,bounds.Height);
            if(side<=0)return -1;
            double pixelsPerRingUnit=side/Side;
            double dx=release.X-(double)origin.X,dy=release.Y-(double)origin.Y;
            // The ring is clamped near monitor boundaries. A still pointer must not choose a wedge.
            double minimum=16*pixelsPerRingUnit;
            if(dx*dx+dy*dy<minimum*minimum)return -1;
            double left=bounds.Left+(bounds.Width-side)/2d,top=bounds.Top+(bounds.Height-side)/2d;
            int slot=RingSurface.Hit(new Point((release.X-left)/pixelsPerRingUnit,(release.Y-top)/pixelsPerRingUnit),count);
            return slot<0?-1:slot;
        }

        internal void Display()
        {
            new WindowInteropHelper(this).EnsureHandle();
            Native.Place(Handle, pointer, Side);
            Show();
            Activate();
            surface.Focus();
        }

        internal void Dismiss()
        {
            if (finished) return;
            finished = true;
            Close();
        }

        void Choose(int slot)
        {
            if (finished) return;
            finished = true;
            // Program owns foreground hand-back while this HWND is still the active window.
            if (slot >= 0) Picked?.Invoke(this, slot);
            Close();
        }
    }

    internal sealed class RingSurface : FrameworkElement
    {
        const double C = RingWindow.Side / 2d;
        const double Inner = 52, Outer = 157, HalfGap = 1.4;
        Slot[] slots;
        int count;
        readonly bool keyCommands, settingsPreview;
        SettingsTheme theme;
        Pen outerLine, focusLine;
        int hover = -1, press = -1, selected = -1;
        bool armed, keyboard;
        internal Action<int> Pick;

        static readonly FontFamily Segoe = new FontFamily("Segoe UI");
        static readonly StreamGeometry[][] Sectors = new StreamGeometry[RingConfig.MaxActiveSlots + 1][];
        static readonly double[][] CompactLabelWidths = new double[RingConfig.MaxActiveSlots + 1][];

        static RingSurface()
        {
            for (int n = RingConfig.MinActiveSlots; n <= RingConfig.MaxActiveSlots; n++)
            {
                Sectors[n] = new StreamGeometry[n];
                CompactLabelWidths[n] = new double[n];
                for (int i = 0; i < n; i++)
                {
                    Sectors[n][i] = MakeSector(i, n);
                    CompactLabelWidths[n][i] = n <= RingConfig.DefaultActiveSlots ? 82 : FitLabel(i, n);
                }
            }
        }

        internal RingSurface(Slot[] slots, bool keys, SettingsTheme theme = null, bool settingsPreview = false, int? activeCount = null)
        {
            keyCommands=keys; this.settingsPreview=settingsPreview;
            Focusable=true; SnapsToDevicePixels=true;
            UpdateSlots(slots, activeCount);
            SetTheme(theme);
        }

        internal void SetTheme(SettingsTheme value)
        {
            theme=value??SettingsTheme.Resolve(SettingsTheme.Graphite);
            outerLine=new Pen(theme.RingBorder,1.05); outerLine.Freeze();
            focusLine=new Pen(theme.RingOnPick,1.25); focusLine.Freeze();
            InvalidateVisual();
        }

        internal void UpdateSlots(Slot[] value, int? activeCount = null)
        {
            if(value == null) throw new ArgumentNullException(nameof(value));
            int next=activeCount ?? value.Length;
            if(!RingConfig.IsActiveCount(next) || value.Length<next || value.Length>RingConfig.MaxActiveSlots)
                throw new ArgumentOutOfRangeException(nameof(activeCount));
            if(next!=count)
            {
                hover=press=-1; armed=keyboard=false; Cursor=Cursors.Arrow;
                if(selected>=next) selected=-1;
            }
            slots=value; count=next;
            InvalidateVisual();
        }

        internal void SetSelected(int index)
        {
            if(!settingsPreview || selected==index) return;
            selected=index>=0 && index<count ? index : -1;
            InvalidateVisual();
        }

        void PreviewSelect(int index)
        {
            if(index<0 || index>=count) return;
            SetSelected(index);
            Pick?.Invoke(index);
        }

        internal static Point Polar(double angle, double radius)
        {
            var radians=angle*Math.PI/180d;
            return new Point(C+Math.Sin(radians)*radius,C-Math.Cos(radians)*radius);
        }

        static double SectorStep(int activeCount) => 360d / activeCount;
        internal static double SectorAngle(int index, int activeCount) => index * SectorStep(activeCount);

        static StreamGeometry MakeSector(int i, int activeCount)
        {
            double angle=SectorAngle(i, activeCount), half=SectorStep(activeCount)/2-HalfGap;
            double from=angle-half,to=angle+half;
            var g=new StreamGeometry();
            using (var c=g.Open())
            {
                c.BeginFigure(Polar(from,Inner),true,true);
                c.LineTo(Polar(from,Outer),true,false);
                c.ArcTo(Polar(to,Outer),new Size(Outer,Outer),0,false,SweepDirection.Clockwise,true,false);
                c.LineTo(Polar(to,Inner),true,false);
                c.ArcTo(Polar(from,Inner),new Size(Inner,Inner),0,false,SweepDirection.Counterclockwise,true,false);
            }
            g.Freeze(); return g;
        }

        // -2 is the center, -1 is outside the colored sectors or in a gap.
        internal static int Hit(Point p, int activeCount = RingConfig.DefaultActiveSlots)
        {
            if(!RingConfig.IsActiveCount(activeCount)) return -1;
            double x=p.X-C,y=p.Y-C,r=Math.Sqrt(x*x+y*y);
            if(r<=Inner-1) return -2;
            if(r<Inner || r>Outer) return -1;
            double angle=(Math.Atan2(x,-y)*180/Math.PI+360)%360;
            double step=SectorStep(activeCount), half=step/2;
            int index=(int)Math.Floor((angle+half)/step)%activeCount;
            double distance=Math.Abs(((angle-SectorAngle(index,activeCount)+540)%360)-180);
            return distance<=half-HalfGap ? index : -1;
        }

        static double FitLabel(int index,int activeCount)
        {
            // Reserve horizontal text room only where all four corners stay in the same sector.
            var p=Polar(SectorAngle(index,activeCount),109);
            double y=p.Y+12;
            for (double width=64;width>12;width--)
            {
                double d=width/2;
                if(Hit(new Point(p.X-d,y-7),activeCount)==index && Hit(new Point(p.X+d,y-7),activeCount)==index &&
                   Hit(new Point(p.X-d,y+7),activeCount)==index && Hit(new Point(p.X+d,y+7),activeCount)==index)
                    return width;
            }
            return 12;
        }

        internal bool ReleaseMode { get; set; }
        internal bool CanExecute(int index)=>Enabled(index);
        bool Enabled(int index) => index >= 0 && index < count &&
            slots[index].Kind != "off" && (slots[index].Kind != "key" || keyCommands);

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            var center=new Point(C,C);
            dc.DrawEllipse(theme.RingBack,outerLine,center,164,164);
            dc.DrawEllipse(theme.RingCore,null,center,Inner-3,Inner-3);
            dc.DrawEllipse(null,outerLine,center,Inner-2,Inner-2);
            bool compact=count>RingConfig.DefaultActiveSlots;
            for (int i=0;i<count;i++)
            {
                bool enabled=Enabled(i);
                bool active=settingsPreview ? i==selected : i==hover && enabled;
                bool previewHover=settingsPreview && i==hover;
                dc.DrawGeometry(active ? theme.RingPick : previewHover ? theme.RingHover : theme.RingSector,
                    active ? focusLine : null,Sectors[count][i]);
                var mark=Polar(SectorAngle(i,count),109);
                var color=active ? theme.RingOnPick : enabled ? theme.Text : theme.RingDisabled;
                var icon=active ? theme.RingOnPick : enabled ? theme.RingDim : theme.RingDisabled;
                DrawSymbol(dc,slots[i],new Point(mark.X,mark.Y-(compact ? 10 : 11)),icon);
                string label=slots[i].Label;
                if(compact && slots[i].Kind=="off" && label=="Сектор "+(i+1))
                    label=(i+1).ToString(CultureInfo.InvariantCulture);
                DrawText(dc,label,mark.X,mark.Y+(compact ? 12 : 15),
                    compact ? (active ? 10.5 : 10) : (active ? 11.6 : 11.1),color,CompactLabelWidths[count][i],true);
            }
            int focus=settingsPreview ? selected : hover;
            if(compact && focus>=0 && focus<count)
            {
                string label=slots[focus].Label;
                if(slots[focus].Kind=="off" && label=="Сектор "+(focus+1)) label="Пусто";
                DrawText(dc,label,C,C-8,10.4,theme.Text,84,true,2);
                string hint=settingsPreview ? "Сектор "+(focus+1) : Enabled(focus) ? (ReleaseMode?"Отпустите":"Esc · закрыть") : "Недоступно · Esc";
                DrawText(dc,hint,C,C+14,8.8,theme.RingDim,88,false);
                return;
            }
            string title=settingsPreview ? "Секторы" : hover >= 0 && !Enabled(hover) ? "Недоступно" : "Команды";
            DrawText(dc,title,C,C-8,11.8,theme.Text,86,true);
            DrawText(dc,settingsPreview ? "Выберите" : ReleaseMode?"Отпустите":"Esc · закрыть",C,C+11,8.8,theme.RingDim,87,false);
        }

        void DrawText(DrawingContext dc,string text,double x,double y,double size,Brush ink,double width,bool bold,int maxLines=1)
        {
            var type=new Typeface(Segoe,FontStyles.Normal,bold?FontWeights.SemiBold:FontWeights.Normal,FontStretches.Normal);
            var f=new FormattedText(text,CultureInfo.GetCultureInfo("ru-RU"),FlowDirection.LeftToRight,
                type,size,ink,VisualTreeHelper.GetDpi(this).PixelsPerDip)
            { TextAlignment=TextAlignment.Center,MaxTextWidth=width,MaxLineCount=maxLines,Trimming=TextTrimming.CharacterEllipsis };
            dc.DrawText(f,new Point(x-width/2,y-f.Height/2));
        }

        static void DrawSymbol(DrawingContext dc,Slot s,Point p,Brush ink)
        {
            var pen=new Pen(ink,1.55);
            var x=p.X;var y=p.Y;
            void Line(double a,double b,double c,double d)=>dc.DrawLine(pen,new Point(x+a,y+b),new Point(x+c,y+d));
            void Rect(double a,double b,double w,double h)=>dc.DrawRoundedRectangle(null,pen,new Rect(x+a,y+b,w,h),2,2);
            if(s.Kind=="off") { Line(-5,0,5,0); return; }
            if(s.Kind=="url")
            {
                dc.DrawEllipse(null,pen,p,8,8);
                dc.DrawEllipse(null,pen,p,3.8,8);
                Line(-7,0,7,0);
                return;
            }
            if(s.Kind=="app" || s.Kind==InstalledApps.Kind) { Rect(-8,-7,16,14); Line(-7,-3,7,-3); return; }
            switch(s.Value)
            {
                case "Ctrl+C": Rect(-7,-8,11,12); Rect(-3,-4,11,12); break;
                case "Ctrl+V": Rect(-7,-6,14,14); Rect(-3,-9,6,5); Line(-3,1,3,1); break;
                case "Ctrl+F": dc.DrawEllipse(null,pen,new Point(x-2,y-2),5.5,5.5); Line(2,2,8,8); break;
                case "Ctrl+A": Rect(-7,-7,14,14); Line(-4,-2,4,-2); Line(-4,2,4,2); break;
                case "Ctrl+Z":
                case "Ctrl+Y":
                    Line(-8,-1,0,-1); Line(-8,-1,-3,-6); Line(-8,-1,-3,4);
                    dc.DrawGeometry(null,pen,Geometry.Parse(string.Format(CultureInfo.InvariantCulture,
                        "M{0},{1} C{2},{1} {2},{3} {0},{3}",x,y-1,x+10,y+6))); break;
                default:
                    Rect(-8,-5,16,10);
                    Line(-5,-1,-4,-1); Line(-0.5,-1,0.5,-1); Line(4,-1,5,-1);
                    Line(-3,2,3,2); break;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            keyboard=false;
            int hit=Hit(e.GetPosition(this),count);
            if (hit!=hover) { hover=hit; InvalidateVisual(); }
            Cursor=(settingsPreview ? hit>=0 : Enabled(hit) || hit==-2) ? Cursors.Hand : Cursors.Arrow;
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        { base.OnMouseLeave(e); armed=false; if(!keyboard){hover=-1;InvalidateVisual();} }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            PressAt(e.GetPosition(this));
            e.Handled=true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            ReleaseAt(e.GetPosition(this));
            e.Handled=true;
        }

        void PressAt(Point point)
        {
            press=Hit(point,count); armed=true;
            if(settingsPreview && press>=0) Focus();
        }

        void ReleaseAt(Point point)
        {
            int hit=Hit(point,count);
            bool click=armed && press==hit; armed=false;
            if (!click) return;
            if (settingsPreview) PreviewSelect(hit);
            else if (hit<0) Pick?.Invoke(-1);
            else if (Enabled(hit)) Pick?.Invoke(hit);
        }

#if VALIDATE
        internal void TestClick(Point down, Point up) { PressAt(down); ReleaseAt(up); }
        internal void TestPress(Point point) => PressAt(point);
        internal void TestRelease(Point point) => ReleaseAt(point);
        internal static double TestLabelWidth(int index,int activeCount) => CompactLabelWidths[activeCount][index];
#endif

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonUp(e);
            if(!settingsPreview) { e.Handled=true; Pick?.Invoke(-1); }
        }

        static int DigitIndex(Key key)
        {
            if(key>=Key.D1 && key<=Key.D9) return (int)key-(int)Key.D1;
            if(key>=Key.NumPad1 && key<=Key.NumPad9) return (int)key-(int)Key.NumPad1;
            return -1;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.IsRepeat) return;
            int digit=DigitIndex(e.Key);
            if(settingsPreview)
            {
                var previewKey=e.Key;
                if(digit>=0)
                    PreviewSelect(digit);
                else if(previewKey==Key.Left || previewKey==Key.Up || previewKey==Key.Right || previewKey==Key.Down)
                {
                    int direction=previewKey==Key.Left || previewKey==Key.Up ? -1 : 1;
                    int index=selected<0 ? (direction>0?0:count-1) : (selected+direction+count)%count;
                    PreviewSelect(index);
                }
                else if(previewKey==Key.Enter || previewKey==Key.Space)
                    PreviewSelect(selected);
                else return; // Normal Tab/Shift+Tab traversal in settings.
                e.Handled=true;
                return;
            }
            if (digit>=0)
            {
                if(Enabled(digit)) Pick?.Invoke(digit);
                e.Handled=true; return;
            }
            if (e.Key==Key.Tab || e.Key==Key.Right || e.Key==Key.Down || e.Key==Key.Left || e.Key==Key.Up)
            {
                int direction=e.Key==Key.Left || e.Key==Key.Up || (e.Key==Key.Tab && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) ? -1 : 1;
                int index=hover<0?(direction>0?count-1:0):hover;
                for(int i=0;i<count;i++) { index=(index+direction+count)%count; if(Enabled(index)){hover=index; break;} }
                keyboard=true; InvalidateVisual(); e.Handled=true; return;
            }
            if(e.Key==Key.Enter || e.Key==Key.Space)
            {
                if(Enabled(hover)) Pick?.Invoke(hover);
                e.Handled=true;
            }
        }
    }
}