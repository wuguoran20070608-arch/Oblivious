using System.Numerics;
using Oblivious.Core;
using static System.MathF;

namespace Oblivious;

// Source coordinates and paths are authored per painting. Styles 4 and 5 restrict a
// wash to the tile or glazing INSIDE a traced path. No randomly generated windows.
internal static class CityLights
{
    private static readonly Vector3[] Colors=[
        new(255,184,99),new(116,208,255),new(255,76,34),new(255,78,152),new(252,148,44),
        new(250,196,118),new(252,224,171),new(58,222,204),new(212,231,255),new(166,127,255),new(255,74,148),
        new(255,187,107),new(255,96,32),new(255,184,105),new(255,218,177),new(255,38,165),
        new(255,255,255),new(255,255,255),new(255,231,171),new(59,134,255)];
    private static readonly Vector3[] TowerColours=[
        new(109,248,224),new(98,214,255),new(242,239,150),new(255,141,45),
        new(255,80,108),new(235,48,159),new(168,61,237),new(74,120,255)];
    private static Vector3 Ribbon(float t,bool violet)
    {
        if(violet)return Vector3.Lerp(new(255,119,206),new(149,60,245),Unit(t));
        float step=Unit(t)*(TowerColours.Length-1);
        int i=Math.Min(TowerColours.Length-2,(int)step);
        return Vector3.Lerp(TowerColours[i],TowerColours[i+1],step-i);
    }
    private static float Unit(float f)=>Math.Clamp(f,0,1);
    private static void Accumulate(byte[] dst,int j,Vector3 v)
    {
        // A soft shoulder preserves colour in the lit tiles.
        static byte Add(float c,float s)=>(byte)Min(255,c+s*(1-c/298));
        dst[j]=Add(dst[j],v.Z);dst[j+1]=Add(dst[j+1],v.Y);dst[j+2]=Add(dst[j+2],v.X);
    }

