using System.Globalization;
using CardGame.Data;
using UnityEngine;

namespace CardGame.Core
{
    public enum CardAbility
    {
        None,
        Taunt,
        Charge,
        Lifesteal,
        Shield,
        Venom
    }

    /// <summary>Deterministic ability mapping and Turkish card name formatting for all 50 cards.</summary>
    public static class CardAbilities
    {
        private static readonly CultureInfo Turkish = new CultureInfo("tr-TR");

        public static CardAbility Of(CardData card)
        {
            return card == null ? CardAbility.None : Of(card.cardID);
        }

        public static CardAbility Of(int cardId)
        {
            switch (cardId)
            {
                case 4:
                case 6:
                case 12:
                case 19:
                case 28:
                case 33:
                case 38:
                case 44:
                case 49:
                    return CardAbility.Taunt;

                case 2:
                case 3:
                case 7:
                case 11:
                case 15:
                case 17:
                case 23:
                case 30:
                case 36:
                case 45:
                case 48:
                    return CardAbility.Charge;

                case 0:
                case 5:
                case 8:
                case 9:
                case 10:
                case 21:
                case 24:
                case 27:
                case 34:
                case 42:
                    return CardAbility.Lifesteal;

                case 1:
                case 14:
                case 16:
                case 18:
                case 22:
                case 25:
                case 29:
                case 35:
                case 37:
                case 41:
                case 47:
                    return CardAbility.Shield;

                case 13:
                case 20:
                case 26:
                case 31:
                case 32:
                case 39:
                case 40:
                case 43:
                case 46:
                    return CardAbility.Venom;

                default:
                    return CardAbility.None;
            }
        }

        public static string Label(CardAbility ability)
        {
            switch (ability)
            {
                case CardAbility.Taunt: return "KALKAN";
                case CardAbility.Charge: return "HÜCUM";
                case CardAbility.Lifesteal: return "CAN ÇALMA";
                case CardAbility.Shield: return "BARİYER";
                case CardAbility.Venom: return "ZEHİR";
                default: return "";
            }
        }

        public static string Description(CardAbility ability)
        {
            switch (ability)
            {
                case CardAbility.Taunt:
                    return "KALKAN: Çoklu kartta rakip önce bu karta saldırmak zorundadır; 1v1 düelloda gelen hasarı %15 azaltır.";
                case CardAbility.Charge:
                    return "HÜCUM: Çoklu kartta oynandığı tur hemen saldırabilir; 1v1 düelloda ilk çarpışmada +%10 hasar verir.";
                case CardAbility.Lifesteal:
                    return "CAN ÇALMA: Rakibe vurduğu hasarın bir kısmını kendi canına/kahramanına ekler.";
                case CardAbility.Shield:
                    return "BARİYER: İlk gelen saldırı hasarını tamamen soğurur ve kırılır.";
                case CardAbility.Venom:
                    return "ZEHİR: Bariyeri olmayan hedeflere ek zehir hasarı uygular.";
                default:
                    return "Özel yetenek yok.";
            }
        }

        /// <summary>One short sentence for the 3v3 mode.</summary>
        public static string TrioHint(CardAbility ability)
        {
            switch (ability)
            {
                case CardAbility.Taunt: return "Savunurken rakip önce ona saldırmak zorunda; arkadaşlarını korur.";
                case CardAbility.Charge: return "Maçtaki ilk saldırısı iki kat vurur.";
                case CardAbility.Shield: return "Bariyerle başlar: aldığı ilk vuruşu yok sayar.";
                case CardAbility.Venom: return $"Vurduğu kart zehirlenir ve sırası gelince {TrioMatch.PoisonDamage} can kaybeder.";
                case CardAbility.Lifesteal: return $"Verdiği hasarın %{TrioMatch.LifestealPercent}'i kadar can kazanır.";
                default: return "";
            }
        }

        /// <summary>One short sentence for the multi-card table.</summary>
        public static string TableHint(CardAbility ability)
        {
            switch (ability)
            {
                case CardAbility.Taunt: return "Rakip önce bu karta saldırmalı.";
                case CardAbility.Charge: return "Oynandığı tur saldırabilir.";
                case CardAbility.Shield: return "Aldığı ilk vuruşu yok sayar.";
                case CardAbility.Venom: return "Kartlara vururken +15 hasar.";
                case CardAbility.Lifesteal: return "Hasarının yarısı kadar kahramanını iyileştirir.";
                default: return "";
            }
        }

        public static Color BadgeColor(CardAbility ability)
        {
            switch (ability)
            {
                case CardAbility.Taunt: return new Color(0.76f, 0.58f, 0.25f);
                case CardAbility.Charge: return new Color(0.84f, 0.30f, 0.24f);
                case CardAbility.Lifesteal: return new Color(0.24f, 0.68f, 0.42f);
                case CardAbility.Shield: return new Color(0.25f, 0.68f, 0.84f);
                case CardAbility.Venom: return new Color(0.56f, 0.34f, 0.78f);
                default: return new Color(0.45f, 0.45f, 0.45f);
            }
        }

        public static string FormatCardName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string trimmed = raw.Trim();
            bool hasLower = false;
            for (int i = 0; i < trimmed.Length; i++)
            {
                if (char.IsLower(trimmed[i]))
                {
                    hasLower = true;
                    break;
                }
            }
            if (hasLower) return trimmed;
            return Turkish.TextInfo.ToTitleCase(trimmed.ToLower(Turkish));
        }
    }
}
