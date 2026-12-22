using Windows.UI;
namespace Oblivious;

internal sealed record Layer(string Title, string Unit, string Format, double[] Stops, int[] Colors)
{
    public Color At(double value) {
        int k=0;
        while(k<Stops.Length-2 && Stops[k+1]<value) k++;
        var p=Math.Clamp((value-Stops[k])/(Stops[k+1]-Stops[k]),0,1);
        int a=Colors[k], b=Colors[k+1];
        byte Mix(int shift)=>(byte)Math.Round(((a>>shift)&255)*(1-p)+((b>>shift)&255)*p);
        return Color.FromArgb(255,Mix(16),Mix(8),Mix(0));
    }
    public string UnitFor(bool fahrenheit)=>Unit=="°C" && fahrenheit?"°F":Unit;
    public double Convert(double v,bool fahrenheit)=>Unit=="°C" && fahrenheit?v*1.8+32:v;
    public string Number(double v,bool fahrenheit)=>double.IsFinite(v)?Convert(v,fahrenheit).ToString(Format):"—";
    public string Text(double v,bool fahrenheit)=>double.IsFinite(v)?Number(v,fahrenheit)+(Unit is "%" or "°C" ? "" : " ")+UnitFor(fahrenheit):"—";
    internal static readonly Layer[] List=[
        new("气温","°C","0.#",[-20,-10,0,5,10,20,30,40],[0x694DA2,0x535DAD,0x5388BB,0x3994A3,0x35845F,0x939849,0xE9A349,0xC44851]),
        new("逐时降水","mm","0.#",[0,0.1,0.5,2,5,15],[0xE8EDEB,0x78B8E4,0x408FDA,0x2CB081,0xEBBE44,0xE46B45]),
        new("风速","km/h","0.#",[0,5,10,15,20,25,30],[0x46528A,0x457BB1,0x348A93,0x369E75,0x9FAD44,0xE0A035,0xC54950]),
        new("云量","%","0",[0,20,40,60,80,100],[0x245179,0x376C96,0x607C9C,0x8296A7,0xA5B6CA,0xD4DBE5]),
        new("相对湿度","%","0",[0,20,40,60,80,100],[0xBA7436,0xCF9951,0x81935B,0x428F83,0x3171AF,0x5354A3]),
        new("能见度","km","0.#",[0,1,3,5,10,20,25],[0x8A4B7F,0xB85950,0xC09351,0x999B4B,0x378B74,0x427DA8,0x54599D]),
        new("海平面气压","hPa","0.#",[975,990,1005,1020,1035,1050],[0x494588,0x526AAE,0x39839D,0x438975,0xBC8D50,0xB5634A]),
        new("露点","°C","0.#",[-25,-15,-5,0,10,20,30],[0x6B568C,0x5362A7,0x3A85B9,0x329DAB,0x3A937B,0x809D5D,0xC8A344]),
        new("降雪量","cm","0.##",[0,.1,.5,1,3,5],[0x334562,0x5472A8,0x599DD1,0x89D9EE,0xC2BEEF,0xFAFBFB]),
        new("空气质量","US AQI","0",[0,50,100,150,200,300,500],[0x198464,0x66A63E,0xD8BE31,0xE38D3E,0xC24743,0x924488,0x651C3A])
    ];
}