    internal static void Apply(byte[] dst,byte[] source,int w,int h,SurfaceData map,SceneWeather sky,CancellationToken ct)
    {
        if(map.Plan.Lamps.Length==0)return;
#if VERIFY
        if(PixelAudit.Enabled)map.LightLabels=new byte[w*h];
#endif
        float power=sky.Key=="dusk" ? (sky.Morning?.31f:.56f) : sky.Snow || sky.Rain || sky.Key=="fog" ? .78f : 1;
        int passes=sky.Illumination switch {LightQuality.Economy=>0,LightQuality.Detail=>3,_=>2};
        const int W=SurfaceData.W,H=SurfaceData.H;
        var light=new Vector3[W*H];
        // Where the foot of a lit arch is actually at the waterline, a thin,
        // reflected arc is recognisable in addition to the diffuse shimmer.
        Vector3[]? mirror=map.Plan.Lamps.Any(l=>l[0]==18) || map.Plan.ReflectionAxes is {Length:>0}
            ? new Vector3[W*H]:null;
        float[]? plane=null;
        int path=-1;
        var columns=new Vector3[W];
        // Separate source elevations. A high lamp is seen farther down in the
        // water than one at the quay. A wave can only spread it a short distance.
        int size=map.Banks.Length;
        var levels=new Vector3[size*8];
        var intervals=size==W ? columns : new Vector3[size];
        void Emit(int k,int j,int mx,int my,Vector3 value)
        {
            if(mx<(ArtFrame.Seam+.005f)*W)return;
            Accumulate(dst,j,value);
#if VERIFY
            if(map.LightLabels!=null)map.LightLabels[j/4]=1;
#endif
            light[k]=Vector3.Max(light[k],value);
            map.EmitterPixels++;
            columns[mx]+=value;
            if(plane!=null && mirror!=null)
            {
                // Reflect each traced light in its own vertical plane. The start
                // of a distant opening is not the foot of the nearer bridge.
                float u=(mx+.5f)*100/W;
                int point=5;
                while(point<plane.Length-2 && plane[point]<u)point+=2;
                float t=Unit((u-plane[point-2])/(plane[point]-plane[point-2]));
                float axis=float.Lerp(plane[point-1],plane[point+1],t)*H*.01f-.5f;
                float reach=axis-my;
                if(reach<-.5f)return;
                float reflected=axis+reach;
                float spread=2.3f+Min(9.5f,.15f*reach);
                int from=(int)Max(axis,reflected-spread*1.65f);
                int to=(int)Min(H-1,reflected+spread*1.65f);
                float gain=plane[2]*.01f;
                for(int row=Math.Max(0,from);row<=to;row++)
                {
                    float delta=(row-reflected)/spread;
                    float soft=1/(1+delta*delta*2.85f);
                    int at=row*W+mx;
                    mirror[at]=Vector3.Max(mirror[at],value*(gain*soft));
                }
                int baseRow=Math.Clamp((int)Ceiling(axis)+3,0,H-1);
                int pool=map.WaterBand?[baseRow*W+mx]??0;
                if(pool<8 && size>W)intervals[pool*W+mx]+=value*.61f;
                return;
            }
            int band=map.WaterBand?[k]??0;
            if(band>=8)return;
            int index=mx+band*W;
            int bank=map.Banks[index];
            if(my>=bank || bank>=H)return;
            if(size>W)intervals[index]+=value;
            int level=Math.Clamp((bank-my)*8/H,0,7);
            levels[level*size+index]+=value;
        }
        foreach(var line in map.Plan.Lamps)
        {
            ct.ThrowIfCancellationRequested();
            path++;
            plane=null;
            if(map.Plan.ReflectionAxes is {} axes)
                foreach(var axis in axes)if(path>=axis[0] && path<=axis[1]){plane=axis;break;}
            int type=(int)line[0];
            var rgb=Colors[type];
            // Shizhu Pagoda: warm gold on the tiles, vermilion behind each eave.
            if(type==4 && map.Plan.Code=="430112" && line[3]>60 && line[3]<68)
                rgb=new(252,69,46);
            float radius=Max(.65f,line[1]*h/2000), gain=line[2]*.01f*power;
            // Type 14 stores a sphere's apparent height as a percentage of its width.
            if(type==14)radius=Max(.65f,Abs(line[5]-line[3])*w*.005f*line[1]*.01f);
            if(type is 13 or 16 or 17 or 19)
            {
                // Diffuse floodlight on an individually outlined facade. The original
                // albedo and cavities determine the lit areas. Fall off at the perimeter.
                int n=(line.Length-3)/2;
                Span<Vector2> points=new Vector2[n];
                float xmin=w,xmax=0,ymin=h,ymax=0;
                for(int i=0;i<n;i++)
                {
                    var pt=new Vector2(line[i*2+3]*w*.01f,line[i*2+4]*h*.01f);
                    points[i]=pt;
                    xmin=Min(xmin,pt.X);xmax=Max(xmax,pt.X);ymin=Min(ymin,pt.Y);ymax=Max(ymax,pt.Y);
                }
                for(int y=(int)ymin;y<ymax && y<h;y++)
                for(int x=(int)xmin;x<xmax && x<w;x++)
                {
                    int mx=(x*W+W/2)/w,my=(y*H+H/2)/h,k=my*W+mx;
                    if(!map.LitSurface(mx,my))continue;
                    Vector2 pt=new(x+.5f,y+.5f),a=points[^1];
                    float distance=radius*radius;
                    bool inside=false;
                    foreach(var b in points)
                    {
                        var d=b-a;
                        if((a.Y>pt.Y)!=(b.Y>pt.Y) && pt.X<a.X+(pt.Y-a.Y)*d.X/d.Y)inside=!inside;
                        var delta=pt-a;
                        float t=Unit(Vector2.Dot(delta,d)/Max(.001f,d.LengthSquared()));
                        distance=Min(distance,(delta-t*d).LengthSquared());
                        a=b;
                    }
                    if(!inside)continue;
                    int j=(y*w+x)*4;
                    float r=source[j+2],g=source[j+1],blue=source[j];
                    float lum=Unit((g-29)/167)*Unit((r-blue+26)/43);
                    float edge=Unit(Sqrt(distance)/radius);
                    float tilt=Unit((y-ymin)/Max(1,ymax-ymin));
                    if(type is 16 or 17)
                    {
                        // Expose the diagonal lattice, keeping dark interstices.
                        float bar=Unit((g-93)/121);
                        float luminance=gain*(.11f+.73f*bar*bar)*edge*(2-edge);
                        if(luminance>.009f)Emit(k,j,mx,my,luminance*Ribbon(tilt,type==17));
                        continue;
                    }
                    // Cool floodlighting on the stone faces of Leshan Bridge in Pingle.
                    // Preserve blocks and mortar, leaving arch openings out of the wash.
                    float amount=type==19 ?
                        gain*(.29f+.52f*tilt)*Unit((g-27)/102)*edge*(2-edge) :
                        gain*(.17f+.33f*tilt)*lum*lum*edge*(2-edge);
                    // Jiuli Palace has dark timber instead of light painted plaster.
                    // Keep panel relief, lattice openings and the unlit gaps intact.
                    if(type==13 && map.Plan.Code=="500243")
                        amount=gain*(.17f+.21f*tilt)*Unit((g-30)/84)*Unit((r-blue+9)/32)*edge*(2-edge);
                    // Cool slate, timber and pier blocks at Zhuoshui are lit
                    // with a warm wash. Restrict the wash to their hand-traced faces.
                    if(type==13 && map.Plan.Code=="500114")
                        amount=gain*(.19f+.26f*tilt)*Unit((g-28)/(ymin>.60f*h?128:79))*edge*(2-edge);
                    if(amount>.009f)Emit(k,j,mx,my,amount*rgb);
                }
                continue;
            }
            for(int p=3;p+3<line.Length;p+=2)
            {
                float x1=line[p]*w/100, y1=line[p+1]*h/100;
                float x2=line[p+2]*w/100,y2=line[p+3]*h/100;
                float dx=x2-x1,dy=y2-y1,inv=1/Max(dx*dx+dy*dy,.001f);
                int xmin=Math.Max(0,(int)(Min(x1,x2)-radius-1)), xmax=Math.Min(w-1,(int)(Max(x1,x2)+radius+1));
                int ymin=Math.Max(0,(int)(Min(y1,y2)-radius-1)), ymax=Math.Min(h-1,(int)(Max(y1,y2)+radius+1));
                for(int y=ymin;y<=ymax;y++)
                for(int x=xmin;x<=xmax;x++)
                {
                    float px=x+.5f-x1,py=y+.5f-y1;
                    float t=Unit((px*dx+py*dy)*inv);
                    float a=px-t*dx,b=py-t*dy,dist=a*a+b*b;
                    if(dist>radius*radius+radius+.25f)continue;
                    int mx=(x*W+W/2)/w,my=(y*H+H/2)/h,k=my*W+mx;
                    if(!map.LitSurface(mx,my))continue;
                    int j=(y*w+x)*4;
                    float r=source[j+2],g=source[j+1],blue=source[j];
                    if(type!=10 && blue>r+34 && blue>177 && g>137 && type is not (1 or 7 or 8 or 9))continue;
                    float strength=Unit(radius+.5f-Sqrt(dist))*gain;
                    if(type==11)
                    {
                        // Grazing floodlight on pale masonry. Preserve relief and dark
                        // openings. Fall off across the traced surface, never a flat line.
                        float edge=Unit(1-dist/(radius*radius));
                        strength*=.57f*edge*edge*Unit((g-45)/118)*Unit((r-blue+26)/45);
                    }
                    if(type==12)
                    {
                        // An illuminated paper lantern follows the red surface inside
                        // its silhouette. Keep the original ribs and the dark top cap.
                        float nx=(2*px-dx)/Max(1,Abs(dx)),ny=py/radius;
                        float q=nx*nx+ny*ny;
                        if(q>=1)continue;
                        strength=gain*Unit(1.9f*(1-q))*Unit((r-g-2)/46)*(.28f+.63f*Unit((r-59)/121));
                    }
                    if(type==15)
                    {
                        // Coloured wash underneath the cylindrical water tank. The
                        // darker ladder, columns and braces remain in silhouette.
                        float nx=(2*px-dx)/Max(1,Abs(dx)),ny=py/radius;
                        float q=nx*nx+ny*ny;
                        if(q>=1)continue;
                        float spot=Abs(nx)-.64f;
                        strength=gain*Unit((1-q)*4)*Unit((g-39)/91)*(.33f+.48f*Unit(1-spot*spot*11-ny*ny*.7f));
                    }
                    if(type==14)
                    {
                        float nx=(2*px-dx)/Max(1,Abs(dx)),ny=py/radius;
                        float q=nx*nx+ny*ny;
                        if(q>=1)continue;
                        float behindGlass=Unit((g-61)/156);
                        strength=gain*behindGlass*behindGlass*Unit((1-q)*9)*(.38f+.32f*Sqrt(1-q));
                    }
                    if(type==10)
                    {
                        // Elliptical lantern or glass sphere. Preserve the original lattice,
                        // model the curved horizon and a diffuse fall-off towards the rim.
                        float nx=(2*px-dx)/Max(1,Abs(dx)),ny=py/radius;
                        float q=nx*nx+ny*ny;
                        if(q>=1)continue;
                        float curve=Sqrt(1-q);
                        float glass=Unit((r-g+17)/38)*Unit((blue-g+12)/36);
                        float band=Unit(1-Abs(ny+.11f*curve)*7);
                        float sparkle=Unit((g-85)/71);
                        strength=gain*Unit((1-q)*8)*(.1f+.45f*glass+.21f*band+.13f*sparkle)*(.64f+.53f*curve);
                    }
                    if(type==4)
                    {
                        strength*=Unit((r-blue-12)/54)*Unit((r-g-6)/35)*Unit((r-92)/125);
                        if(map.Plan.Code=="420111")strength*=Unit((g-104)/49)*Unit((r-155)/57);
                        else strength*=.78f;
                    }
                    if(type==5)
                    {
                        float shade=Unit((blue-r+7)/25)*Unit((g-21)/40)*Unit((179-g)/55);
                        // A dark blue wall is not an emitter. Keep just the darker panes
                        // between nearby bright vertical or horizontal framing members.
                        int xl=Math.Max(0,x-4),xr=Math.Min(w-1,x+4);
                        int yu=Math.Max(0,y-4),yd=Math.Min(h-1,y+4);
                        float l=source[(y*w+xl)*4+1],rgt=source[(y*w+xr)*4+1];
                        float up=source[(yu*w+x)*4+1],down=source[(yd*w+x)*4+1];
                        float rails=Max(Min(l,rgt),Min(up,down));
                        float panel=Unit((rails-g-4)/31)*Unit((Max(Max(up,down),Max(l,rgt))-g-9)/42);
                        strength*=shade*Unit((blue-g+7)/17)*Unit((155-g)/54)*panel;
                    }
                    if(type==2)strength*=Unit((r-g+5)/80)*Unit((r-55)/126);
                    if(type==4 || type==5)strength*=Unit((radius-Sqrt(dist))/Max(1,radius*.48f));
                    if(strength<.01f)continue;
                    Emit(k,j,mx,my,strength*rgb);
                    if(type==18 && mirror!=null)
                    {
                        int reflected=(int)Round((line[4]+line[^1])*H*.01f-1-my);
                        for(int s=-4;s<=4;s++)
                        {
                            int row=reflected+s;
                            if(row<0 || row>=H || row<=my)continue;
                            int other=row*W+mx;
                            mirror[other]=Vector3.Max(mirror[other],strength*rgb*(1-Abs(s)*.2f));
                        }
                    }
                }
            }
        }
        static Vector3 RollOff(Vector3 value,float knee)
        {
            float peak=Max(value.X,Max(value.Y,value.Z));
            return value/(knee+peak);
        }
        for(int x=0;x<W;x++)
        {
            Vector3 sum=default;
            for(int s=-4;s<=4;s++)sum+=columns[Math.Clamp(x+s,0,W-1)]*(5-Abs(s));
            var color=RollOff(sum/25,2850);
            map.Emitter[x]=Max(color.X,Max(color.Y,color.Z));
            map.Radiance[x]=color;
        }
        if(map.EmitterPixels==0)return;
        if(size>W)
        {
            for(int i=0;i<size;i++)
            {
                Vector3 sum=default;
                int x=i%W;
                for(int s=-4;s<=4;s++)sum+=intervals[i-x+Math.Clamp(x+s,0,W-1)]*(5-Abs(s));
                map.Tint[i]=RollOff(sum/25,2850);
            }
        }

        // Blur actual emissive pixels only. Exclude foreground, foliage and water from
        // the bloom pass. Reflected light has its own attenuation and occlusion.
        var scatter=new Vector3[levels.Length];
        for(int layer=0;layer<levels.Length/W;layer++)
        for(int x=0;x<W;x++)
        {
            Vector3 sum=default;
            for(int dx=-3;dx<=3;dx++)sum+=levels[layer*W+Math.Clamp(x+dx,0,W-1)]*(4-Abs(dx));
            scatter[layer*W+x]=sum/16;
        }
        var scratch=new Vector3[W*H];
        // Compute diffuse radiance in source coordinates, then feather it on
        // the water surface. Colour is never sampled across an opaque pier.
        Vector3[]? water=null;
        if(map.HasWater)
        {
            water=new Vector3[W*H];
            for(int k=0;k<scratch.Length;k++)
            {
                if(map[k]!=RegionKind.Water)continue;
                int band=map.WaterBand?[k]??0;
                if(band>=8)continue;
                int idx=band*W+k%W;
                float vertical=(k/W-map.Banks[idx])*8f/H;
                Vector3 flux=default;
                for(int depth=0;depth<8;depth++)
                {
                    float offset=(depth+.35f-vertical)*1.84f;
                    flux+=scatter[depth*size+idx]*(.035f+1/(1+offset*offset));
                }
                scratch[k]=RollOff(flux,1130);
            }
            for(int k=0;k<scratch.Length;k++)
            {
                if(map[k]!=RegionKind.Water)continue;
                int x=k%W;
                const int r=5;
                Vector3 sum=scratch[k]*(r+1);
                for(int j=1;j<=r && j<=x && map[k-j]==RegionKind.Water;j++)sum+=scratch[k-j]*(r+1-j);
                for(int j=1;j<=r && j<W-x && map[k+j]==RegionKind.Water;j++)sum+=scratch[k+j]*(r+1-j);
                water[k]=sum/((r+1)*(r+1));
            }
        }
        for(int p=0;p<passes;p++)
        {
            int r=p==0?2:p==1?5:10;
            for(int y=0;y<H;y++)
            {
                Vector3 v=default;
                for(int x=-r;x<W;x++)
                {
                    if(x+r<W)v+=light[y*W+x+r];
                    if(x-r-1>=0)v-=light[y*W+x-r-1];
                    if(x>=0)scratch[y*W+x]=v/(2*r+1);
                }
            }
            for(int x=0;x<W;x++)
            {
                Vector3 v=default;
                for(int y=-r;y<H;y++)
                {
                    if(y+r<H)v+=scratch[(y+r)*W+x];
                    if(y-r-1>=0)v-=scratch[(y-r-1)*W+x];
                    if(y>=0)light[y*W+x]=v/(2*r+1);
                }
            }
        }
        for(int y=0;y<h;y++)
        {
            if(y%24==0)ct.ThrowIfCancellationRequested();
            int my=(y*H+H/2)/h;
            float v=(float)y/h;
            float ripple=Sin(y*.78f+Cos(y*1.49f)*2.7f);
            for(int x=0;x<w;x++)
            {
                int mx=(x*W+W/2)/w,k=my*W+mx;
                var zone=map[k];
                if((zone&(RegionKind.Sky|RegionKind.Canopy|RegionKind.Foreground))!=0)continue;
                int j=(y*w+x)*4;
                if(zone==RegionKind.Water)
                {
                    if(!map.WaterInterior(mx,my))continue;
                    int band=map.WaterBand?[k]??0;
                    if(band>=8)continue;
                    int bank=map.Banks[band*W+mx];
                    float z=(my-bank)/(float)(H-bank);
                    float movement=Sin(x*.037f+y*.38f+2.9f*Sin(x*.006f-y*.92f));
                    int p=Math.Clamp(mx+(int)(ripple*(.7f+3*z)+movement*(1.1f+1.2f*z)),0,W-1);
                    // Displace both axes so highlights break into ripples rather
                    // than forming vertical beams at the ends of water polygons.
                    int py=Math.Clamp(my+(int)Round(ripple*(.61f+z)+movement*.58f),0,H-1);
                    int sample=py*W+p;
                    if(map[sample]!=RegionKind.Water)sample=k;
                    Vector3 color=water![sample];
                    Vector3 precise=mirror?[sample]??default;
                    if(color.LengthSquared()<.0001f && precise==default)continue;
                    float wave=Unit(.41f+.2f*ripple+.31f*movement+.18f*Sin(x*.07f+3*Cos(y))+.15f*Cos(y*.63f+x*.02f));
                    float glint=(7+122*wave*wave)*(1-.63f*z);
                    Vector3 value=color*glint+precise*((.105f+.57f*wave*wave)*(1-.26f*z));
                    Accumulate(dst,j,value);
#if VERIFY
                    if(map.LightLabels!=null && value.LengthSquared()>=1)map.LightLabels[j/4]=2;
#endif
                    map.ReflectionPixels++;
                }
                else if(zone==RegionKind.Ground)
                {
                    float d=Unit((1-v)*6);
                    Accumulate(dst,j,map.Radiance[mx]*((sky.Rain?34:10)*d));
                }
                else if(passes>0 && light[k].X+light[k].Y>.28f)
                {
                    Accumulate(dst,j,Vector3.Max(Vector3.Zero,light[k])*(passes>2?.56f:.44f));
#if VERIFY
                    if(map.LightLabels!=null && map.LightLabels[j/4]==0 && light[k].LengthSquared()>5)map.LightLabels[j/4]=3;
#endif
                }
            }
        }
    }
}
