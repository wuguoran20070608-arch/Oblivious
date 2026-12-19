namespace Oblivious.Core;

/// <summary>Independent, continuously generated stereo ambience. No files, microphone or remote assets.</summary>
public sealed class NatureAudio
{
    public const int Rate=24000;
    private const double Tau=Math.Tau;
    private readonly Random rng;
    private double low,medium,high,air,other,otherLow,otherHigh;
    private double wind,rain,daylight,clock,master;
    private double voiceStart=.85,voicePitch=1770,pan=.6,phrase=.83,pace=1;
    private double lastDrop,dripPitch,dripPan,dripLevel;
    private int pattern;
    public NatureAudio(int seed=157207) => rng=new Random(seed);
    private double Random01()=>rng.NextDouble();
    public void Render(Span<short> interleaved,SceneWeather weather,bool audible)
    {
        if (interleaved.Length%2!=0) throw new ArgumentException("Stereo samples required.");
        var breeze=double.IsFinite(weather.Speed) ? Math.Clamp(weather.Speed/52,0,1) : 0;
        double windTarget=.022+.092*breeze;
        double rainTarget=weather.Rain ? .075*weather.RainAmount : 0;
        bool birds=weather.Birds && weather.Temperature>=5;
        double birdTarget=birds ? .048 : 0;
        for(int i=0;i<interleaved.Length;i+=2)
        {
            const double step=1d/Rate;
            clock+=step;
            master+=((audible?1:0)-master)*(audible?.00013:.0032);
            if (!audible && master<.00003) master=0;
            wind+=(windTarget-wind)*.000056;
            rain+=(rainTarget-rain)*.000136;
            daylight+=(birdTarget-daylight)*.00017;
            // A shared low band plus diffuse foliage/air in two separate channels.
            double a=2*Random01()-1,b=2*Random01()-1;
            low+=.016*(a-low); medium+=.042*(a-medium); high+=.206*(a-high);
            air+=.68*(a-air);
            otherLow+=.018*(b-otherLow); other+=.071*(b-other); otherHigh+=.5*(b-otherHigh);
            double swell=.77+.13*Math.Sin(clock*1.51)+.16*Math.Sin(.746*clock+.43)+.08*Math.Sin(3.2*clock+.05);
            double gust=wind*swell;
            double shared=(low*2.7+otherLow*1.85)*gust;
            double l=shared+gust*(medium+.12*high)+rain*(.66*air+.49*medium+.13*a);
            double r=shared+gust*(other+.1*otherHigh)+rain*(.7*otherHigh+.46*other+.14*b);
            if (rain>1e-5)
            {
                if (Random01()<.00085)
                {
                    lastDrop=clock;dripPitch=475+Random01()*1200;
                    dripPan=Random01();dripLevel=.24+.51*Random01();
                }
                double t=clock-lastDrop;
                if (t<.06)
                {
                    double drop=rain*dripLevel*(1-Math.Exp(-3000*t))*Math.Exp(-136*t)*
                        Math.Sin(Tau*dripPitch*(t+5*t*t));
                    l+=(1-dripPan)*drop; r+=dripPan*drop;
                }
            }
            if(clock>=voiceStart+phrase)
            {
                voiceStart=clock+2.2+Random01()*6.4;
                voicePitch=1550+Random01()*970;
                pace=.78+Random01()*.39;
                pan=.1+Random01()*.8;
                pattern=rng.Next(3);
                phrase=(pattern==0?.82:pattern==1?1.09:.6)/pace;
            }
            double pos=(clock-voiceStart)*pace;
            if (pos>=0 && daylight>1e-6)
            {
                double note=pattern switch {
                    0=>Chirp(pos,.14,1,560,16)+.79*Chirp(pos-.17,.1,1.21,-320,12)+.65*Chirp(pos-.42,.3,1.13,-510,31),
                    1=>.68*Chirp(pos,.28,.89,820,14)+Chirp(pos-.38,.23,1.25,-790,22)+.56*Chirp(pos-.78,.2,1,370,19),
                    _=>.66*Chirp(pos,.13,.88,260,23)+Chirp(pos-.19,.13,1,700,21)+.75*Chirp(pos-.36,.16,1.18,-500,18)
                };
                l+=daylight*(1-.63*pan)*note;r+=daylight*(.37+.63*pan)*note;
            }
            interleaved[i]=(short)(Math.Clamp(l*master,-.42,.42)*32767);
            interleaved[i+1]=(short)(Math.Clamp(r*master,-.42,.42)*32767);
        }
    }
    private double Chirp(double t,double length,double pitch,double slide,double vibrato)
    {
        if(t<0 || t>length) return 0;
        double u=t/length,env=Math.Sin(Math.PI*u);
        double phase=Tau*(voicePitch*pitch*t+.5*slide*t*u+Math.Sin(Tau*vibrato*t)*.173);
        return env*env*(Math.Sin(phase)+.115*Math.Sin(phase*2));
    }
}
