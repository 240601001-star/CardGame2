using System;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Relay;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;

namespace CardGame.Online
{
    /// <summary>
    /// Encrypted (DTLS) connection through Unity Relay. The players never connect to each other directly,
    /// no router port is opened and the room holds exactly one guest.
    /// </summary>
    public sealed class TrioRelayLink : TrioLink
    {
        private const int TimeoutMs = 30000;
        private NetworkDriver driver;
        private NetworkConnection peer;
        private NetworkPipeline pipeline;
        private readonly TrioPicture.Collector collector = new TrioPicture.Collector();
        private ushort pictureNumber;
        private bool disposed;
        public string RoomCode { get; private set; } = "";
        private TrioRelayLink(bool host) { IsHost = host; }

        public static async Task<TrioRelayLink> HostAsync()
        {
            await SignInAsync();
            var allocation = await RelayService.Instance.CreateAllocationAsync(1);
            string code = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
            var link = new TrioRelayLink(true) { RoomCode = code };
            link.Open(AllocationUtils.ToRelayServerData(allocation, "dtls"));
            return link;
        }
        public static async Task<TrioRelayLink> JoinAsync(string code)
        {
            await SignInAsync();
            var allocation = await RelayService.Instance.JoinAllocationAsync(code);
            var link = new TrioRelayLink(false) { RoomCode = code };
            link.Open(AllocationUtils.ToRelayServerData(allocation, "dtls"));
            return link;
        }
        /// <summary>Same connection without Relay, on this computer only; for tests.</summary>
        public static TrioRelayLink Loopback(bool host, ushort port)
        {
            var link = new TrioRelayLink(host); link.Open(null, NetworkEndpoint.LoopbackIpv4.WithPort(port)); return link;
        }
        /// <summary>Anonymous: no name, e-mail or password is involved.</summary>
        private static async Task SignInAsync()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized) await UnityServices.InitializeAsync();
            if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }
        private void Open(RelayServerData? relay, NetworkEndpoint local = default)
        {
            var settings = new NetworkSettings();
            settings.WithNetworkConfigParameters(disconnectTimeoutMS: TimeoutMs);
            if (relay.HasValue) { var data = relay.Value; settings.WithRelayParameters(ref data); }
            driver = NetworkDriver.Create(settings);
            pipeline = driver.CreatePipeline(typeof(ReliableSequencedPipelineStage));
            if (IsHost)
            {
                if (driver.Bind(relay.HasValue ? NetworkEndpoint.AnyIpv4 : local) != 0 || driver.Listen() != 0) { Lose("Oda açılamadı."); return; }
            }
            else if (relay.HasValue) { driver.Bind(NetworkEndpoint.AnyIpv4); peer = driver.Connect(relay.Value.Endpoint); }
            else peer = driver.Connect(local);
        }
        public override void Poll()
        {
            if (disposed || Error.Length > 0) return;
            driver.ScheduleUpdate().Complete();
            // Relay drops a room whose device was asleep or in another app for too long.
            if (driver.GetRelayConnectionStatus() == RelayConnectionStatus.AllocationInvalid) { Lose(IsHost && !peer.IsCreated ? "Oda zaman aşımına uğradı. Yeni bir oda aç." : "Bağlantı zaman aşımına uğradı."); return; }
            if (IsHost)
            {
                NetworkConnection incoming;
                while ((incoming = driver.Accept()) != default)
                {
                    if (peer.IsCreated) incoming.Disconnect(driver); // the room is full
                    else { peer = incoming; Connected = true; }
                }
            }
            if (!peer.IsCreated) return;
            NetworkEvent.Type type;
            while (!disposed && Error.Length == 0 && (type = driver.PopEventForConnection(peer, out var reader, out var pipe)) != NetworkEvent.Type.Empty)
            {
                if (type == NetworkEvent.Type.Connect) Connected = true;
                else if (type == NetworkEvent.Type.Disconnect) Lose(Connected ? "Rakip oyundan ayrıldı veya bağlantısı koptu." : "Odaya bağlanılamadı.");
                else if (type == NetworkEvent.Type.Data)
                {
                    if (pipe != pipeline)
                    {
                        if (reader.Length > TrioPicture.HeaderBytes + TrioPicture.PieceBytes) continue;
                        var piece = new byte[reader.Length]; reader.ReadBytes(piece.AsSpan());
                        if (collector.Add(piece, out var picture)) ReceivePicture(picture);
                        continue;
                    }
                    if (reader.Length > MaxMessageLength + 2) { Lose("Rakipten geçersiz veri geldi."); return; }
                    string text = reader.ReadFixedString512().ToString();
                    if (reader.HasFailedReads) { Lose("Rakipten geçersiz veri geldi."); return; }
                    Received.Enqueue(text);
                }
            }
        }
        public override void Send(string message)
        {
            if (disposed || !Connected || Error.Length > 0) return;
            if (driver.BeginSend(pipeline, peer, out var writer) != 0) { Lose("Hamle gönderilemedi."); return; }
            writer.WriteFixedString512(new FixedString512Bytes(message));
            if (driver.EndSend(writer) < 0) Lose("Hamle gönderilemedi.");
        }
        public override void SendPicture(byte[] jpeg)
        {
            if (disposed || !Connected || Error.Length > 0 || !TrioPicture.IsAcceptable(jpeg)) return;
            int count = TrioPicture.PieceCount(jpeg.Length); pictureNumber++;
            for (int i = 0; i < count; i++)
            {
                if (driver.BeginSend(NetworkPipeline.Null, peer, out var writer) != 0) return;
                writer.WriteBytes(TrioPicture.Piece(jpeg, pictureNumber, i).AsSpan());
                if (driver.EndSend(writer) < 0) return;
            }
        }
        private void Lose(string reason) { Error = reason; Connected = false; }
        public override void Dispose()
        {
            if (disposed) return; disposed = true; Connected = false;
            if (!driver.IsCreated) return;
            // The last message and the goodbye both need to leave this device.
            if (peer.IsCreated) { driver.ScheduleFlushSend().Complete(); peer.Disconnect(driver); }
            driver.ScheduleUpdate().Complete(); driver.Dispose();
        }
        /// <summary>A sentence the player can act on.</summary>
        public static string Explain(Exception error)
        {
            Debug.LogWarning("[Online] " + error);
            if (error is RelayServiceException relay)
            {
                if (relay.Reason == RelayExceptionReason.JoinCodeNotFound || relay.Reason == RelayExceptionReason.InvalidRequest) return "Bu kodla açık bir oda yok. Kodu kontrol et.";
                if (relay.Reason == RelayExceptionReason.Unauthorized || relay.Reason == RelayExceptionReason.InactiveProject || relay.Reason == RelayExceptionReason.EntityNotFound) return "Relay hizmeti bu proje için henüz açılmamış.";
            }
            return Application.internetReachability == NetworkReachability.NotReachable ? "İnternet bağlantısı yok." : "Çevrimiçi hizmete ulaşılamadı. Biraz sonra tekrar dene.";
        }
    }
}
