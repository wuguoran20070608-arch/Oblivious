namespace Oblivious.Core;

internal static class WindowsMotion
{
    // Evaluate the Windows point-to-point easing curve at an elapsed time.
    // Time is the x coordinate of the cubic, not the curve's parameter.
    public static float PointToPoint(float progress)
    {
        if(progress<=0)return 0;
        if(progress>=1)return 1;
        float lo=0,hi=1;
        for(int i=0;i<16;i++)
        {
            float p=(lo+hi)*.5f,q=1-p;
            float x=1.65f*q*q*p+p*p*p;
            if(x<progress)lo=p;else hi=p;
        }
        float t=.5f*(lo+hi),s=1-t;
        return 1.65f*s*s*t+3*s*t*t+t*t*t;
    }
}
