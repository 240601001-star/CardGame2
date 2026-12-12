using CardGame.Core;
using UnityEngine;

namespace CardGame.UI
{
    public static class VisualCardSampler
    {
        public static byte[] Sample(Color32[] pixels,int width,int height,bool mirrored,int rotation,float aspect,bool horizontalFlip=false)
        {
            var rgb=new byte[96*144*3];return TrySample(pixels,width,height,mirrored,rotation,aspect,rgb,horizontalFlip)?rgb:null;
        }
        /// <summary>Flip in upright display space, including a quarter-turned camera preview.</summary>
        public static Rect PreviewUV(bool horizontalFlip,int rotation)
        {
            if(!horizontalFlip)return new Rect(0,0,1,1);
            return PhysicalCameraPolicy.IsQuarterTurn(rotation)?new Rect(0,1,1,-1):new Rect(1,0,-1,1);
        }
        /// <summary>Writes into a caller-owned buffer to avoid camera-frame GC allocations.</summary>
        public static bool TrySample(Color32[] pixels,int width,int height,bool mirrored,int rotation,float aspect,byte[] rgb,bool horizontalFlip=false)
        {
            if(pixels==null||width<32||height<32||pixels.Length!=(long)width*height||float.IsNaN(aspect)||float.IsInfinity(aspect)||aspect<.3f||aspect>1.2f||rgb==null||rgb.Length!=96*144*3)return false;
            rotation=(rotation%360+360)%360;if(rotation%90!=0)return false;
            bool quarter=PhysicalCameraPolicy.IsQuarterTurn(rotation);int dw=quarter?height:width,dh=quarter?width:height;
            float ch=dh*.84f,cw=ch*aspect;if(cw>dw*.84f){cw=dw*.84f;ch=cw/aspect;}
            float ox=(dw-cw)/2,oy=(dh-ch)/2;
            for(int y=0;y<144;y++)for(int x=0;x<96;x++){
                float u=(ox+(x+.5f)*cw/96)/dw,v=(oy+(y+.5f)*ch/144)/dh;
                if(horizontalFlip)u=1-u;
                float su=u,sv=v;
                switch(rotation){case 90:su=v;sv=1-u;break;case 180:su=1-u;sv=1-v;break;case 270:su=1-v;sv=u;break;}
                int sx=Mathf.Clamp((int)(su*width),0,width-1),sy=Mathf.Clamp((int)(sv*height),0,height-1);int rawY=mirrored?sy:height-1-sy;var color=pixels[rawY*width+sx];int index=(y*96+x)*3;rgb[index]=color.r;rgb[index+1]=color.g;rgb[index+2]=color.b;
            }
            return true;
        }
    }
}
