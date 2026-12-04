using System;
using System.Security.Cryptography;

namespace CardGame.Phone
{
    /// <summary>Thread-safe lobby only. No gameplay, camera, deck or hand data is exposed.</summary>
    public sealed class PhoneRoom
    {
        public sealed class Seat
        {
            public bool Joined, Connected, Ready;
        }
        public sealed class Snapshot
        {
            public Seat[] Seats;
            public bool AllReady => Seats[0].Connected&&Seats[1].Connected&&Seats[0].Ready&&Seats[1].Ready;
        }
        private readonly object sync=new object();
        private readonly string[] tokens=new string[2];
        private readonly DateTime[] seen=new DateTime[2];
        private readonly bool[] ready=new bool[2];
        public string Code { get; }
        public PhoneRoom(){Code=NewToken().Substring(0,8).ToUpperInvariant();}
        private static string NewToken()
        {var bytes=new byte[24];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(bytes);return BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();}
        public string Join(string code,int player)
        {
            lock(sync){
                if(code!=Code||player<0||player>1||tokens[player]!=null)return null;
                tokens[player]=NewToken();seen[player]=DateTime.UtcNow;return tokens[player];
            }
        }
        private int Owner(string token)
        {if(string.IsNullOrEmpty(token))return -1;for(int i=0;i<2;i++)if(tokens[i]==token)return i;return -1;}
        public int Touch(string token,bool? isReady=null)
        {
            lock(sync){int p=Owner(token);if(p<0)return -1;if((DateTime.UtcNow-seen[p]).TotalSeconds>=8)ready[p]=false;seen[p]=DateTime.UtcNow;if(isReady.HasValue)ready[p]=isReady.Value;return p;}
        }
        public bool Leave(string token)
        {lock(sync){int p=Owner(token);if(p<0)return false;tokens[p]=null;ready[p]=false;return true;}}
        public void Remove(int player)
        {lock(sync){if(player<0||player>1)return;tokens[player]=null;ready[player]=false;}}
        public Snapshot GetSnapshot()
        {
            lock(sync){var seats=new Seat[2];for(int i=0;i<2;i++){
                bool connected=tokens[i]!=null&&(DateTime.UtcNow-seen[i]).TotalSeconds<8;
                seats[i]=new Seat{Joined=tokens[i]!=null,Connected=connected,Ready=ready[i]&&connected};
            }return new Snapshot{Seats=seats};}
        }
        public string PublicJson(int player)
        {
            var s=GetSnapshot();return "{\"player\":"+player+",\"seats\":["+SeatJson(s.Seats[0])+","+SeatJson(s.Seats[1])+"],\"allReady\":"+Bool(s.AllReady)+"}";
        }
        private static string Bool(bool b)=>b?"true":"false";
        private static string SeatJson(Seat s)=>"{\"joined\":"+Bool(s.Joined)+",\"connected\":"+Bool(s.Connected)+",\"ready\":"+Bool(s.Ready)+"}";
    }
}
