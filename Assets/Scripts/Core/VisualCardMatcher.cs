using System;
using System.Collections.Generic;

namespace CardGame.Core
{
    /// <summary>Experimental aligned-card artwork matching. Samples only x12–88%, y18–62% (top-down).</summary>
    public sealed class VisualCardMatcher
    {
        public const int Columns=12,Rows=16,Length=Columns*Rows*3;
        public const float MaximumDistance=.50f,MinimumMargin=.08f;
        public sealed class Template { public int id;public float[] features; }
        public struct Result { public int ID;public float Distance,Margin;public bool Accepted=>ID>=0; }
        private readonly List<Template> templates=new List<Template>();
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
            var result=new float[Length];double mean=0,squared=0;
            for(int row=0;row<Rows;row++)for(int col=0;col<Columns;col++){
                double r=0,g=0,b=0;
                for(int sy=0;sy<4;sy++)for(int sx=0;sx<4;sx++){
                    int x=Math.Min(width-1,(int)((.12+(.76*(col+(sx+.5)/4)/Columns))*width));
                    int y=Math.Min(height-1,(int)((.18+(.44*(row+(sy+.5)/4)/Rows))*height));
                    int i=(y*width+x)*3;r+=rgb[i];g+=rgb[i+1];b+=rgb[i+2];
                }
                r/=16;g/=16;b/=16;float lum=(float)(.299*r+.587*g+.114*b);int slot=(row*Columns+col)*3;
                result[slot]=lum;result[slot+1]=(float)((r-g)/255*.5);result[slot+2]=(float)((b-g)/255*.5);mean+=lum;squared+=lum*lum;
            }
            int n=Columns*Rows;mean/=n;double deviation=Math.Sqrt(Math.Max(0,squared/n-mean*mean));
            if(deviation<6)return null; // Flat/covered/blank artwork is not a usable observation.
            for(int i=0;i<Length;i+=3)result[i]=(float)((result[i]-mean)/deviation);
            return result;
        }
        public Result Match(float[] features)
        {
            var result=new Result{ID=-1,Distance=float.PositiveInfinity,Margin=0};if(features==null||features.Length!=Length||templates.Count<2)return result;
            foreach(float v in features)if(float.IsNaN(v)||float.IsInfinity(v))return result;
            float best=float.PositiveInfinity,second=float.PositiveInfinity;int id=-1;
            foreach(var t in templates){double sum=0;for(int i=0;i<Length;i++){double d=features[i]-t.features[i];sum+=d*d;}float distance=(float)Math.Sqrt(sum/(Columns*Rows));
                if(distance<best){second=best;best=distance;id=t.id;}else if(distance<second)second=distance;
            }
            result.Distance=best;result.Margin=second-best;
            if(best<=MaximumDistance&&result.Margin>=MinimumMargin)result.ID=id;
            return result;
        }
    }
}
