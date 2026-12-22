using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using ShapePath = Microsoft.UI.Xaml.Shapes.Path;

namespace Oblivious;

public sealed partial class MainWindow
{
    // Draw at a single 100-unit design size. No downloaded icon sheets or rasterised page fragments.
    private FrameworkElement ForecastIcon(int code,bool day,double size)
    {
        // The app's existing glyphs cover fog, ice, thunderstorms and contrast mode.
        if (Contrast || code is <0 or 45 or 48 or 56 or 57 or 66 or 67 or >=95) return LocalWeatherIcon(code,day,size);
        var canvas=new Canvas {Width=100,Height=100};
        var view=new Viewbox{Child=canvas,Width=size,Height=size,Stretch=Stretch.Uniform,VerticalAlignment=VerticalAlignment.Center};
        void Orb(double x,double y,double diameter)
        {
            if (day)
            {
                var warm=Gradient(Tint(0xF1CF56),Tint(0xE26023));
                warm.EndPoint=new Point(.7,1);
                Plot(canvas,Circle(diameter,warm),x,y);
            }
            else
            {
                var (geo,crescent)=BeginPath(new Point(62,3));
                crescent.Segments.Add(new BezierSegment{Point1=new Point(103,24),Point2=new Point(109,76),Point3=new Point(67,94)});
                crescent.Segments.Add(new BezierSegment{Point1=new Point(39,106),Point2=new Point(11,91),Point3=new Point(2,63)});
                crescent.Segments.Add(new BezierSegment{Point1=new Point(43,75),Point2=new Point(75,43),Point3=new Point(62,3)});
                crescent.IsClosed=true;
                var gold=Gradient(Tint(0xE0B657),Tint(0xEF8628),true);
                gold.GradientStops.Insert(1,new GradientStop{Color=Tint(0xEDBA4B),Offset=.55});
                Plot(canvas,new ShapePath{Data=geo,Width=diameter,Height=diameter,Stretch=Stretch.Fill,Fill=gold},x,y);
            }
        }
        void Cloud(double x,double y,double w)
        {
            var layer=new Canvas{Width=100, Height=62};
            LinearGradientBrush CloudFill(int top,int bottom)
            {
                var fill=Gradient(Tint(top),Tint(bottom),true);
                fill.GradientStops.Insert(1,new GradientStop{Offset=.64,Color=Tint(0xE6F1FF)});
                return fill;
            }
            Plot(layer,Circle(57,CloudFill(0x82A4DB,0x89ADE5)),18,0);
            Plot(layer,Circle(45,CloudFill(0x7C9DDB,0xACCAF6)),55,16);
            var (geo,path)=BeginPath(new Point(19,62));
            void CurveTo(double ax,double ay,double bx,double by,double cx,double cy)=>
                path.Segments.Add(new BezierSegment{Point1=new Point(ax,ay),Point2=new Point(bx,by),Point3=new Point(cx,cy)});
            CurveTo(-8,62,-6,25,19,25);
            CurveTo(31,24,36,28,42,35);
            CurveTo(54,28,62,33,67,36);
            CurveTo(83,28,100,33,99,43);
            CurveTo(99,53,91,62,80,62);
            path.IsClosed=true;
            layer.Children.Add(new ShapePath{Data=geo,Fill=CloudFill(0xA6BFEA,0x89A8E1)});
            Plot(canvas,new Viewbox{Child=layer,Width=w,Height=w*.62},x,y);
        }
        if (code==0)
            Orb(day?11:8,day?11:8,day?78:84);
        else if (code==1)
        {
            Orb(day?4:14,10,78);
            if (day) Cloud(35,39,54);
            else Cloud(5,9,57);
        }
        else if (code==2)
        {
            Orb(45,14,47);
            Cloud(5,31,91);
        }
        else if (code==3) Cloud(3,21,94);
        else
        {
            bool shower=code is >=80 and <=86, snow=code is >=71 and <=77 or 85 or 86;
            if(shower)Orb(50,3,46);
            Cloud(3,shower?17:7,92);
            int n=code is 51 or 61 or 71 or 80 or 85 ? 1 : code is 53 or 63 or 73 or 81 ? 2 : 3;
            for (int i=0;i<n;i++)
            {
                double x=50+(i-(n-1)*.5)*26+(n==1?12:0),y=i%2==0?66:60;
                if(snow)
                {
                    for(int j=0;j<3;j++)
                    {
                        double dx=Math.Cos(j*Math.PI/3)*10,dy=Math.Sin(j*Math.PI/3)*10;
                        AddLine(canvas,x-dx,y+12-dy,x+dx,y+12+dy,Ink(0x6DBEFB),4);
                    }
                }
                else
                {
                    var drop=Droplet(n==1?36:29,Gradient(Tint(0x89C0FF),Tint(0x2160EE),true));
                    drop.RenderTransformOrigin=new Point(.5,.5);
                    drop.RenderTransform=new RotateTransform{Angle=-22};
                    Plot(canvas,drop,x-drop.Width*.5,y-6);
                }
            }
        }
        return view;
    }
}
