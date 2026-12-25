using System;
using System.Collections.Generic;
using System.Linq;
using CardGame.Data;

namespace CardGame.Core
{
    /// <summary>Independent local prototype; never edits CardData or the ArUco duel.</summary>
    public sealed class MultiCardMatch
    {
        public const int BoardLimit = 7;
        public sealed class Unit
        {
            public readonly CardData Card;
            public readonly int Attack;
            public readonly CardAbility Ability;
            public bool HasShield { get; internal set; }
            public int Health { get; internal set; }
            public bool Ready { get; internal set; }
            internal Unit(CardData card)
            {
                Card = card;
                Attack = AttackOf(card);
                Health = HealthOf(card);
                Ability = CardAbilities.Of(card);
                HasShield = Ability == CardAbility.Shield;
                Ready = Ability == CardAbility.Charge;
            }
            internal Unit Copy() => new Unit(Card) { HasShield = HasShield, Health = Health, Ready = Ready };
        }
        public sealed class AttackOutcome
        {
            public string AttackerName, TargetName;
            public bool ToHero;
            public int DamageToTarget, DamageToAttacker;
            public bool TargetShieldBroken, AttackerShieldBroken;
            public int AttackerHealed, DefenderHealed;
            public int VenomToTarget, VenomToAttacker;
            public bool TargetDied, AttackerDied;
        }
        public sealed class Player
        {
            public int MaxHealth => MultiCardRules.HeroHealth;
            public int Health { get; internal set; } = MultiCardRules.HeroHealth;
            public int Mana { get; internal set; }
            public int MaxMana { get; internal set; } = MultiCardRules.StartingMana-1;
            public int Fatigue { get; internal set; }
            public CardHand Hand { get; } = new CardHand();
            internal readonly Queue<CardData> Deck = new Queue<CardData>();
            internal readonly List<Unit> Units = new List<Unit>();
            internal readonly Dictionary<int,CardData> RemainingPhysical = new Dictionary<int,CardData>();
            internal readonly List<CardData> Discarded = new List<CardData>();
            internal bool Physical;
            internal bool Hidden;
            internal int HiddenHandCount;
            /// <summary>Cards held by the player, whether the app knows them or not.</summary>
            public int HandCount => Hidden?HiddenHandCount:Hand.Count;
            public IReadOnlyList<CardData> Discard => Discarded.AsReadOnly();
            public int DeckCount => Hidden?Math.Max(0,RemainingPhysical.Count-HiddenHandCount):Physical?RemainingPhysical.Count:Deck.Count;
            public IReadOnlyList<Unit> Board => Units.AsReadOnly();
        }
        private readonly Player[] players = { new Player(), new Player() };
        private bool extraDrawUsed;
        public bool PhysicalMode { get; private set; }
        /// <summary>Players keep their drawn cards secret; the app only counts them and learns a card when it is played.</summary>
        public bool HiddenHands { get; private set; }
        public bool OpeningHands { get; private set; }
        /// <summary>True when the current player had to take a card from the physical deck this turn (hidden-hand mode).</summary>
        public bool LastTurnDraw { get; private set; }
        public int PendingDrawCount { get; private set; }
        public CardData LastPhysicalDraw { get; private set; }
        public bool LastDrawBurned { get; private set; }
        public bool CanAct => !IsOver&&!OpeningHands&&PendingDrawCount==0;
        public int CurrentPlayer { get; private set; }
        public int Turn { get; private set; }
        public bool IsOver { get; private set; }
        public int Winner { get; private set; } = -1;
        public string Status { get; private set; }
        public AttackOutcome LastAttack { get; private set; }
        public Player GetPlayer(int index) => players[index];
        public static int AttackOf(CardData card) => card.attackPower;
        public static int HealthOf(CardData card) => card.health;
        public static int CostOf(CardData card) => MultiCardRules.ManaCost(card);

