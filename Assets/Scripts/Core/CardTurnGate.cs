namespace CardGame.Core
{
    /// <summary>
    /// Turns a card held to the camera into one decision: which card, and which way up. The same card counts
    /// again once it has left or has been turned; turning takes longer so that pulling a card away gives no order.
    /// </summary>
    public sealed class CardTurnGate
    {
        public enum Turn { Upright, Sideways, UpsideDown }
        private const float HoldTime = .10f, TurnTime = .40f, ClearTime = .12f, FreshGap = .30f, Slack = 32f;
        private int candidate = -1, accepted = -1;
        private Turn candidateTurn, acceptedTurn;
        private float since, lastSeen, clearSince = -1;
        private bool locked = true;

        /// <summary>Whatever is in view now must leave before anything counts again.</summary>
        public void Lock() { locked = true; candidate = accepted = -1; clearSince = -1; }
        public static bool TryTurn(float degrees, out Turn turn)
        {
            degrees = (degrees % 360f + 360f) % 360f; turn = Turn.Upright;
            if (degrees <= Slack || degrees >= 360f - Slack) return true;
            if (degrees >= 180f - Slack && degrees <= 180f + Slack) { turn = Turn.UpsideDown; return true; }
            if (degrees >= 90f - Slack && degrees <= 90f + Slack || degrees >= 270f - Slack && degrees <= 270f + Slack) { turn = Turn.Sideways; return true; }
            return false;
        }
        public bool Observe(int id, float degrees, float now, bool allowed, out Turn turn)
        {
            clearSince = -1;
            if (!allowed) { Lock(); turn = Turn.Upright; return false; }
            if (locked || !TryTurn(degrees, out turn)) { candidate = -1; turn = Turn.Upright; return false; }
            if (candidate != id || candidateTurn != turn || now - lastSeen > FreshGap) { candidate = id; candidateTurn = turn; since = now; }
            lastSeen = now;
            if (id == accepted && turn == acceptedTurn) return false;
            if (now - since < (id == accepted ? TurnTime : HoldTime)) return false;
            accepted = id; acceptedTurn = turn; return true;
        }
        public void Frame(int count, float now)
        {
            if (count != 0) { clearSince = -1; if (count > 1) candidate = -1; return; }
            candidate = -1; if (clearSince < 0) clearSince = now;
            if (now - clearSince >= ClearTime) { locked = false; accepted = -1; }
        }
    }
}
