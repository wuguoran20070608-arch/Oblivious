using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI.Composition;
using Microsoft.Graphics.DirectX;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using System.Numerics;
using Windows.Foundation;
using Windows.UI;

namespace Oblivious;
internal readonly record struct WindGlyph(Vector2 Anchor,Vector2 Direction,double Speed,double Offset);

// One 48 x 24 texture shared by every wind marker. Only composition transforms change between forecast hours.
internal sealed class WindSprites : IDisposable
{
    readonly Canvas host;
    readonly Compositor compositor;
    readonly CompositionGraphicsDevice graphics;
    readonly CompositionDrawingSurface texture;
    readonly CompositionSurfaceBrush brush;
    readonly ContainerVisual container;
    readonly InsetClip clip;
    readonly List<SpriteVisual> nodes=[];
    readonly List<WindGlyph> glyphs=[];
    bool? dark;
    static readonly Vector2 pivot=new(20,6);
    public WindSprites(Canvas canvas){
        host=canvas;
        compositor=ElementCompositionPreview.GetElementVisual(host).Compositor;
        graphics=CanvasComposition.CreateCompositionGraphicsDevice(compositor,WeatherGraphics.Current);
        texture=graphics.CreateDrawingSurface(new Size(48,24),DirectXPixelFormat.B8G8R8A8UIntNormalized,DirectXAlphaMode.Premultiplied);
        brush=compositor.CreateSurfaceBrush(texture);
        brush.Stretch=CompositionStretch.Fill;
        container=compositor.CreateContainerVisual();
        container.RelativeSizeAdjustment=Vector2.One;
        clip=compositor.CreateInsetClip();container.Clip=clip;
        ElementCompositionPreview.SetElementChildVisual(host,container);
    }
    public void Refresh(Atlas atlas,int frame,bool isDark){
        container.IsVisible=true;
        if(dark!=isDark){
            using var draw=CanvasComposition.CreateDrawingSession(texture);
            draw.Clear(Color.FromArgb(0,0,0,0));
            Color Tone(byte a)=>isDark?Color.FromArgb(a,20,37,53):Color.FromArgb(a,255,255,255);
            for(int i=0;i<5;i++)draw.DrawLine(40-i*7,12,33-i*7,12,Tone((byte)(201-39*i)),2.4f);
            draw.DrawLine(40,12,31,6,Tone(223),2.4f);
            draw.DrawLine(40,12,31,18,Tone(223),2.4f);
            dark=isDark;
        }
        atlas.FlowField(glyphs,frame);
        while(nodes.Count<glyphs.Count){
            var sprite=compositor.CreateSpriteVisual();sprite.Size=new Vector2(24,12);
            sprite.Brush=brush;sprite.CenterPoint=new Vector3(pivot,0);
            container.Children.InsertAtTop(sprite);nodes.Add(sprite);
        }
        for(int i=0;i<nodes.Count;i++){
            var node=nodes[i];node.IsVisible=i<glyphs.Count;
            if(node.IsVisible){
                var d=glyphs[i].Direction;
                node.RotationAngle=MathF.Atan2(d.Y,d.X);
            }
        }
    }
    public void Animate(double time){
        for(int i=0;i<glyphs.Count;i++){
            var item=glyphs[i];
            float phase=(float)((time*item.Speed+item.Offset)%1);
            nodes[i].Offset=new Vector3(item.Anchor+item.Direction*(phase*58-23)-pivot,0);
            nodes[i].Opacity=Math.Clamp(MathF.Sin(phase*MathF.PI)*.88f,0,1);
        }
    }
    public void Hide(){container.IsVisible=false;}
    public void Dispose(){
        ElementCompositionPreview.SetElementChildVisual(host,null);
        container.Children.RemoveAll();
        foreach(var node in nodes)node.Dispose();
        container.Dispose();clip.Dispose();brush.Dispose();texture.Dispose();graphics.Dispose();
    }
}
