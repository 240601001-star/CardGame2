#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using CardGame.Core;
using CardGame.Data;
using UnityEditor;
using UnityEngine;

namespace CardGame.Editor
{
    public static class VisualCardTemplateBuilder
    {
        [Serializable]public class Bank{public float cardAspect;public Entry[] cards;}
        [Serializable]public class Entry{public int id;public float[] features;}
        [MenuItem("Arcane Duel/Deneysel/Görsel şablonları yenile")]
        public static void Generate()
        {
            var cards=Resources.LoadAll<CardData>("Cards").OrderBy(c=>c.cardID).ToArray();
            if(cards.Length!=50||!cards.Select(c=>c.cardID).SequenceEqual(Enumerable.Range(0,50)))throw new InvalidOperationException("Şablon üretimi 0–49 arası 50 kart gerektirir.");
            var bank=new Bank{cards=new Entry[50]};var aspects=new float[50];
            for(int index=0;index<cards.Length;index++){
                var card=cards[index];if(card.cardIcon==null)throw new InvalidOperationException("Kart görseli yok: "+card.cardID);
                string path=AssetDatabase.GetAssetPath(card.cardIcon);var texture=new Texture2D(2,2,TextureFormat.RGB24,false);
                try{
                    if(!texture.LoadImage(File.ReadAllBytes(path)))throw new InvalidOperationException("PNG okunamadı: "+path);
                    aspects[index]=(float)texture.width/texture.height;
                    var rgb=new byte[96*144*3];
                    for(int y=0;y<144;y++)for(int x=0;x<96;x++){
                        var c=texture.GetPixelBilinear((x+.5f)/96,1-(y+.5f)/144);int i=(y*96+x)*3;rgb[i]=(byte)Mathf.RoundToInt(c.r*255);rgb[i+1]=(byte)Mathf.RoundToInt(c.g*255);rgb[i+2]=(byte)Mathf.RoundToInt(c.b*255);
                    }
                    var features=VisualCardMatcher.Describe(rgb,96,144);if(features==null)throw new InvalidOperationException("Kart çizimi yeterli kontrast içermiyor: "+card.cardID);
                    bank.cards[index]=new Entry{id=card.cardID,features=features};
                }finally{UnityEngine.Object.DestroyImmediate(texture);}
            }
            Array.Sort(aspects);bank.cardAspect=(aspects[24]+aspects[25])/2;
            const string target="Assets/Resources/Data/VisualCardTemplates.json";File.WriteAllText(target,JsonUtility.ToJson(bank));AssetDatabase.ImportAsset(target,ImportAssetOptions.ForceSynchronousImport);
            Debug.Log("50 deneysel görsel şablon güncellendi. ArUco alanı örneklenmedi; oyun verileri değiştirilmedi.");
        }
    }
}
#endif
