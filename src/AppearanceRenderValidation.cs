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
    internal static class AppearanceRenderValidation
    {
        static void Check(bool state,string text)
        {if(!state)throw new InvalidOperationException(text);}
        static Slot[] Slots(int n)=>Enumerable.Range(0,n).Select(i=>new Slot("Slot "+i,"key","Ctrl+Z")).ToArray();
        static int[] Pixels(Drawing drawing)
        {
            var v=new DrawingVisual();
            using(var dc=v.RenderOpen())dc.DrawDrawing(drawing);
            var bmp=new RenderTargetBitmap(340,340,96,96,PixelFormats.Pbgra32);
            bmp.Render(v);
            var pix=new int[340*340]; bmp.CopyPixels(pix,340*4,0); return pix;
        }
        static int Alpha(int color)=>(int)((uint)color>>24);
        internal static int Run(string output)
        {
            Directory.CreateDirectory(output);
            var log=new List<string>();
            RingWindow win=null;
            try
            {
                var defaults=RingAppearance.Defaults();
                var style=new RingAppearance{SizePercent=80,CornerRadius=12,GapPercent=180,OpacityPercent=80};
                int negative=0,positive=0,probes=0;
                foreach(int n in Enumerable.Range(3,10))
                {
                    var s=new RingSurface(Slots(n),true);s.SetAppearance(style);
                    Check(s.TestRound>0 && s.TestRound<=15,"bounded radius "+n);
                    if(n==12)Check(s.TestRound<12,"hard limit for narrow inner corners");
                    double half=180d/n-1.4*1.8;
                    for(int i=0;i<n;i++)
                    {
                        double a=RingSurface.SectorAngle(i,n);
                        Check(s.TestShape(i).IsFrozen,"cached vector geometry");
                        var middle=RingSurface.Polar(a,107);
                        Check(s.HitAt(middle)==i && s.TestShape(i).FillContains(middle),"interior");
                        positive++;
                        foreach(int sign in new[]{-1,1})
                        {
                            Check(s.HitAt(RingSurface.Polar(a+sign*(half+.5),107))==-1,"visible gap");
                            foreach(double r in new[]{52.8,156.2})
                            {
                                var crop=RingSurface.Polar(a+sign*(half-.25),r);
                                Check(s.HitAt(crop)==-1 && !s.TestShape(i).FillContains(crop,.02,ToleranceType.Absolute),"round painted corner not hit");
                                negative++;
                            }
                            foreach(double r in new[]{57d,63,145,151})
                                foreach(double inset in new[]{.1,1d,3,7})
                                {
                                    var p=RingSurface.Polar(a+sign*(half-inset),r);
                                    probes++;bool inside=s.TestShape(i).FillContains(p,.02,ToleranceType.Absolute);
                                    Check((s.HitAt(p)==i)==inside,"rounded geometry matches input");
                                }
                        }
                    }

                    var narrow=style.Copy();narrow.GapPercent=50;narrow.CornerRadius=0;
                    s.SetAppearance(narrow);
                    var edge=RingSurface.Polar(180d/n-1.5,110);
                    Check(s.HitAt(edge)==0,"narrowed gap is interactive");
                    s.SetAppearance(style);Check(s.HitAt(edge)==-1,"widened gap is not interactive");
                    s.SetAppearance(null);Check(s.HitAt(edge)==RingSurface.Hit(edge,n),"default hit restored");
                }
                log.Add("3..12 sectors; "+positive+" sector centres, "+negative+" cropped corners plus "+probes+" near-corner probes shared by painting and hit testing; gap min/max/default.");

                var surface=new RingSurface(Slots(8),true);
                var center=new Point(170,170);
                var opaque=Pixels(surface.TestPaintAt(center));var art=surface.TestArtwork(0,0);
                var translucent=defaults.Copy();translucent.OpacityPercent=80;surface.SetAppearance(translucent);
                var thin=Pixels(surface.TestPaintAt(center));
                Check(ReferenceEquals(art,surface.TestArtwork(0,0)),"opacity reuses glyph cache");
                int bodyAlpha=Alpha(thin[95*340+170]);
                Check(Alpha(opaque[95*340+170])==255 && bodyAlpha>=203 && bodyAlpha<=206,"80% body alpha: "+bodyAlpha);
                bool fullInk=false;
                for(int y=64;y<85;y++)for(int x=140;x<201;x++)
                    if(Alpha(thin[y*340+x])>=254)fullInk=true;
                Check(fullInk,"label ink remains full-opacity");
                surface.SetAppearance(style);surface.TestPaintAt(center);
                var geo=surface.TestShape(0);
                surface.SetAppearance(style.Copy());Check(ReferenceEquals(geo,surface.TestShape(0)),"same geometry reused");
                Check(surface.RenderTransform.Value.IsIdentity,"no duplicated element scaling");
                log.Add("Pixel checks: body alpha "+bodyAlpha+"/255 at 80%, label ink >=254/255; opaque default, cache and identity element transform verified.");
                int placements=0;
                foreach(int size in new[]{80,100,150})
                foreach(uint dpi in new uint[]{96,120,144,192})
                foreach(var work in new[]{new PixelRect(-1920,165,0,1165),new PixelRect(-116,42,144,252)})
                {
                    var origin=new PixelPoint(work.Left+1,work.Top+1);
                    var bounds=Native.PositionFor(origin,work,(int)Math.Round(340*size/100d),dpi);
                    Check(bounds.Width<=work.Width && bounds.Height<=work.Height && bounds.Left>=work.Left && bounds.Right<=work.Right,
                        "clamped to small work area");
                    var a=style.Copy();a.SizePercent=size;surface.SetAppearance(a);
                    for(int i=0;i<8;i++)
                    {
                        var mid=RingSurface.Polar(RingSurface.SectorAngle(i,8),108);
                        var p=new PixelPoint(bounds.Left+(int)Math.Round(mid.X*bounds.Width/340d),bounds.Top+(int)Math.Round(mid.Y*bounds.Height/340d));
                        Check(RingWindow.GestureSector(origin,p,bounds,8,surface)==i,"gesture placement");
                        placements++;
                    }
                    Check(RingWindow.GestureSector(origin,origin,bounds,8,surface)==-1,"stationary gesture");
                }
                log.Add("Gesture positions: "+placements+" across 80/100/150%, 4 monitor DPI scales, negative and 260x210 work areas.");
                // Display through the production path without any registered hotkey or actual command dispatch.
                foreach(int size in new[]{80,150})
                {
                    var a=style.Copy();a.SizePercent=size;
                    var origin=Native.Cursor();win=new RingWindow(Slots(8),origin,true,null,0,a);
                    int chosen=-1;win.Picked=(_,i)=>chosen=i;
                    win.Display();
                    var ui=(RingSurface)((Viewbox)win.Content).Child;
                    Check(Native.GetWindowRect(win.Handle,out var actual),"real popup HWND");
                    var dpi=VisualTreeHelper.GetDpi(ui);
                    var want=Native.PositionFor(origin,Native.WorkAt(origin),(int)Math.Round(340*size/100d),(uint)Math.Round(dpi.PixelsPerInchX));
                    Check(Math.Abs(actual.Width-want.Width)<=1 && Math.Abs(actual.Height-want.Height)<=1,"real popup size "+actual.Width+" vs "+want.Width);
                    var mid=RingSurface.Polar(0,112);ui.TestClick(mid,mid);
                    Check(chosen==0 && !win.IsVisible,"real popup selection");
                    win=null;
                }
                log.Add("Real popup Display/selection/close at both size limits; no user configuration or commands touched.");
                log.Add("DONE");return 0;
            }
            catch(Exception e){log.Add("ERROR: "+e);return 1;}
            finally
            {
                if(win!=null && win.IsVisible)win.Dismiss();
                File.WriteAllLines(Path.Combine(output,"appearance-render-qa.log"),log);
            }
        }
    }
}
#endif