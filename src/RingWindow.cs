using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace CommandRing
{
    internal sealed class RingWindow : Window
    {
        internal const int Side = 340;
        readonly RingSurface surface;
        readonly PixelPoint pointer;
        readonly long gestureToken;
        readonly IntPtr mouseOwner;
        DispatcherTimer mouseHoldGuard;
        readonly int visibleCount,windowSide;
        bool finished;
        internal Action<RingWindow, int> Picked;
        internal Action<uint> HoldKeyUp;
        internal IntPtr Handle => new WindowInteropHelper(this).Handle;

        internal RingWindow(Slot[] slots, PixelPoint pointer, bool keyCommands, SettingsTheme theme = null,long gestureToken=0,RingAppearance appearance=null,IntPtr mouseOwner=default)
        {
            this.pointer = pointer;
            this.gestureToken=gestureToken;visibleCount=slots.Length;
            this.mouseOwner=mouseOwner;
            ShowActivated=gestureToken<=0;
            Title = "Кольцо команд";
            windowSide=(int)Math.Round(Side*(appearance!=null && appearance.IsValid ? appearance.SizePercent : 100)/100d);
            Width = Height = windowSide;
            WindowStartupLocation = WindowStartupLocation.Manual;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            surface = new RingSurface(slots, keyCommands, theme) { Width = Side, Height = Side, ReleaseMode=gestureToken!=0 };
            surface.SetAppearance(appearance);
            System.Windows.Automation.AutomationProperties.SetName(surface,
                gestureToken==0?"Кольцо команд. Стрелки и Tab выбирают сектор, Enter выполняет, Esc закрывает.":
                "Наведите на сектор и отпустите кнопку вызова. Esc отменяет.");
            var box = new Viewbox { Child = surface, Stretch = Stretch.Uniform };
            Content = box;
            surface.Pick = Choose;
            Loaded += (_, __) =>
            {
                Native.Place(Handle, pointer, windowSide);
                if(gestureToken<=0)surface.Focus();
            };
            Deactivated += (_, __) => Dismiss();
            Closed += (_,__) => { mouseHoldGuard?.Stop(); mouseHoldGuard=null; };
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) { e.Handled = true; Dismiss(); }
                else if(gestureToken!=0)e.Handled=true;
            };
            if(gestureToken!=0)
            {
                if(gestureToken<0)PreviewKeyUp+=(_,e)=>
                {
                    var key=e.Key==Key.System?e.SystemKey:e.Key;
                    e.Handled=true;
                    HoldKeyUp?.Invoke((uint)KeyInterop.VirtualKeyFromKey(key));
                };
                PreviewMouseDown+=(_,e)=>{e.Handled=true;Dismiss();};
                PreviewMouseUp+=(_,e)=>e.Handled=true;
            }
        }

        internal long GestureToken=>gestureToken;

        internal void ReleaseGesture(PixelPoint release)
        {
            if(finished || gestureToken==0)return;
            if(!HoldContextValid() || !Native.GetWindowRect(Handle,out var bounds))
            {Dismiss();return;}
            FinishRelease(release,bounds);
        }

        void FinishRelease(PixelPoint release,PixelRect bounds)
        {
            int slot=GestureSector(pointer,release,bounds,visibleCount,surface);
            if(slot>=0 && surface.CanExecute(slot))Choose(slot); else Dismiss();
        }

#if VALIDATE
        internal void TestReleaseInFixture(PixelPoint release,PixelRect bounds)=>FinishRelease(release,bounds);
