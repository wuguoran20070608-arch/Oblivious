using System.Globalization;
using System.Text.Json;

namespace Oblivious.Core;

internal sealed record MapPoint(double Lon,double Lat,string Name);
internal sealed record MapSample(double lon,double lat,string name,float[][] data);
internal sealed class MapRegion
{
    private const string Towns="towns.json";
    private static string Folder=>Path.Combine(AppContext.BaseDirectory,"Assets","Atlas");
    private static readonly Lazy<MapPoint[]> WorldPlaces=new(()=>{
        using var f=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Folder,Towns)));
        return f.RootElement.EnumerateArray().Select(p=>new MapPoint(p[0].GetDouble(),p[1].GetDouble(),p[2].GetString()??"")).ToArray();
    });
    internal const int Nx=9,Ny=7;
    internal readonly City City;
    internal readonly string Zone;
    internal readonly double X,Y;
    internal const double HalfW=1.02, HalfH=.84;
    internal readonly MapPoint[] Labels;
    internal readonly MapPoint[] Points;
    internal readonly List<int[][]> Districts=[];
    internal bool HasDetailed=>Math.Abs(Wrap(X-114.32))<1.9 && Math.Abs(Y-Mercator(30.58))<1.6;
    internal static double Mercator(double lat)=>Math.Asinh(Math.Tan(Math.Clamp(lat,-85.05,85.05)*Math.PI/180))*180/Math.PI;
    internal static double Latitude(double y)=>Math.Atan(Math.Sinh(y*Math.PI/180))*180/Math.PI;
    internal static double Wrap(double lon)=>lon-360*Math.Floor((lon+180)/360);
    internal double West=>X-HalfW;
    internal double North=>Y+HalfH;
    internal double South=>Y-HalfH;
    internal double East=>X+HalfW;
    internal bool Contains(double lon,double lat)=>Math.Abs(Wrap(lon-X))<=HalfW && Math.Abs(Mercator(lat)-Y)<=HalfH;
    public MapRegion(City city,string zone)
    {
        City=city; Zone=zone;
        if(!double.IsFinite(city.Longitude)||!double.IsFinite(city.Latitude)||Math.Abs(city.Latitude)>84.9)
            throw new ArgumentOutOfRangeException(nameof(city),"当前投影暂未覆盖极区");
        X=city.Longitude;Y=Mercator(city.Latitude);
        var labels=new List<MapPoint>{new(X,city.Latitude,city.Name.Split('·').Last().Trim())};
        foreach(var area in PlaceIndex.Boundaries.Values) {
            if(Math.Abs(Wrap(area.Lon-X))>2.7 || Math.Abs(Mercator(area.Lat)-Y)>2.4)continue;
            Districts.Add(area.Rings);
            if(!Contains(area.Lon,area.Lat) || labels.Count>=22)continue;
            if(labels.Any(q=>Math.Abs(q.Lon-area.Lon)<.005 && Math.Abs(q.Lat-area.Lat)<.005))continue;
            labels.Add(new(area.Lon,area.Lat,area.Name));
        }
        if(labels.Count<10){
            foreach(var town in WorldPlaces.Value){
                if(!Contains(town.Lon,town.Lat) || labels.Any(q=>Math.Abs(q.Lon-town.Lon)<.08 && Math.Abs(q.Lat-town.Lat)<.08))continue;
                labels.Add(town);
                if(labels.Count>=14)break;
            }
        }
        Labels=labels.ToArray();
        var all=labels.ToList();
        for(int j=0;j<Ny;j++)for(int i=0;i<Nx;i++)
            all.Add(new(Wrap(West+2*HalfW*i/(Nx-1)),Latitude(South+2*HalfH*j/(Ny-1)),""));
        Points=all.ToArray();
    }

    private sealed record Bounds(int Kind,int MinX,int MinY,int MaxX,int MaxY,int Offset,int Count);
    private static readonly Lazy<Bounds[]> DirectoryIndex=new(()=>{
        using var reader=new BinaryReader(File.OpenRead(Path.Combine(Folder,"atlas.ne")));
        if(reader.ReadInt32()!=0x3433454e)throw new InvalidDataException("底图索引损坏");
        int n=reader.ReadInt32();
        if(n is <1 or >500000)throw new InvalidDataException();
        var sections=new Bounds[n];
        for(int i=0;i<n;i++)sections[i]=new(reader.ReadInt32(),reader.ReadInt32(),reader.ReadInt32(),reader.ReadInt32(),reader.ReadInt32(),reader.ReadInt32(),reader.ReadInt32());
        return sections;
    });
    // Trim global lines before constructing GPU paths. Entire continental coastlines can share
    // one large bounding box. Reprojecting that box alone can take seconds at a local zoom.
    private IEnumerable<int[][]> Clip(int[] packed,bool polygon)
    {
        const int margin=1000;
        int l=(int)(West*1e5)-margin,r=(int)(East*1e5)+margin;
        int b=(int)(Latitude(South)*1e5)-margin,t=(int)(Latitude(North)*1e5)+margin;
        int XAt(int i){
            int x=packed[i];double offset=x-X*1e5;
            return offset>18000000?x-36000000:offset< -18000000?x+36000000:x;
        }
        if(polygon){
            var path=new List<(double x,double y)>(packed.Length/2);
            for(int i=0;i<packed.Length;i+=2)path.Add((XAt(i),packed[i+1]));
            foreach(var (cut,vertical,low) in new[]{(l,true,true),(r,true,false),(b,false,true),(t,false,false)}){
                if(path.Count<3)yield break;
                var next=new List<(double x,double y)>();
                double Dist((double x,double y) p)=>(low?1:-1)*((vertical?p.x:p.y)-cut);
                var prev=path[^1];var d0=Dist(prev);
                foreach(var point in path){
                    double d1=Dist(point);
                    if((d0>=0)!=(d1>=0)){
                        var u=d0/(d0-d1);
                        next.Add((prev.x+(point.x-prev.x)*u,prev.y+(point.y-prev.y)*u));
                    }
                    if(d1>=0)next.Add(point);
                    prev=point;d0=d1;
                }
                path=next;
            }
            if(path.Count>=3)yield return [path.SelectMany(q=>new[]{(int)Math.Round(q.x),(int)Math.Round(q.y)}).ToArray()];
            yield break;
        }
        var line=new List<int>();
        for(int i=2;i<packed.Length;i+=2){
            int x=XAt(i-2),y=packed[i-1],xx=XAt(i),yy=packed[i+1];
            int dx=xx-x,dy=yy-y;
            double a=0,z=1;
            bool Cut(int step,int limit){
                if(step==0)return limit>=0;
                double frac=limit/(double)step;
                if(step<0)a=Math.Max(a,frac);
                else z=Math.Min(z,frac);
                return a<=z;
            }
            if(Math.Abs(dx)>18000000||!Cut(-dx,x-l)||!Cut(dx,r-x)||!Cut(-dy,y-b)||!Cut(dy,t-y))continue;
            int startX=x+(int)Math.Round(a*dx),startY=y+(int)Math.Round(a*dy);
            int endX=x+(int)Math.Round(z*dx),endY=y+(int)Math.Round(z*dy);
            if(line.Count!=0 && (line[^2]!=startX||line[^1]!=startY)){
                if(line.Count>=4)yield return [line.ToArray()];
                line.Clear();
            }
            if(line.Count==0){line.Add(startX);line.Add(startY);}
            if(startX!=endX || startY!=endY){line.Add(endX);line.Add(endY);}
        }
        if(line.Count>=4)yield return [line.ToArray()];
    }
    public Dictionary<string,int[][][]> ReadVectors()
    {
        Dictionary<string,int[][][]> lines=new();
        if(HasDetailed){
            using var f=File.OpenRead(Path.Combine(Folder,"wuhan-osm.json"));
            lines=JsonSerializer.Deserialize<Dictionary<string,int[][][]>>(f)??throw new InvalidDataException();
        }
        string[] names=["coast","lake","stream","city","road","express"];
        var layers=names.Select(_=>new List<int[][]>()).ToArray();
        var directory=DirectoryIndex.Value;
        int offset=8+28*directory.Length;
        double west=West*1e5,east=East*1e5,south=Latitude(South)*1e5,north=Latitude(North)*1e5;
        using var reader=new BinaryReader(File.OpenRead(Path.Combine(Folder,"atlas.ne")));
        foreach(var row in directory){
            if(row.MaxY<south||row.MinY>north)continue;
            if(row.MinX>east && row.MinX-36000000>east || row.MaxX<west && row.MaxX+36000000<west)continue;
            if(row.MinX>east || row.MaxX<west){
                if(!(west< -18000000 && row.MaxX-36000000>=west || east>18000000 && row.MinX+36000000<=east))continue;
            }
            if(row.Kind<0 || row.Kind>=layers.Length || row.Count is <2 or >500000 || row.Offset<0 ||
                offset+(long)row.Offset+row.Count*8L>reader.BaseStream.Length)throw new InvalidDataException();
            reader.BaseStream.Position=offset+row.Offset;
            var points=new int[row.Count*2];
            for(int i=0;i<points.Length;i++)points[i]=reader.ReadInt32();
            layers[row.Kind].AddRange(Clip(points,row.Kind is 1 or 3));
        }
        for(int i=0;i<names.Length;i++)if(layers[i].Count>0)lines[names[i]]=layers[i].ToArray();
        return lines;
    }
}

