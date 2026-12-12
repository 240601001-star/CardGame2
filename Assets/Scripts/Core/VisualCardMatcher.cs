using System;
using System.Collections.Generic;

namespace CardGame.Core
{
    /// <summary>Experimental artwork matching, with bounded corrections around the central art crop.</summary>
    public sealed class VisualCardMatcher
    {
        public const int Columns=12,Rows=16,Length=Columns*Rows*3;
        public const float MaximumDistance=.50f,MinimumMargin=.08f;
        public sealed class Template { public int id;public float[] features; }
        public enum Rejection { None, InvalidInput, NotEnoughTemplates, LowContrast, TooDifferent, Ambiguous }
        public struct Result { public int ID,NearestID;public float Distance,Margin;public Rejection Reason;public bool Accepted=>ID>=0; }
        private readonly List<Template> templates=new List<Template>();
        // Reused by MatchImage: bounded 13-pose search, no per-observation arrays.
        private readonly float[] observation=new float[Length], distances=new float[50];
        private readonly int[][] samplingMaps=BuildSamplingMaps();
        private static int[][] BuildSamplingMaps()
        {
            var maps=new int[13][];int n=0;
            for(int y=-1;y<=1;y++)for(int x=-1;x<=1;x++)maps[n++]=SamplingMap(96,144,x*.04,y*.04,1,0);
            maps[n++]=SamplingMap(96,144,0,0,.92,0);maps[n++]=SamplingMap(96,144,0,0,1.08,0);
            maps[n++]=SamplingMap(96,144,0,0,1,-5);maps[n]=SamplingMap(96,144,0,0,1,5);
            return maps;
        }
        private static int[] SamplingMap(int width,int height,double dx,double dy,double scale,double degrees)
        {
            var map=new int[Columns*Rows*16];int at=0;
            double a=degrees*Math.PI/180,cos=Math.Cos(a),sin=Math.Sin(a),aspect=(double)width/height;
            for(int row=0;row<Rows;row++)for(int col=0;col<Columns;col++)
            for(int sy=0;sy<4;sy++)for(int sx=0;sx<4;sx++){
                double u=(.12+.76*(col+(sx+.5)/4)/Columns-.5)*scale;
                double v=(.18+.44*(row+(sy+.5)/4)/Rows-.5)*scale;
                int x=Math.Max(0,Math.Min(width-1,(int)((.5+dx+cos*u-sin*v/aspect)*width)));
                int y=Math.Max(0,Math.Min(height-1,(int)((.5+dy+sin*u*aspect+cos*v)*height)));
                map[at++]=(y*width+x)*3;
            }
            return map;
        }
        public int Count=>templates.Count;
        public void Add(int id,float[] features)
        {
            if(id<0||id>49||features==null||features.Length!=Length)throw new ArgumentException("Invalid visual template.");
            foreach(var t in templates)if(t.id==id)throw new ArgumentException("Duplicate visual ID.");
            foreach(float v in features)if(float.IsNaN(v)||float.IsInfinity(v))throw new ArgumentException("Invalid descriptor.");
            templates.Add(new Template{id=id,features=(float[])features.Clone()});
        }
        public static float[] Describe(byte[] rgb,int width,int height)
        {
            if(rgb==null||width<12||height<16||rgb.Length!=width*height*3)throw new ArgumentException("Invalid RGB card image.");
            var result=new float[Length];
            return DescribeInto(rgb,result,SamplingMap(width,height,0,0,1,0))?result:null;
        }
        private static bool DescribeInto(byte[] rgb,float[] result,int[] map)
        {
            double mean=0,squared=0;int at=0;
            for(int cell=0;cell<Columns*Rows;cell++){
                double r=0,g=0,b=0;
                for(int sample=0;sample<16;sample++){
                    int i=map[at++];r+=rgb[i];g+=rgb[i+1];b+=rgb[i+2];
                }
                r/=16;g/=16;b/=16;float lum=(float)(.299*r+.587*g+.114*b);int slot=cell*3;
                result[slot]=lum;result[slot+1]=(float)((r-g)/255*.5);result[slot+2]=(float)((b-g)/255*.5);mean+=lum;squared+=lum*lum;
            }
            int n=Columns*Rows;mean/=n;double deviation=Math.Sqrt(Math.Max(0,squared/n-mean*mean));
            if(deviation<6)return false; // Flat/covered/blank artwork is not a usable observation.
            for(int i=0;i<Length;i+=3)result[i]=(float)((result[i]-mean)/deviation);
            return true;
        }
        /// <summary>Small alignment corrections for a 96x144 RGB observation. Main-thread use only.</summary>
        public Result MatchImage(byte[] rgb)
        {
            var result=new Result{ID=-1,NearestID=-1,Distance=float.PositiveInfinity,Margin=0,Reason=Rejection.InvalidInput};
            if(rgb==null||rgb.Length!=96*144*3)return result;
            if(templates.Count<2){result.Reason=Rejection.NotEnoughTemplates;return result;}
            for(int t=0;t<templates.Count;t++)distances[t]=float.PositiveInfinity;
            foreach(var map in samplingMaps){
                if(!DescribeInto(rgb,observation,map))continue;
                for(int t=0;t<templates.Count;t++){
                    double sum=0;var reference=templates[t].features;
                    // A pose that already exceeds this ID's best score cannot improve it.
                    for(int i=0;i<Length;i++){
                        double d=observation[i]-reference[i];sum+=d*d;
                        if(sum>=distances[t])break;
                    }
                    if(sum<distances[t])distances[t]=(float)sum;
                }
            }
            float best=float.PositiveInfinity,second=float.PositiveInfinity;int id=-1;
            for(int t=0;t<templates.Count;t++){
                float distance=(float)Math.Sqrt(distances[t]/(Columns*Rows));
                if(distance<best){second=best;best=distance;id=templates[t].id;}else if(distance<second)second=distance;
            }
            return Decide(id,best,second);
        }
        private static Result Decide(int nearest,float best,float second)
        {
            var result=new Result{ID=-1,NearestID=nearest,Distance=best,Margin=nearest<0?0:second-best};
            result.Reason=nearest<0?Rejection.LowContrast:best>MaximumDistance?Rejection.TooDifferent:result.Margin<MinimumMargin?Rejection.Ambiguous:Rejection.None;
            if(result.Reason==Rejection.None)result.ID=nearest;
            return result;
        }
        public Result Match(float[] features)
        {
            var result=new Result{ID=-1,NearestID=-1,Distance=float.PositiveInfinity,Margin=0,Reason=Rejection.InvalidInput};if(features==null||features.Length!=Length)return result;
            if(templates.Count<2){result.Reason=Rejection.NotEnoughTemplates;return result;}
            foreach(float v in features)if(float.IsNaN(v)||float.IsInfinity(v))return result;
            float best=float.PositiveInfinity,second=float.PositiveInfinity;int id=-1;
            foreach(var t in templates){double sum=0;for(int i=0;i<Length;i++){double d=features[i]-t.features[i];sum+=d*d;}float distance=(float)Math.Sqrt(sum/(Columns*Rows));
                if(distance<best){second=best;best=distance;id=t.id;}else if(distance<second)second=distance;
            }
            return Decide(id,best,second);
        }
    }
}