#endif
        internal static int GestureSector(PixelPoint origin,PixelPoint release,PixelRect bounds,int count,RingSurface styled=null)
        {
            double side=Math.Min(bounds.Width,bounds.Height);
            if(side<=0)return -1;
            double pixelsPerRingUnit=side/Side;
            double dx=release.X-(double)origin.X,dy=release.Y-(double)origin.Y;
            // The ring is clamped near monitor boundaries. A still pointer must not choose a wedge.
            double minimum=16*pixelsPerRingUnit;
            if(dx*dx+dy*dy<minimum*minimum)return -1;
            double left=bounds.Left+(bounds.Width-side)/2d,top=bounds.Top+(bounds.Height-side)/2d;
            var point=new Point((release.X-left)/pixelsPerRingUnit,(release.Y-top)/pixelsPerRingUnit);
            int slot=styled!=null ? styled.HitAt(point) : RingSurface.Hit(point,count);
            return slot<0?-1:slot;
        }

        internal void Display()
        {
            new WindowInteropHelper(this).EnsureHandle();
            Native.Place(Handle, pointer, windowSide);
            surface.BeginOpening(SystemParameters.ClientAreaAnimation);
            Show();
            if(gestureToken>0)
            {
                // A background low-level mouse callback does not own Windows' foreground permission.
                // Keep the source window in focus and guard the hold only while the popup exists.
                if(!HoldContextValid()){Dismiss();return;}
                mouseHoldGuard=new DispatcherTimer(DispatcherPriority.Input,Dispatcher){Interval=TimeSpan.FromMilliseconds(16)};
                mouseHoldGuard.Tick+=(_,__)=>{if(!HoldContextValid())Dismiss();};
                mouseHoldGuard.Start();
            }
            else
            {
                Activate();
                surface.Focus();
            }
        }

        internal static bool HoldFocusPermitted(long token,IntPtr source,IntPtr popup,IntPtr foreground,bool active,bool escape)
        {
            if(escape || foreground==IntPtr.Zero)return false;
            return token>0 ? source!=IntPtr.Zero && foreground==source : active && popup!=IntPtr.Zero && foreground==popup;
        }

        internal bool HoldContextValid()=>!finished && HoldFocusPermitted(gestureToken,mouseOwner,Handle,Native.GetForegroundWindow(),IsActive,Native.EscapeDown());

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
        static readonly Typeface NormalType=new Typeface(Segoe,FontStyles.Normal,FontWeights.Normal,FontStretches.Normal);
        static readonly Typeface BoldType=new Typeface(Segoe,FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
        // Keep the 340-DIP HWND and every logical hit boundary fixed. Render transforms only.
        // Worst painted radii: 164.525 * 1.029 = 169.30; (157 + .625) * 1.038 * 1.029 = 168.36.
        internal const double OpeningPeak=1.029, PickScale=1.038;
        const double OpeningStart=.82, BackRadius=164;
        readonly ScaleTransform opening=new ScaleTransform(1,1,C,C);
        readonly ScaleTransform[] lifts=new ScaleTransform[RingConfig.MaxActiveSlots];
        int lifted=-1;
        double artworkDpi=-1;
        readonly DrawingGroup[,] wedges=new DrawingGroup[RingConfig.MaxActiveSlots,3];
        readonly DrawingGroup[] centers=new DrawingGroup[RingConfig.MaxActiveSlots+1];
        // Non-zero alpha keeps the native layered HWND clickable over its normal disc from frame one.
        static readonly SolidColorBrush HitDisc=MakeHitDisc();
        static readonly DoubleAnimationUsingKeyFrames Pop=MakePop();

        static SolidColorBrush MakeHitDisc()
        {
            var b=new SolidColorBrush(Color.FromArgb(1,0,0,0)); b.Freeze(); return b;
        }

        static DoubleAnimationUsingKeyFrames MakePop()
        {
            var a=new DoubleAnimationUsingKeyFrames {Duration=TimeSpan.FromMilliseconds(170),FillBehavior=FillBehavior.Stop};
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame(OpeningStart,KeyTime.FromTimeSpan(TimeSpan.Zero)));
            a.KeyFrames.Add(new SplineDoubleKeyFrame(OpeningPeak,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(100)),new KeySpline(.18,.75,.30,1)));
            a.KeyFrames.Add(new SplineDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(170)),new KeySpline(.20,0,.24,1)));
            a.Freeze(); return a;
        }

        static void SetScale(ScaleTransform target,double rest,DoubleAnimationBase motion)
        {
            // Replace, rather than compose, even on rapid direction changes.
            target.ScaleX=target.ScaleY=rest;
            target.BeginAnimation(ScaleTransform.ScaleXProperty,motion,HandoffBehavior.SnapshotAndReplace);
            target.BeginAnimation(ScaleTransform.ScaleYProperty,motion,HandoffBehavior.SnapshotAndReplace);
        }

        internal void BeginOpening(bool animate)
        {
            SetScale(opening,1,animate ? Pop : null);
        }

        void SetLift(int index,bool animate)
        {
            if(index==lifted)return;
            int previous=lifted; lifted=index;
            if(previous>=0)MoveLift(previous,1,animate);
            if(index>=0)MoveLift(index,PickScale,animate);
        }

        void MoveLift(int index,double rest,bool animate)
        {
            var t=lifts[index]??(lifts[index]=new ScaleTransform(1,1,C,C));
            double from=t.ScaleX;
            DoubleAnimation motion=null;
            if(animate && Math.Abs(from-rest)>.0001)
            {
                motion=new DoubleAnimation(from,rest,TimeSpan.FromMilliseconds(rest>1 ? 80 : 95))
                { FillBehavior=FillBehavior.Stop,EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut} };
                motion.Freeze();
            }
            SetScale(t,rest,motion);
        }

        void ClearArtwork()
        {
            Array.Clear(wedges,0,wedges.Length);
            Array.Clear(centers,0,centers.Length);
            InvalidateVisual();
        }

        protected override void OnDpiChanged(DpiScale oldDpi,DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi,newDpi);
            ClearArtwork();
        }

        static readonly StreamGeometry[][] Sectors = new StreamGeometry[RingConfig.MaxActiveSlots + 1][];
        static readonly double[][] CompactLabelWidths = new double[RingConfig.MaxActiveSlots + 1][];

        // At most one custom geometry per count is shared across popup openings. Geometry is frozen.
        // Dragging a settings slider cannot grow the cache, and hover never rebuilds geometry.
        sealed class Layout
        {
            internal readonly int Count,Gap,Corner,Size;
            internal readonly double HalfGapAngle,Round;
            internal readonly StreamGeometry[] Shapes;
            internal readonly double[] Widths;
            internal Layout(int count,RingAppearance a)
            {
                Count=count; Gap=a.GapPercent; Corner=a.CornerRadius; Size=a.SizePercent;
                HalfGapAngle=HalfGap*Gap/100d;
                double half=SectorStep(count)/2-HalfGapAngle;
                // Leave at least 20% of each circular boundary before the two fillets can meet.
                double s=Math.Sin(.8*half*Math.PI/180);
                Round=Math.Min(Corner*100d/Size,Math.Min(Inner*s/(1-s),Math.Min(Outer*s/(1+s),(Outer-Inner)/2)));
                if(Gap==100 && Corner==0)
                {Shapes=Sectors[count];Widths=CompactLabelWidths[count];return;}
                Shapes=new StreamGeometry[count]; Widths=new double[count];
                for(int i=0;i<count;i++)
                {
                    Shapes[i]=MakeSector(i,count,HalfGapAngle,Round);
                    Widths[i]=count<=RingConfig.DefaultActiveSlots ? 82 : FitLabel(i,count,HalfGapAngle);
                }
            }
        }
        static readonly Layout[] RecentLayouts=new Layout[RingConfig.MaxActiveSlots+1];
        RingAppearance appearance=RingAppearance.Defaults();
        Layout layout;

        static Layout For(int n,RingAppearance a)
        {
            var cached=RecentLayouts[n];
            if(cached==null || cached.Gap!=a.GapPercent || cached.Corner!=a.CornerRadius ||
                (a.CornerRadius!=0 && cached.Size!=a.SizePercent))
                RecentLayouts[n]=cached=new Layout(n,a);
            return cached;
        }

        internal void SetAppearance(RingAppearance value)
        {
            var a=value!=null && value.IsValid ? value : RingAppearance.Defaults();
            var next=For(count,a);
            double previousOpacity=appearance.OpacityPercent;
            appearance=a.Copy();
            if(layout!=next){layout=next;ClearArtwork();}
            else if(previousOpacity!=a.OpacityPercent)InvalidateVisual();
        }

        internal int HitAt(Point p)
        {
            int hit=Hit(p,count,layout.HalfGapAngle);
            if(hit<0 || layout.Round<=0)return hit;
            // The sine/radius test suffices everywhere except in narrow corner bands.
            double dx=p.X-C, dy=p.Y-C,r2=dx*dx+dy*dy;
            double nearOuter=Outer-2*layout.Round,nearInner=Inner+2*layout.Round;
            if(r2>nearInner*nearInner && r2<nearOuter*nearOuter)return hit;
            return layout.Shapes[hit].FillContains(p,.02,ToleranceType.Absolute) ? hit : -1;
        }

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
            ClearArtwork();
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
            slots=value; count=next; layout=For(count,appearance);
            ClearArtwork();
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

        static StreamGeometry MakeSector(int i, int activeCount,double halfGap=HalfGap,double round=0)
        {
            double angle=SectorAngle(i, activeCount), half=SectorStep(activeCount)/2-halfGap;
            double from=angle-half,to=angle+half;
            var g=new StreamGeometry();
            using (var c=g.Open())
            {
                if(round<=0)
                {
                    c.BeginFigure(Polar(from,Inner),true,true);
                    c.LineTo(Polar(from,Outer),true,false);
                    c.ArcTo(Polar(to,Outer),new Size(Outer,Outer),0,false,SweepDirection.Clockwise,true,false);
                    c.LineTo(Polar(to,Inner),true,false);
                    c.ArcTo(Polar(from,Inner),new Size(Inner,Inner),0,false,SweepDirection.Counterclockwise,true,false);
                }
                else
                {
                    // True tangent arcs, not a fat rounded Pen: fill, outline and click shape coincide.
                    double di=Math.Asin(round/(Inner+round))*180/Math.PI;
                    double dO=Math.Asin(round/(Outer-round))*180/Math.PI;
                    double innerFoot=Math.Sqrt(Inner*(Inner+2*round));
                    double outerFoot=Math.Sqrt(Outer*(Outer-2*round));
                    var corner=new Size(round,round);
                    void Fillet(Point end)=>c.ArcTo(end,corner,0,false,SweepDirection.Clockwise,true,true);
                    c.BeginFigure(Polar(from,innerFoot),true,true);
                    c.LineTo(Polar(from,outerFoot),true,false); Fillet(Polar(from+dO,Outer));
                    c.ArcTo(Polar(to-dO,Outer),new Size(Outer,Outer),0,false,SweepDirection.Clockwise,true,true);
                    Fillet(Polar(to,outerFoot)); c.LineTo(Polar(to,innerFoot),true,false);
                    Fillet(Polar(to-di,Inner));
                    c.ArcTo(Polar(from+di,Inner),new Size(Inner,Inner),0,false,SweepDirection.Counterclockwise,true,true);
                    Fillet(Polar(from,innerFoot));
                }
            }
            g.Freeze(); return g;
        }

        // -2 is the center, -1 is outside the colored sectors or in a gap.
        internal static int Hit(Point p, int activeCount = RingConfig.DefaultActiveSlots,double halfGap=HalfGap)
        {
            if(!RingConfig.IsActiveCount(activeCount)) return -1;
            double x=p.X-C,y=p.Y-C,r=Math.Sqrt(x*x+y*y);
            if(r<=Inner-1) return -2;
            if(r<Inner || r>Outer) return -1;
            double angle=(Math.Atan2(x,-y)*180/Math.PI+360)%360;
            double step=SectorStep(activeCount), half=step/2;
            int index=(int)Math.Floor((angle+half)/step)%activeCount;
            double distance=Math.Abs(((angle-SectorAngle(index,activeCount)+540)%360)-180);
            return distance<=half-halfGap ? index : -1;
        }

        static double FitLabel(int index,int activeCount,double halfGap=HalfGap)
        {
            // Reserve horizontal text room only where all four corners stay in the same sector.
            var p=Polar(SectorAngle(index,activeCount),109);
            double y=p.Y+12;
            for (double width=64;width>12;width--)
            {
                double d=width/2;
                if(Hit(new Point(p.X-d,y-7),activeCount,halfGap)==index && Hit(new Point(p.X+d,y-7),activeCount,halfGap)==index &&
                   Hit(new Point(p.X-d,y+7),activeCount,halfGap)==index && Hit(new Point(p.X+d,y+7),activeCount,halfGap)==index)
                    return width;
            }
            return 12;
        }

        bool releaseMode;
        internal bool ReleaseMode {get=>releaseMode; set {if(releaseMode!=value){releaseMode=value;ClearArtwork();}}}
        internal bool CanExecute(int index)=>Enabled(index);
        bool Enabled(int index) => index >= 0 && index < count &&
            slots[index].Kind != "off" && (slots[index].Kind != "key" || keyCommands);

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            var center=new Point(C,C);
            var dpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if(dpi!=artworkDpi)
            {
                artworkDpi=dpi;
                Array.Clear(wedges,0,wedges.Length);
                Array.Clear(centers,0,centers.Length);
            }
            int pick=settingsPreview ? selected : Enabled(hover) ? hover : -1;
            SetLift(pick,IsLoaded && SystemParameters.ClientAreaAnimation);
            // Do not transform the FrameworkElement: pointer/keyboard input retains final layout coordinates.
            dc.DrawEllipse(HitDisc,null,center,BackRadius+.525,BackRadius+.525);
            dc.PushTransform(opening);
            // Composite the overlapping fills as one layer so the requested 80% really is 80%;
            // icons and labels are drawn outside this opacity scope at full contrast.
            bool translucent=appearance.OpacityPercent<100;
            if(translucent)dc.PushOpacity(appearance.OpacityPercent/100d);
            dc.DrawEllipse(theme.RingBack,outerLine,center,BackRadius,BackRadius);
            dc.DrawEllipse(theme.RingCore,null,center,Inner-3,Inner-3);
            dc.DrawEllipse(null,outerLine,center,Inner-2,Inner-2);
            for (int i=0;i<count;i++)
            {
                bool active=i==pick;
                var t=lifts[i];
                if(t!=null)dc.PushTransform(t);
                dc.DrawGeometry(active ? theme.RingPick : settingsPreview && i==hover ? theme.RingHover : theme.RingSector,
                    active ? focusLine : null,layout.Shapes[i]);
                if(t!=null)dc.Pop();
            }
            if(translucent)dc.Pop();
            for (int i=0;i<count;i++)
            {
                // A preview-only hover changes the fill, not the glyphs.
                int state=i==pick ? 2 : 0;
                var t=lifts[i];
                if(t!=null)dc.PushTransform(t);
                var drawing=wedges[i,state]??(wedges[i,state]=DrawWedge(i,state));
                dc.DrawDrawing(drawing);
                if(t!=null)dc.Pop();
            }
            int focus=settingsPreview ? selected : hover;
            int key=focus<0 ? 0 : focus+1;
            if(centers[key]==null)
            {
                var group=new DrawingGroup();
                using(var content=group.Open())DrawCenter(content);
                group.Freeze();
                centers[key]=group;
            }
            dc.DrawDrawing(centers[key]);
            dc.Pop();
        }

        DrawingGroup DrawWedge(int i,int state)
        {
            var group=new DrawingGroup();
            using(var dc=group.Open())
            {
                bool active=state==2, enabled=Enabled(i), compact=count>RingConfig.DefaultActiveSlots;
                var mark=Polar(SectorAngle(i,count),109);
                var color=active ? theme.RingOnPick : enabled ? theme.Text : theme.RingDisabled;
                var icon=active ? theme.RingOnPick : enabled ? theme.RingDim : theme.RingDisabled;
                DrawSymbol(dc,slots[i],new Point(mark.X,mark.Y-(compact ? 10 : 11)),icon);
                string label=slots[i].Label;
                if(compact && slots[i].Kind=="off" && label=="Сектор "+(i+1))
                    label=(i+1).ToString(CultureInfo.InvariantCulture);
                DrawText(dc,label,mark.X,mark.Y+(compact ? 12 : 15),
                    compact ? (active ? 10.5 : 10) : (active ? 11.6 : 11.1),color,layout.Widths[i],true);
            }
            group.Freeze();
            return group;
        }

        void DrawCenter(DrawingContext dc)
        {
            bool compact=count>RingConfig.DefaultActiveSlots;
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
            var type=bold?BoldType:NormalType;
            var f=new FormattedText(text,CultureInfo.GetCultureInfo("ru-RU"),FlowDirection.LeftToRight,
                type,size,ink,artworkDpi)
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
                    var curve=new StreamGeometry();
                    using(var c=curve.Open())
                    {
                        c.BeginFigure(new Point(x,y-1),false,false);
                        c.BezierTo(new Point(x+10,y-1),new Point(x+10,y+6),new Point(x,y+6),true,false);
                    }
                    curve.Freeze(); dc.DrawGeometry(null,pen,curve); break;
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
            int hit=HitAt(e.GetPosition(this));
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
            press=HitAt(point); armed=true;
            if(settingsPreview && press>=0) Focus();
        }

        void ReleaseAt(Point point)
        {
            int hit=HitAt(point);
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
        internal DrawingGroup TestPaintAt(Point point)
        {
            hover=HitAt(point);
            var view=new DrawingGroup();
            using(var dc=view.Open())OnRender(dc);
            return view;
        }
        internal double TestRound=>layout.Round;
        internal StreamGeometry TestShape(int i)=>layout.Shapes[i];
        internal Drawing TestArtwork(int index,int state)=>wedges[index,state];
        internal double TestLift(int index)=>lifts[index]?.ScaleX ?? 1;
        internal double TestLiftRest(int index)=>lifts[index]==null ? 1 :
            (double)lifts[index].GetAnimationBaseValue(ScaleTransform.ScaleXProperty);
        internal bool TestPopActive=>opening.HasAnimatedProperties;
        internal double TestOpeningScale=>opening.ScaleX;
        internal static double TestPopAt(double ms)
        {
            var clock=(AnimationClock)Pop.CreateClock();
            clock.Controller.Begin();
            clock.Controller.SeekAlignedToLastTick(TimeSpan.FromMilliseconds(ms),TimeSeekOrigin.BeginTime);
            double result=clock.CurrentState==ClockState.Stopped ? 1 : Pop.GetCurrentValue(1d,1d,clock);
            clock.Controller.Remove();
            return result;
        }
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