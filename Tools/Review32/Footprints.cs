internal static class Footprints
{
    // Measure the span swept by both soles in source-image coordinates, independently of the floor polygons.
    // An operator must still check this span against the original painting.
    public static void Run(string csv)
    {
        using var writer=new StreamWriter(File.Open(csv,FileMode.CreateNew,FileAccess.Write));
        using var skipped=new StreamWriter(File.Open(Path.ChangeExtension(csv,"omissions.csv"),FileMode.CreateNew,FileAccess.Write));
        skipped.WriteLine("code,width,height,readings,header");
        writer.WriteLine("code,strip,x0,x1,y,xmin,xmax,min_person,max_person,positions");
        int count=0,poses=0,hidden=0;
        float[] readings=[205,233,255,277,302,354];
        foreach(var scene in Oblivious.Core.PlaceIndex.All.OrderBy(s=>s.Code))
        {
            var plan=scene.Plan??throw new InvalidDataException("No plan "+scene.Code);
            var landing=plan.Contacts;
            if(landing.Length==0)continue;
            count++;
            var min=landing.Select(_=>100f).ToArray();var max=landing.Select(_=>0f).ToArray();
            var shortFigure=landing.Select(_=>1000f).ToArray();var tallFigure=landing.Select(_=>0f).ToArray();
            var hits=new int[landing.Length];
            foreach(int w in Enumerable.Range(0,64).Select(i=>400+32*i).Concat([384,472,500,595,607,645,672,720,753,815,851,912,960,1060,1132,1180,1280,1440,1650,1760,1920,2400,3000,3600]).Distinct())
            {
                int limit=Math.Min(570,(int)(w*.42f+105));
                for(int h=222;h<=limit;h+=2)
                {
                    var view=Oblivious.Core.ArtFrame.Fit(w,h,scene);
                    foreach(float head in readings)
                    {
                        if(head>w*.55f)continue;
                        var pose=view.Stand(plan,w,h,head,53);
                        if(pose.Size<=0)
                        {
                            skipped.WriteLine($"{scene.Code},{w},{h},{head},53");
                            hidden++;
                            continue;
                        }
                        float x0=100*view.U(pose.X-pose.Size*.14f),x1=100*view.U(pose.X+pose.Size*.16f);
                        float y=100*view.V(pose.Y);
                        int id=-1;
                        for(int i=0;i<landing.Length;i++)
                            if(Math.Abs(landing[i][2]-y)<.001f && landing[i][0]<=x0+.002f && landing[i][1]>=x1-.002f){id=i;break;}
                        if(id<0)throw new InvalidDataException($"No landing {scene.Code} {w}/{h} {x0:F2} {x1:F2} {y:F2}");
                        for(int j=0;j<=12;j++)
                        {
                            float x=float.Lerp(x0,x1,j/12f);
                            if(!Oblivious.Core.StagePlan.Inside(plan.Floor,x,y) || Oblivious.Core.StagePlan.Inside(plan.Water,x,y) ||
                                Oblivious.Core.StagePlan.Inside(plan.Front??[],x,y) || Oblivious.Core.StagePlan.Inside(plan.Barrier??[],x,y))
                                throw new InvalidDataException($"Invalid ground {scene.Code} {w}/{h} {x:F2} {y:F2}");
                        }
                        min[id]=Math.Min(min[id],x0);max[id]=Math.Max(max[id],x1);
                        shortFigure[id]=Math.Min(shortFigure[id],pose.Size);tallFigure[id]=Math.Max(tallFigure[id],pose.Size);
                        poses++;hits[id]++;
                    }
                }
            }
            for(int k=0;k<landing.Length;k++)
            {
                var s=landing[k];
                var extent=hits[k]==0?",,,":$"{min[k]:F3},{max[k]:F3},{shortFigure[k]:F2},{tallFigure[k]:F2}";
                writer.WriteLine($"{scene.Code},{k},{s[0]},{s[1]},{s[2]},{extent},{hits[k]}");
            }
        }
        Console.WriteLine($"PASS {count} visible locations, {poses} projected landing spans, {hidden} samples with no landing");
    }
}
