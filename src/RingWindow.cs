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
        bool finished;
        internal Action<RingWindow, int> Picked;
        internal IntPtr Handle => new WindowInteropHelper(this).Handle;

        internal RingWindow(Slot[] slots, PixelPoint pointer, bool keyCommands)
        {
            this.pointer = pointer;
            Title = "Кольцо команд";
            Width = Height = Side;
            WindowStartupLocation = WindowStartupLocation.Manual;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            surface = new RingSurface(slots, keyCommands) { Width = Side, Height = Side };
            System.Windows.Automation.AutomationProperties.SetName(surface,
                "Кольцо команд. Стрелки выбирают сектор, Enter выполняет, Esc закрывает.");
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
            };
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
        const double Inner = 52, Outer = 157;
        readonly Slot[] slots;
        readonly bool keyCommands;
        int hover = -1, press = -1;
        bool armed, keyboard;
        internal Action<int> Pick;

        static Brush Paint(byte r, byte g, byte b)
        {
            var bsh = new SolidColorBrush(Color.FromRgb(r,g,b)); bsh.Freeze(); return bsh;
        }
        static readonly Brush Back = Paint(19,20,27), Ring = Paint(37,39,49),
            Accent = Paint(85,62,139), AccentLight = Paint(207,187,255),
            Text = Paint(242,240,249), Dim = Paint(174,172,189), Disabled = Paint(119,119,135),
            Boundary = Paint(56,58,74), Core = Paint(29,30,40);
        static readonly Pen OuterLine = new Pen(Boundary,1.05), FocusLine = new Pen(AccentLight,1.1);
        static readonly FontFamily Segoe = new FontFamily("Segoe UI");
        static readonly StreamGeometry[] Sectors = new StreamGeometry[8];

        static RingSurface()
        {
            OuterLine.Freeze();
            FocusLine.Freeze();
            for (int i = 0; i < 8; i++) Sectors[i] = MakeSector(i);
        }

        internal RingSurface(Slot[] slots, bool keys)
        { this.slots=slots; keyCommands=keys; Focusable=true; SnapsToDevicePixels=true; }

        internal static Point Polar(double angle, double radius)
        {
            var radians=angle*Math.PI/180d;
            return new Point(C+Math.Sin(radians)*radius,C-Math.Cos(radians)*radius);
        }

        static StreamGeometry MakeSector(int i)
        {
            double from=i*45-21.1,to=i*45+21.1;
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
        internal static int Hit(Point p)
        {
            double x=p.X-C,y=p.Y-C,r=Math.Sqrt(x*x+y*y);
            if(r<=Inner-1) return -2;
            if(r<Inner || r>Outer) return -1;
            double angle=(Math.Atan2(x,-y)*180/Math.PI+360)%360;
            int index=(int)Math.Floor((angle+22.5)/45)%8;
            double distance=Math.Abs(((angle-index*45+540)%360)-180);
            return distance<=21.1 ? index : -1;
        }

        bool Enabled(int index) => index >= 0 && index < slots.Length &&
            slots[index].Kind != "off" && (slots[index].Kind != "key" || keyCommands);

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            var center=new Point(C,C);
            dc.DrawEllipse(Back,OuterLine,center,164,164);
            dc.DrawEllipse(Core,null,center,Inner-3,Inner-3);
            dc.DrawEllipse(null,OuterLine,center,Inner-2,Inner-2);
            for (int i=0;i<8;i++)
            {
                bool active = i == hover && Enabled(i);
                dc.DrawGeometry(active ? Accent : Ring,active ? FocusLine : null,Sectors[i]);
                var mark=Polar(i*45,109);
                var color=Enabled(i) ? active ? Brushes.White : Text : Disabled;
                DrawSymbol(dc,slots[i],new Point(mark.X,mark.Y-11),active ? AccentLight : Dim);
                DrawText(dc,slots[i].Label,mark.X,mark.Y+15,active ? 11.6 : 11.1,color,82,true);
            }
            DrawText(dc,hover >= 0 && !Enabled(hover) ? "Недоступно" : "Команды",C,C-8,11.8,Text,86,true);
            DrawText(dc,"Esc · закрыть",C,C+11,8.8,Dim,87,false);
        }

        void DrawText(DrawingContext dc,string text,double x,double y,double size,Brush ink,double width,bool bold)
        {
            var type=new Typeface(Segoe,FontStyles.Normal,bold?FontWeights.SemiBold:FontWeights.Normal,FontStretches.Normal);
            var f=new FormattedText(text,CultureInfo.GetCultureInfo("ru-RU"),FlowDirection.LeftToRight,
                type,size,ink,VisualTreeHelper.GetDpi(this).PixelsPerDip)
            { TextAlignment=TextAlignment.Center,MaxTextWidth=width,MaxLineCount=1,Trimming=TextTrimming.CharacterEllipsis };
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
            if(s.Kind=="app") { Rect(-8,-7,16,14); Line(-7,-3,7,-3); return; }
            switch(s.Value)
            {
                case "Ctrl+C": Rect(-7,-8,11,12); Rect(-3,-4,11,12); break;
                case "Ctrl+V": Rect(-7,-6,14,14); Rect(-3,-9,6,5); Line(-3,1,3,1); break;
                case "Ctrl+F": dc.DrawEllipse(null,pen,new Point(x-2,y-2),5.5,5.5); Line(2,2,8,8); break;
                case "Ctrl+A": Rect(-7,-7,14,14); Line(-4,-2,4,-2); Line(-4,2,4,2); break;
                default:
                    Line(-8,-1,0,-1); Line(-8,-1,-3,-6); Line(-8,-1,-3,4);
                    dc.DrawGeometry(null,pen,Geometry.Parse(string.Format(CultureInfo.InvariantCulture,
                        "M{0},{1} C{2},{1} {2},{3} {0},{3}",x,y-1,x+10,y+6))); break;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            keyboard=false;
            int hit=Hit(e.GetPosition(this));
            if (hit!=hover) { hover=hit; InvalidateVisual(); }
            Cursor=Enabled(hit) || hit == -2 ? Cursors.Hand : Cursors.Arrow;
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
            press=Hit(point); armed=true;
        }

        void ReleaseAt(Point point)
        {
            int hit=Hit(point);
            bool click=armed && press==hit; armed=false;
            if (!click) return;
            if (hit<0) Pick?.Invoke(-1);
            else if (Enabled(hit)) Pick?.Invoke(hit);
        }

#if VALIDATE
        internal void TestClick(Point down, Point up) { PressAt(down); ReleaseAt(up); }
#endif

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        { base.OnMouseRightButtonUp(e); e.Handled=true; Pick?.Invoke(-1); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.IsRepeat) return;
            int key=(int)e.Key;
            if (key >= (int)Key.D1 && key <= (int)Key.D8)
            {
                int index=key-(int)Key.D1;
                if(Enabled(index)) Pick?.Invoke(index);
                e.Handled=true; return;
            }
            if (e.Key==Key.Tab || e.Key==Key.Right || e.Key==Key.Down || e.Key==Key.Left || e.Key==Key.Up)
            {
                int direction=e.Key==Key.Left || e.Key==Key.Up || (e.Key==Key.Tab && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) ? -1 : 1;
                int index=hover<0?(direction>0?7:0):hover;
                for(int i=0;i<8;i++) { index=(index+direction+8)%8; if(Enabled(index)){hover=index; break;} }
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