internal sealed class RegionalForecast
{
    public const int Bearing=10;
    public const int Snow=8;
    public const int Air=9;
    public readonly MapRegion Region;
    public readonly Dictionary<string,int[][][]> Lines;
    public readonly DateTime[] Times;
    public readonly long[] Epochs;
    public readonly MapSample[] Cities;
    private readonly MapSample[] points;
    public readonly int Initial;
    public readonly DateTimeOffset Captured;
    public readonly bool Stale;
    public bool AirReady {get;private set;}
    public bool AirStale {get;private set;}
    public int LastAir {get;private set;}
    public RegionalForecast(MapRegion region,Dictionary<string,int[][][]> lines,long[] utc,MapSample[] samples,long now,
        DateTimeOffset captured,bool stale)
    {
        if(utc.Length<1||samples.Length!=region.Points.Length || samples.Any(s=>s.data.Length!=11||s.data.Any(v=>v.Length!=utc.Length))||
            utc.Skip(1).Where((v,i)=>v<=utc[i]).Any())throw new InvalidDataException("地图时序不完整");
        Region=region;Lines=lines;Epochs=utc;Captured=captured;Stale=stale;
        if(!TimeZoneInfo.TryFindSystemTimeZoneById(region.Zone,out var tz))throw new InvalidDataException("城市时区不可用");
        Times=utc.Select(t=>TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeSeconds(t),tz).DateTime).ToArray();
        Initial=Math.Max(0,Array.FindLastIndex(utc,t=>t<=now));
        points=samples;
        Cities=points[..region.Labels.Length];
    }
    public void SetAir(float[][] values,bool stale)
    {
        if(values.Length!=points.Length||values.Any(x=>x.Length!=Times.Length))throw new InvalidDataException();
        for(int i=0;i<points.Length;i++)points[i].data[Air]=values[i];
        LastAir=Array.FindLastIndex(values[0],float.IsFinite);
        AirReady=LastAir>=0; AirStale=stale;
    }
    public double Value(double lon,double lat,int layer,int frame)
    {
        if(frame<0 || frame>=Times.Length || layer<0 || layer>Bearing)return double.NaN;
        const int width=MapRegion.Nx, height=MapRegion.Ny;
        double x=(MapRegion.Wrap(lon-Region.X)+MapRegion.HalfW)*(width-1)/(2*MapRegion.HalfW);
        double y=(MapRegion.Mercator(lat)-Region.South)*(height-1)/(2*MapRegion.HalfH);
        if(x<-.0001 || x>width-1+.0001 || y<-.0001 || y>height-1+.0001)return double.NaN;
        x=Math.Clamp(x,0,width-1);y=Math.Clamp(y,0,height-1);
        int i=Math.Min(width-2,(int)x),j=Math.Min(height-2,(int)y),a=Cities.Length+i+width*j;
        double u=x-i,v=y-j;
        static double Blend(double t,double lo,double hi)=>t<1e-7?lo:t>1-1e-7?hi:(1-t)*lo+t*hi;
        double Mean(double sw,double se,double nw,double ne)=>Blend(v,Blend(u,sw,se),Blend(u,nw,ne));
        double D(int q)=>points[a+q].data[layer][frame];
        if(layer!=Bearing)return Mean(D(0),D(1),D(width),D(width+1));
        double Vector(int q,bool north)=>points[a+q].data[2][frame]*Math.Cos((D(q)-(north?0:90))*Math.PI/180);
        double Component(bool n)=>Mean(Vector(0,n),Vector(1,n),Vector(width,n),Vector(width+1,n));
        return (Math.Atan2(Component(false),Component(true))*180/Math.PI+360)%360;
    }
    public MapSample Pin(double lon,double lat)
    {
        var values=Enumerable.Range(0,11).Select(k=>Enumerable.Range(0,Times.Length).Select(f=>(float)Value(lon,lat,k,f)).ToArray()).ToArray();
        return new(MapRegion.Wrap(lon),lat,"地图选点",values);
    }
}
