using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CardGame.Phone
{
    /// <summary>Bounded HTTP/1.1 LAN lobby. Unity APIs are never called from network workers.</summary>
    public sealed class PhoneRoomServer : IDisposable
    {
        private readonly TcpListener listener;
        private readonly string page;
        private readonly HashSet<string> hosts=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<TcpClient> clients=new HashSet<TcpClient>();
        private readonly Dictionary<string,Queue<DateTime>> attempts=new Dictionary<string,Queue<DateTime>>();
        private volatile bool stopping;
        public PhoneRoom Room { get; }=new PhoneRoom();
        public int Port { get; }
        public string[] Addresses { get; }
        public bool Running=>!stopping;
        public PhoneRoomServer(string html,int port=8787)
        {
            page=html??throw new ArgumentNullException(nameof(html));
            var addresses=new List<string>();
            foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()){
                if(nic.OperationalStatus!=OperationalStatus.Up||nic.NetworkInterfaceType==NetworkInterfaceType.Loopback||nic.NetworkInterfaceType==NetworkInterfaceType.Tunnel)continue;
                foreach(var entry in nic.GetIPProperties().UnicastAddresses){var ip=entry.Address;if(ip.AddressFamily==AddressFamily.InterNetwork&&!IPAddress.IsLoopback(ip))addresses.Add(ip.ToString());}
            }
            Addresses=addresses.Distinct().ToArray();
            listener=new TcpListener(IPAddress.Any,port);
            try{listener.Start(8);}catch{listener.Stop();throw;}
            Port=((IPEndPoint)listener.LocalEndpoint).Port;
            foreach(string ip in Addresses.Concat(new[]{"127.0.0.1","localhost"}))hosts.Add(ip+":"+Port);
            _=AcceptLoop();
        }
        private async Task AcceptLoop()
        {
            while(!stopping){
                TcpClient client;
                try{client=await listener.AcceptTcpClientAsync().ConfigureAwait(false);}catch{if(stopping)return;Dispose();return;}
                lock(clients){if(stopping||clients.Count>=8){client.Close();continue;}clients.Add(client);}
                _=Handle(client);
            }
        }
        private async Task Handle(TcpClient client)
        {
            using(client)using(var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(4)))
            using(timeout.Token.Register(()=>client.Close()))
            try{
                var stream=client.GetStream();var bytes=new List<byte>();var one=new byte[1];
                while(bytes.Count<8192){
                    int n=await stream.ReadAsync(one,0,1,timeout.Token).ConfigureAwait(false);if(n==0)return;bytes.Add(one[0]);int c=bytes.Count;
                    if(c>=4&&bytes[c-4]==13&&bytes[c-3]==10&&bytes[c-2]==13&&bytes[c-1]==10)break;
                }
                if(bytes.Count>=8192){await Reply(stream,431,"text/plain","İstek çok büyük.");return;}
                string[] lines=Encoding.ASCII.GetString(bytes.ToArray()).Split(new[]{"\r\n"},StringSplitOptions.None);
                var request=lines[0].Split(' ');if(request.Length!=3||request[2]!="HTTP/1.1"){await Reply(stream,400,"text/plain","Geçersiz istek.");return;}
                var headers=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                foreach(string line in lines.Skip(1)){if(line.Length==0)continue;int colon=line.IndexOf(':');if(colon<1||headers.ContainsKey(line.Substring(0,colon))){await Reply(stream,400,"text/plain","Geçersiz başlık.");return;}headers[line.Substring(0,colon)]=line.Substring(colon+1).Trim();}
                if(headers.ContainsKey("Transfer-Encoding")){await Reply(stream,400,"text/plain","Desteklenmeyen aktarım.");return;}
                int length=0;if(headers.TryGetValue("Content-Length",out string len)&&(!int.TryParse(len,out length)||length<0||length>8192)){await Reply(stream,413,"text/plain","İstek çok büyük.");return;}
                var body=new byte[length];int read=0;while(read<length){int n=await stream.ReadAsync(body,read,length-read,timeout.Token).ConfigureAwait(false);if(n==0)return;read+=n;}
                if(length>1024){await Reply(stream,413,"text/plain","İstek çok büyük.");return;}
                if(!headers.TryGetValue("Host",out string host)||!hosts.Contains(host)){await Reply(stream,403,"text/plain","Yerel adres gerekli.");return;}
                if(headers.TryGetValue("Origin",out string origin)&&origin!="http://"+host){await Reply(stream,403,"text/plain","Kaynak reddedildi.");return;}
                string path=request[1].Split('?')[0];
                if(request[0]=="GET"&&path=="/"){await Reply(stream,200,"text/html",page);return;}
                if(request[0]!="POST"){await Reply(stream,405,"text/plain","POST gerekli.");return;}
                if(!headers.TryGetValue("Content-Type",out string contentType)||!contentType.StartsWith("application/x-www-form-urlencoded",StringComparison.OrdinalIgnoreCase)){await Reply(stream,415,"text/plain","Geçersiz içerik.");return;}
                var form=new Dictionary<string,string>();foreach(var pair in Encoding.UTF8.GetString(body).Split('&')){int split=pair.IndexOf('=');if(split<1)continue;form[Uri.UnescapeDataString(pair.Substring(0,split))]=Uri.UnescapeDataString(pair.Substring(split+1).Replace("+"," "));}
                string token=form.TryGetValue("token",out var t)?t:null;
                if(path=="/join"){
                    string ip=((IPEndPoint)client.Client.RemoteEndPoint).Address.ToString();
                    if(!AllowJoin(ip)){await Reply(stream,429,"application/json","{\"error\":\"Çok fazla deneme. Bir dakika sonra tekrar dene.\"}");return;}
                    int player=-1;if(form.TryGetValue("player",out var p)&&int.TryParse(p,out int parsed))player=parsed;
                    string result=Room.Join(form.TryGetValue("code",out var code)?code.ToUpperInvariant():null,player);
                    await Reply(stream,result==null?409:200,"application/json",result==null?"{\"error\":\"Kod yanlış veya oyuncu yeri dolu.\"}":"{\"token\":\""+result+"\"}");return;
                }
                if(path!="/state"&&path!="/ready"&&path!="/leave"){await Reply(stream,404,"text/plain","Bulunamadı.");return;}
                if(path=="/ready"&&(!form.TryGetValue("ready",out var r)||(r!="1"&&r!="0"))){await Reply(stream,400,"application/json","{\"error\":\"Hazır değeri geçersiz.\"}");return;}
                int owner=Room.Touch(token,path=="/ready"?(bool?)(form["ready"]=="1"):null);
                if(owner<0){await Reply(stream,401,"application/json","{\"error\":\"Oturum kapandı. Yeniden katıl.\"}");return;}
                if(path=="/leave")Room.Leave(token);
                await Reply(stream,200,"application/json",Room.PublicJson(owner));
            }catch(IOException){}catch(SocketException){}catch(ObjectDisposedException){}catch(OperationCanceledException){}catch(Exception){}
            finally{lock(clients)clients.Remove(client);}
        }
        private bool AllowJoin(string ip)
        {
            lock(attempts){var now=DateTime.UtcNow;
                foreach(var key in attempts.Where(kv=>kv.Value.Count==0||(now-kv.Value.Last()).TotalMinutes>=1).Select(kv=>kv.Key).ToArray())attempts.Remove(key);
                if(!attempts.TryGetValue(ip,out var times)){if(attempts.Count>=128)return false;attempts[ip]=times=new Queue<DateTime>();}
                while(times.Count>0&&(now-times.Peek()).TotalMinutes>=1)times.Dequeue();if(times.Count>=12)return false;times.Enqueue(now);return true;
            }
        }
        private static async Task Reply(NetworkStream stream,int status,string type,string text)
        {
            byte[] body=Encoding.UTF8.GetBytes(text);
            string header="HTTP/1.1 "+status+" "+(status==200?"OK":"Error")+"\r\nContent-Type: "+type+"; charset=utf-8\r\nContent-Length: "+body.Length+"\r\nConnection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nContent-Security-Policy: default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'\r\n\r\n";
            byte[] head=Encoding.ASCII.GetBytes(header);await stream.WriteAsync(head,0,head.Length).ConfigureAwait(false);await stream.WriteAsync(body,0,body.Length).ConfigureAwait(false);
        }
        public void Dispose()
        {stopping=true;listener.Stop();lock(clients){foreach(var client in clients)client.Close();clients.Clear();}}
    }
}
