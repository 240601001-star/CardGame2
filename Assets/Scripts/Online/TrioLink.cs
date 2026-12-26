using System;
using System.Collections.Generic;

namespace CardGame.Online
{
    /// <summary>An ordered, reliable text channel between exactly two devices. Used from the main thread only.</summary>
    public abstract class TrioLink : IDisposable
    {
        public const int MaxMessageLength = 512;
        protected readonly Queue<string> Received = new Queue<string>();
        public bool IsHost { get; protected set; }
        public bool Connected { get; protected set; }
        /// <summary>Set once the link is lost for good.</summary>
        public string Error { get; protected set; } = "";
        public abstract void Send(string message);
        public abstract void Poll();
        public bool TryReceive(out string message)
        {
            message = Received.Count > 0 ? Received.Dequeue() : null;
            return message != null;
        }
        public abstract void Dispose();
    }

    /// <summary>Two ends in one process; for tests.</summary>
    public sealed class TrioMemoryLink : TrioLink
    {
        private TrioMemoryLink other;
        public Func<string, string> Tamper;
        public static (TrioMemoryLink host, TrioMemoryLink guest) Pair()
        {
            var a = new TrioMemoryLink { IsHost = true, Connected = true }; var b = new TrioMemoryLink { Connected = true };
            a.other = b; b.other = a; return (a, b);
        }
        public override void Send(string message) { if (Connected) other.Received.Enqueue(Tamper == null ? message : Tamper(message)); }
        public override void Poll() { }
        public override void Dispose()
        {
            if (!Connected) return;
            Connected = other.Connected = false; other.Error = "Rakip oyundan ayrıldı.";
        }
    }
}
