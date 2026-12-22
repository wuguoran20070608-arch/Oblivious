using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Oblivious.Core;
namespace Oblivious;
public sealed partial class TrendView
{
    double LeftAxis=>TrendPlot.Left(metric,Stage.ActualWidth<600);
    double Step=>(Stage.ActualWidth-LeftAxis-TrendPlot.Right)/Math.Max(1,spec.Dots.Length-1);
    int Closest(double x)=>spec==null?-1:Math.Clamp((int)Math.Round((x-LeftAxis)/Math.Max(.001,Step)),0,spec.Dots.Length-1);
    void Clear(){
        pinned=false;cursor=-1;Overlay.Children.Clear();OpenHour.Visibility=Visibility.Collapsed;
    }
    void Inspect(int i){
        if(spec==null||i<0||i>=spec.Dots.Length||i==cursor)return;
        cursor=i;Overlay.Children.Clear();
        double x=LeftAxis+Step*i,h=Stage.ActualHeight;
        var d=spec.Dots[i];
        OpenHour.Visibility=Show(pinned && CanOpen?.Invoke(d.Date)==true);
        void Put(FrameworkElement el,double left,double top){
            Canvas.SetLeft(el,left);Canvas.SetTop(el,top);Overlay.Children.Add(el);
        }
        Put(new Line{X1=0,X2=0,Y1=0,Y2=h-36,Stroke=palette?.Text??Ink(light?0x203351:0xFFFFFF,195),StrokeThickness=1,StrokeDashArray=new DoubleCollection{3,3}},x,0);
        var stack=new StackPanel{Spacing=3};var words=new List<string>();
        var title=$"{d.Date:yyyy年M月d日}   ·   {data.Origin(d.Date)}";words.Add(title);
        stack.Children.Add(Text(title,12.5,palette?.Text??Ink(0xFFFFFF),true));
        void Reading(string name,double? v,int color,string trailing="",bool mark=true){
            if(v is not double num)return;
            if(mark&&TrendPlot.PixelY(spec,h,num) is double y)
                Put(new Ellipse{Height=7,Width=7,Fill=palette?.Link??Ink(color),Stroke=palette?.Text??Ink(0xFFFFFF),StrokeThickness=1},x-3.5,y-3.5);
            string value=name+"   "+num.ToString("0.##")+Unit+trailing;words.Add(value);
            var row=Flow(6);row.Children.Add(new Ellipse{Width=6,Height=6,Fill=palette?.Link??Ink(color)});
            row.Children.Add(Text(value,12,palette?.Text??Ink(0xF6FAFF)));stack.Children.Add(row);
        }
        if(upper&&(!d.Future||future))Reading(metric switch{0=>"最高温",1=>total?"累计量":"逐日量",2=>"日均湿度",_=>"日均风速"},d.Upper,accents[metric],
            metric==3&&d.Direction!=null?"  "+d.Direction+"风":"");
        if(average)Reading(metric==0?"常年最高温":total?"常年累计":"常年平均",d.AvgUpper,0xFFFFFF);
        if(metric==0&&lower&&(!d.Future||future))Reading("最低温",d.Lower,0x257AFF);
        if(metric==0&&average)Reading("常年最低温",d.AvgLower,0xFFFFFF);
        if(spec.Band){Reading("常年范围上界",d.P90,0xC2C8D5,"",false);Reading("常年范围下界",d.P10,0xC2C8D5,"",false);}
        if(words.Count==1)stack.Children.Add(Text("当前日期无可见数据",12,palette?.Text??Ink(0xCED7EE)));
        var tip=new Border{Child=stack,Background=palette?.Surface??Ink(0x080B12,245),CornerRadius=new(6),
            BorderBrush=palette?.Text,BorderThickness=new(contrast?1:0),Padding=new(12,9,12,10)};
        tip.Measure(new Size(Math.Min(Math.Max(Stage.ActualWidth-12,1),310*scale),h));
        double width=tip.DesiredSize.Width;
        Put(tip,Math.Clamp(x+12+width>Stage.ActualWidth-5?x-width-12:x+12,4,Math.Max(5,Stage.ActualWidth-width-5)),
            Math.Max(8,(h-36-tip.DesiredSize.Height)*.48));
        AutomationProperties.SetName(Stage,string.Join("，",words));
    }
}
