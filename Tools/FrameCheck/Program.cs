using System.Security.Cryptography;
using System.Globalization;
CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
const int W=1132,H=480,Fps=24;
var regions=new (string key,int x,int y,int w,int h)[]{
    ("canopy",900,0,100,130),("lake",335,328,255,65),("flowers",260,412,350,68),
    ("traveler",607,205,115,232),("upper-body",621,215,96,135),("readout",23,200,159,77)};
var changed=regions.Select(x=>new List<double>()).ToArray();
var hashes=regions.Select(x=>new HashSet<string>()).ToArray();
using var raw=File.OpenRead(args[0]);
byte[] current=new byte[W*H*4],previous=new byte[current.Length],lastSecond=new byte[current.Length];
int n=(int)(raw.Length/current.Length),doubles=0,run=0,longest=0;
var real=new HashSet<string>();
var counts=new int[n/Fps];
for(int j=0;j<n;j++)
{
    raw.ReadExactly(current);
    if(j>0 && current.AsSpan().SequenceEqual(previous)) {doubles++;run++;longest=Math.Max(longest,run);}
    else {run=0;counts[j/Fps]++;}
    if(j%Fps==0)
    {
        real.Add(Convert.ToHexString(SHA256.HashData(current)));
        for(int z=0;z<regions.Length;z++)
        {
            var reg=regions[z];
            int count=0;
            using var block=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            for(int y=reg.y;y<reg.y+reg.h;y++)
            {
                block.AppendData(current,4*(y*W+reg.x),reg.w*4);
                for(int x=reg.x;x<reg.x+reg.w;x++)
                {
                    int k=4*(y*W+x);
                    int err=Math.Max(Math.Abs(current[k]-lastSecond[k]),Math.Max(Math.Abs(current[k+1]-lastSecond[k+1]),Math.Abs(current[k+2]-lastSecond[k+2])));
                    if(err>=8)count++;
                }
            }
            if(j>0)changed[z].Add(100d*count/reg.w/reg.h);
            hashes[z].Add(Convert.ToHexString(block.GetHashAndReset()));
        }
        current.CopyTo(lastSecond,0);
    }
    (current,previous)=(previous,current);
}
Console.WriteLine($"width={W}, height={H}, fps={Fps}, n={n}, distinct seconds={real.Count}, adjacent duplicates={doubles}, longest duplicate run={longest}, min fresh frames/s={counts.Min()}");
for(int z=0;z<regions.Length;z++)
{
    var values=changed[z].Order().ToArray();
    Console.WriteLine($"{regions[z]}: distinct samples={hashes[z].Count}, changed RGB >=8 between 1s samples (percent): min={values.Min():F3}, median={values[values.Length/2]:F3}, max={values.Max():F3}");
    if(z<5 && hashes[z].Count!=n/Fps)Environment.ExitCode=1;
}