        public MultiCardMatch(IEnumerable<CardData> cards,int seed)
        {
            var pool=cards.Where(c=>c!=null).OrderBy(c=>c.cardID).ToList();
            if(pool.Count<2)throw new ArgumentException("En az iki kart gerekli.");
            var random=new Random(seed);
            for(int i=pool.Count-1;i>0;i--){int j=random.Next(i+1);var temp=pool[i];pool[i]=pool[j];pool[j]=temp;}
            for(int p=0;p<2;p++)
            {
                players[p].MaxMana=(p==0?MultiCardRules.StartingMana:MultiCardRules.SecondStartingMana)-1;
                for(int i=0;i<20;i++)players[p].Deck.Enqueue(pool[(i*2+p)%pool.Count]);
                for(int i=0;i<(p==0?MultiCardRules.FirstOpeningCards-1:MultiCardRules.SecondOpeningCards);i++)Draw(p);
            }
            BeginTurn();
        }
        private MultiCardMatch(){ }
        public static MultiCardMatch CreatePhysical(IEnumerable<CardData> first,IEnumerable<CardData> second,bool hiddenHands=false)
        {
            var match=new MultiCardMatch();var used=new HashSet<int>();var decks=new[]{first,second};
            for(int p=0;p<2;p++)
            {
                var cards=decks[p].ToList();
                if(cards.Count!=PhysicalDeckRegistry.DeckSize)throw new ArgumentException("Her deste 20 kart içermeli.");
                match.players[p].Physical=true;match.players[p].MaxMana=(p==0?MultiCardRules.StartingMana:MultiCardRules.SecondStartingMana)-1;
                foreach(var card in cards)
                {
                    if(card==null||card.cardID<0||card.cardID>49||!used.Add(card.cardID))throw new ArgumentException("Fiziksel kart ID'leri iki destede de tekil olmalı.");
                    match.players[p].RemainingPhysical.Add(card.cardID,card);
                }
            }
            if(hiddenHands)
            {
                match.PhysicalMode=match.HiddenHands=true;
                for(int p=0;p<2;p++){match.players[p].Hidden=true;match.players[p].HiddenHandCount=p==0?MultiCardRules.FirstOpeningCards:MultiCardRules.SecondOpeningCards;}
                match.CurrentPlayer=0;match.BeginTurn(false);return match;
            }
            // Opening draws are physical. Player 2 gets a normal turn draw after the shared opening.
            match.PhysicalMode=true;match.OpeningHands=true;match.CurrentPlayer=0;match.PendingDrawCount=MultiCardRules.FirstOpeningCards;
            match.Status="Oyuncu 1: fiziksel destenden "+MultiCardRules.FirstOpeningCards+" kart çek; tek tek okut.";return match;
        }
        public bool AcceptPhysicalDraw(int id)
        {
            if(!PhysicalMode||IsOver||PendingDrawCount<=0)return Reject("Şu anda kart çekme adımı yok.");
            var player=players[CurrentPlayer];
            if(!player.RemainingPhysical.TryGetValue(id,out var card))return Reject("Bu kart çekilebilir destende değil; başka oyuncuya ait veya zaten çekilmiş.");
            player.RemainingPhysical.Remove(id);PendingDrawCount--;LastPhysicalDraw=card;
            LastDrawBurned=!player.Hand.TryAdd(card);
            if(LastDrawBurned)player.Discarded.Add(card);
            Status=LastDrawBurned?card.cardName+": el dolu, kartı kullanılmış yığınına ayır.":card.cardName+" eline eklendi. Kartı kameradan kaldır.";
            if(OpeningHands&&PendingDrawCount==0)
            {
                if(CurrentPlayer==0){CurrentPlayer=1;PendingDrawCount=MultiCardRules.SecondOpeningCards;Status="Oyuncu 2: fiziksel destenden "+MultiCardRules.SecondOpeningCards+" kart çek; tek tek okut.";}
                else{OpeningHands=false;CurrentPlayer=0;BeginTurn(false);}
            }
            return true;
        }
        public bool CanPlay(int handIndex)
        {
            var p=players[CurrentPlayer];
            return CanAct&&handIndex>=0&&handIndex<p.Hand.Count&&p.Units.Count<BoardLimit&&CostOf(p.Hand[handIndex])<=p.Mana;
        }
        /// <summary>The card if the current player may still hold it (hidden-hand mode), otherwise null.</summary>
        public CardData FindHiddenCard(int id)
        {
            var p=players[CurrentPlayer];
            return HiddenHands&&p.HiddenHandCount>0&&p.RemainingPhysical.TryGetValue(id,out var card)?card:null;
        }
        public bool CanPlayHidden(int id)
        {
            var p=players[CurrentPlayer];var card=FindHiddenCard(id);
            return CanAct&&card!=null&&p.Units.Count<BoardLimit&&CostOf(card)<=p.Mana;
        }
        public bool PlayHidden(int id)
        {
            if(!CanPlayHidden(id))return Reject("Yeterli mana veya boş masa yeri yok.");
            var p=players[CurrentPlayer];var card=p.RemainingPhysical[id];
            SaveUndo();p.RemainingPhysical.Remove(id);p.HiddenHandCount--;Summon(p,card);return true;
        }
        private void Summon(Player p,CardData card)
        {
            var unit=new Unit(card);p.Mana-=CostOf(card);p.Units.Add(unit);
            Status=card.cardName+" masaya geldi. "+(unit.Ready?"HÜCUM: hemen saldırabilir.":"Sonraki tur saldırabilir.");
        }
        public bool Play(int handIndex)
        {
            if(!CanPlay(handIndex))return Reject("Yeterli mana veya boş masa yeri yok.");
            SaveUndo();var p=players[CurrentPlayer];p.Hand.TryTake(handIndex,out var card);
            Summon(p,card);return true;
        }
        public bool ExtraDraw()
        {
            if(!CanExtraDraw)return Reject("Ek çekim turda bir kez, 1 mana karşılığında ve destende kart varken kullanılabilir.");
            // A drawn card is new information, so earlier moves can no longer be taken back.
            undo.Clear();
            players[CurrentPlayer].Mana--;extraDrawUsed=true;Draw(CurrentPlayer);return true;
        }
        public bool CanExtraDraw => CanAct&&!extraDrawUsed&&players[CurrentPlayer].Mana>0&&players[CurrentPlayer].DeckCount>0&&(!HiddenHands||players[CurrentPlayer].HandCount<CardHand.MaxCards);
        public bool HasTaunt(int playerIndex)
        {
            if (playerIndex < 0 || playerIndex > 1) return false;
            var units = players[playerIndex].Units;
            for (int i = 0; i < units.Count; i++) if (units[i].Ability == CardAbility.Taunt) return true;
            return false;
        }
        public bool CanAttackHero(int attackerIndex)
        {
            var own=players[CurrentPlayer];
            return CanAct&&attackerIndex>=0&&attackerIndex<own.Units.Count&&own.Units[attackerIndex].Ready&&!HasTaunt(1-CurrentPlayer);
        }
        public bool CanAttackUnit(int attackerIndex, int targetIndex)
        {
            var own = players[CurrentPlayer]; var enemy = players[1 - CurrentPlayer];
            if (!CanAct || attackerIndex < 0 || attackerIndex >= own.Units.Count || !own.Units[attackerIndex].Ready) return false;
            if (targetIndex < 0 || targetIndex >= enemy.Units.Count) return false;
            return !HasTaunt(1 - CurrentPlayer) || enemy.Units[targetIndex].Ability == CardAbility.Taunt;
        }
        public bool Attack(int attackerIndex,int targetIndex)
        {
            var own=players[CurrentPlayer];var enemy=players[1-CurrentPlayer];
            if(!CanAct||attackerIndex<0||attackerIndex>=own.Units.Count||!own.Units[attackerIndex].Ready||targetIndex< -1||targetIndex>=enemy.Units.Count)
                return Reject("Hazır bir kart ve geçerli bir hedef seç.");
            if (HasTaunt(1 - CurrentPlayer) && (targetIndex < 0 || enemy.Units[targetIndex].Ability != CardAbility.Taunt))
                return Reject("Önce KALKAN (Koruma) özelliğine sahip rakip karta saldırmalısın.");
            SaveUndo();
            var attacker=own.Units[attackerIndex];attacker.Ready=false;
            var outcome = new AttackOutcome
            {
                AttackerName = CardAbilities.FormatCardName(attacker.Card.cardName),
                ToHero = targetIndex == -1
            };
            if(targetIndex==-1)
            {
                enemy.Health=Math.Max(0,enemy.Health-attacker.Attack);
                outcome.TargetName = "Rakip Kahraman";
                outcome.DamageToTarget = attacker.Attack;
                if (attacker.Ability == CardAbility.Lifesteal && own.Health > 0)
                {
                    int heal = Math.Max(1, attacker.Attack / 2);
                    int before = own.Health;
                    own.Health = Math.Min(own.MaxHealth, own.Health + heal);
                    outcome.AttackerHealed = own.Health - before;
                }
                Status="Rakip kahramana "+attacker.Attack+" hasar.";
            }
            else
            {
                var target=enemy.Units[targetIndex];
                outcome.TargetName = CardAbilities.FormatCardName(target.Card.cardName);
                int dmgToTarget = attacker.Attack;
                int dmgToAttacker = target.Attack;

                if (target.HasShield)
                {
                    target.HasShield = false;
                    outcome.TargetShieldBroken = true;
                    dmgToTarget = 0;
                }
                else if (attacker.Ability == CardAbility.Venom)
                {
                    outcome.VenomToTarget = 15;
                    dmgToTarget += 15;
                }

                if (attacker.HasShield)
                {
                    attacker.HasShield = false;
                    outcome.AttackerShieldBroken = true;
                    dmgToAttacker = 0;
                }
                else if (target.Ability == CardAbility.Venom)
                {
                    outcome.VenomToAttacker = 15;
                    dmgToAttacker += 15;
                }

                target.Health -= dmgToTarget;
                attacker.Health -= dmgToAttacker;
                outcome.DamageToTarget = dmgToTarget;
                outcome.DamageToAttacker = dmgToAttacker;

                if (attacker.Ability == CardAbility.Lifesteal && dmgToTarget > 0 && own.Health > 0)
                {
                    int heal = Math.Max(1, dmgToTarget / 2);
                    int before = own.Health;
                    own.Health = Math.Min(own.MaxHealth, own.Health + heal);
                    outcome.AttackerHealed = own.Health - before;
                }
                if (target.Ability == CardAbility.Lifesteal && dmgToAttacker > 0 && enemy.Health > 0)
                {
                    int heal = Math.Max(1, dmgToAttacker / 2);
                    int before = enemy.Health;
                    enemy.Health = Math.Min(enemy.MaxHealth, enemy.Health + heal);
                    outcome.DefenderHealed = enemy.Health - before;
                }

                if(target.Health<=0){enemy.Units.Remove(target);enemy.Discarded.Add(target.Card);outcome.TargetDied=true;}
                if(attacker.Health<=0){own.Units.Remove(attacker);own.Discarded.Add(attacker.Card);outcome.AttackerDied=true;}
                Status = outcome.TargetShieldBroken || outcome.AttackerShieldBroken ? "Bariyer hasarı soğurdu!" : "Kartlar aynı anda hasar verdi.";
            }
            LastAttack = outcome;
            CheckWinner();return true;
        }
        public void GrantBonusMana(int amount)
        {
            if (IsOver || amount <= 0) return;
            var p = players[CurrentPlayer];
            p.MaxMana = Math.Min(MultiCardRules.MaximumMana, p.MaxMana + amount);
            p.Mana = Math.Min(MultiCardRules.MaximumMana, p.Mana + amount);
            undo.Clear();
            Status = "Test: +" + amount + " mana eklendi.";
        }
        public void ForceDrawCard()
        {
            if (IsOver || PhysicalMode) return;
            Draw(CurrentPlayer);
        }
        public void EmptyCurrentDeck()
        {
            if (IsOver) return;
            var p = players[CurrentPlayer];
            p.Deck.Clear();
            p.RemainingPhysical.Clear();
            Status = "Test: aktif oyuncunun destesi boşaltıldı.";
        }
        public bool EndTurn()
        {
            if(IsOver)return false;
            if(!CanAct)return Reject("Önce bekleyen fiziksel kartları okut.");
            CurrentPlayer=1-CurrentPlayer;BeginTurn();return true;
        }
        private void BeginTurn(bool drawCard=true)
        {
            undo.Clear();LastTurnDraw=false;Turn++;var p=players[CurrentPlayer];p.MaxMana=Math.Min(MultiCardRules.MaximumMana,p.MaxMana+1);p.Mana=p.MaxMana;
            foreach(var unit in p.Units)unit.Ready=true;
            extraDrawUsed=false;Status="Oyuncu "+(CurrentPlayer+1)+": kart oyna veya saldır.";if(drawCard)Draw(CurrentPlayer);
        }
        private void Draw(int player)
        {
            var p=players[player];
            if(p.DeckCount==0){p.Fatigue++;int damage=p.Fatigue*MultiCardRules.FatigueStep;p.Health=Math.Max(0,p.Health-damage);Status="Deste boş: "+damage+" yorgunluk hasarı.";CheckWinner();return;}
            if(HiddenHands)
            {
                if(p.HiddenHandCount>=CardHand.MaxCards){Status="Elin dolu: bu tur kart çekme.";return;}
                p.HiddenHandCount++;LastTurnDraw=true;Status="Destenden 1 kart çek; okutmana gerek yok.";return;
            }
            if(PhysicalMode){PendingDrawCount=1;LastPhysicalDraw=null;LastDrawBurned=false;Status="Destenden 1 fiziksel kart çek ve okut.";return;}
            if(!p.Hand.TryAdd(p.Deck.Dequeue()))Status="El dolu: çekilen kart yakıldı.";
        }
        private void CheckWinner()
        {
            if(players[0].Health>0&&players[1].Health>0)return;
            IsOver=true;Winner=players[0].Health==0&&players[1].Health==0?-1:players[0].Health>0?0:1;
            Status=Winner<0?"Berabere!":"Oyuncu "+(Winner+1)+" kazandı!";
        }
        // --- Undo: deterministic moves of the current turn only (misread card, wrong target). ---
        private sealed class Snapshot
        {
            public readonly int[] Health=new int[2],Mana=new int[2],Hidden=new int[2];
            public readonly List<CardData>[] Hand=new List<CardData>[2],Discard=new List<CardData>[2];
            public readonly List<Unit>[] Units=new List<Unit>[2];
            public readonly Dictionary<int,CardData>[] Remaining=new Dictionary<int,CardData>[2];
        }
        private readonly Stack<Snapshot> undo=new Stack<Snapshot>();
        public bool CanUndo => CanAct&&undo.Count>0;
        private void SaveUndo()
        {
            var s=new Snapshot();
            for(int i=0;i<2;i++)
            {
                var p=players[i];s.Health[i]=p.Health;s.Mana[i]=p.Mana;s.Hidden[i]=p.HiddenHandCount;
                s.Hand[i]=new List<CardData>();for(int c=0;c<p.Hand.Count;c++)s.Hand[i].Add(p.Hand[c]);
                s.Discard[i]=new List<CardData>(p.Discarded);s.Units[i]=p.Units.Select(u=>u.Copy()).ToList();
                s.Remaining[i]=new Dictionary<int,CardData>(p.RemainingPhysical);
            }
            undo.Push(s);
        }
        public bool Undo()
        {
            if(!CanUndo)return Reject("Geri alınacak hamle yok.");
            var s=undo.Pop();
            for(int i=0;i<2;i++)
            {
                var p=players[i];p.Health=s.Health[i];p.Mana=s.Mana[i];p.HiddenHandCount=s.Hidden[i];
                while(p.Hand.Count>0)p.Hand.TryTake(p.Hand.Count-1,out _);
                foreach(var card in s.Hand[i])p.Hand.TryAdd(card);
                p.Discarded.Clear();p.Discarded.AddRange(s.Discard[i]);p.Units.Clear();p.Units.AddRange(s.Units[i]);
                p.RemainingPhysical.Clear();foreach(var pair in s.Remaining[i])p.RemainingPhysical.Add(pair.Key,pair.Value);
            }
            LastAttack=null;Status="Son hamle geri alındı. Fiziksel kartları da eski yerine koy.";return true;
        }
        private bool Reject(string message){Status=message;return false;}
    }
}
