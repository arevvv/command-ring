#if VALIDATE
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CommandRing
{
    internal static class MotionValidation
    {
        static void Check(bool state,string text)
        {
            if(!state)throw new InvalidOperationException(text);
        }
        static readonly Point Centre=new Point(170,170);
        static Slot[] Slots(int count)=>Enumerable.Range(0,count)
            .Select(i=>new Slot("Slot "+i, i==count-1 ? "off":"key","Ctrl+Z")).ToArray();

        static int Pixel(Drawing drawing,int x,int y)
        {
            var v=new DrawingVisual();
            using(var d=v.RenderOpen())d.DrawDrawing(drawing);
            var bmp=new RenderTargetBitmap(340,340,96,96,PixelFormats.Pbgra32);
            bmp.Render(v);
            var sample=new int[1];
            bmp.CopyPixels(new Int32Rect(x,y,1,1),sample,4,0);
            return sample[0];
        }

        internal static int Run(string output)
        {
            Directory.CreateDirectory(output);
            var log=new List<string>();
            RingWindow window=null;
            try
            {
                double start=RingSurface.TestPopAt(0), peak=RingSurface.TestPopAt(100), rest=RingSurface.TestPopAt(190);
                Check(start>.80 && start<.84 && Math.Abs(peak-RingSurface.OpeningPeak)<.00001
                    && Math.Abs(rest-1)<.00001,"bounded keyframe clock: "+start+" / "+peak+" / "+rest);
                Check(Math.Max(164.525,157.625*RingSurface.PickScale)*peak<170,"outside clipping guard");
                log.Add("Opening: "+start+" at 0ms, "+peak+" at 100ms, "+rest+" after 170ms; no clipping at max combined scale.");
                int scenarios=0;
                foreach(int n in Enumerable.Range(3,10))
                foreach(uint dpi in new uint[]{96,120,144,192})
                foreach(var origin in new[]{new PixelPoint(-1919,166),new PixelPoint(-1,1163),new PixelPoint(-800,560)})
                {
                    var work=new PixelRect(-1920,165,0,1165);
                    var bounds=Native.PositionFor(origin,work,340,dpi);
                    Check(bounds.Left>=work.Left && bounds.Right<=work.Right && bounds.Top>=work.Top && bounds.Bottom<=work.Bottom,"clamping");
                    Check(RingWindow.GestureSector(origin,origin,bounds,n)==-1,"dead zone");
                    for(int i=0;i<n;i++)
                    {
                        var p=RingSurface.Polar(RingSurface.SectorAngle(i,n),116);
                        var release=new PixelPoint(bounds.Left+(int)Math.Round(p.X*bounds.Width/340),
                            bounds.Top+(int)Math.Round(p.Y*bounds.Height/340));
                        Check(RingSurface.Hit(p,n)==i && RingWindow.GestureSector(origin,release,bounds,n)==i,"gesture geometry");
                        scenarios++;
                    }
                }
                log.Add("Gesture positions: "+scenarios+" on 3..12 sectors, 100/125/150/200% DPI, clamped and negative screen origins.");
                var slots=Slots(8);
                var s=new RingSurface(slots,true);
                var top=RingSurface.Polar(0,116);
                var unselected=s.TestPaintAt(Centre);
                int normalPixel=Pixel(unselected,170,10);
                var selected=s.TestPaintAt(top);
                Check(normalPixel!=Pixel(selected,170,10),"selected sector grows past its previous artwork on a rendered bitmap");
                Check(RingSurface.Hit(new Point(170,10),8)==-1,"selected artwork does not expand the click target");
                var art=s.TestArtwork(0,2);
                for(int i=0;i<100;i++)
                {
                    s.TestPaintAt(Centre);s.TestPaintAt(top);
                    Check(ReferenceEquals(art,s.TestArtwork(0,2)),"cached selected art");
                }
                Check(s.TestLift(0)==RingSurface.PickScale,"static reduced-motion size");
                s.TestPaintAt(RingSurface.Polar(RingSurface.SectorAngle(7,8),116));
                Check(s.TestLift(0)==1 && s.TestLift(7)==1,"disabled sector cannot grow and previous sector shrinks");
                s.SetTheme(SettingsTheme.Resolve(SettingsTheme.Amber));s.TestPaintAt(top);
                Check(!ReferenceEquals(art,s.TestArtwork(0,2)),"theme invalidation");
                art=s.TestArtwork(0,2);
                slots[0].Label="Renamed";s.UpdateSlots(slots);s.TestPaintAt(top);
                Check(!ReferenceEquals(art,s.TestArtwork(0,2)),"slot invalidation");
                s.BeginOpening(false);
                Check(!s.TestPopActive && s.TestOpeningScale==1,"reduced motion is static");
                log.Add("Rasterized highlight growth without enlarging hit target; unchanged art reused across 200 transitions; theme/label invalidation, disabled sector, static mode OK.");
                // Use the ordinary HWND, placement, Show/Activate, and choice handler; never execute a command.
                window=new RingWindow(slots,Native.Cursor(),true);
                int captured=-1;
                window.Picked=(_,index)=>captured=index;
                window.Display();
                var ui=(RingSurface)((Viewbox)window.Content).Child;
                Check(ui.TestPopActive==SystemParameters.ClientAreaAnimation,"Display respects system motion preference");
                ui.TestPaintAt(top);
                Check(ui.TestLiftRest(0)==RingSurface.PickScale,"real popup targets selected scale from first frame");
                var edge=RingSurface.Polar(0,155);
                ui.TestClick(edge,edge);
                Check(captured==0 && !window.IsVisible,"edge command is immediately actionable during entrance");
                log.Add("Real RingWindow.Display -> first-frame edge selection -> close fired exactly the intended fake command.");
                log.Add("DONE");
                return 0;
            }
            catch(Exception e){log.Add("ERROR: "+e);return 1;}
            finally
            {
                if(window!=null && window.IsVisible)window.Dismiss();
                File.WriteAllLines(Path.Combine(output,"motion-qa.log"),log);
            }
        }
    }
}
#endif