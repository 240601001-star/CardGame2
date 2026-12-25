namespace CardGame.Core
{
    /// <summary>
    /// "Keep holding to confirm" for a card that was just selected by the camera.
    /// Short recognition gaps are tolerated; removing the card cancels. Fires once per Begin.
    /// </summary>
    public sealed class MultiCardHoldGate
    {
        private const float Gap = .35f;
        private float start, last, duration;
        public int ID { get; private set; } = -1;
        public bool Active => ID >= 0;
        public float Progress { get; private set; }
        public void Begin(int id, float now, float seconds)
        {
            ID = id; start = last = now; Progress = 0;
            duration = seconds < .2f ? .2f : seconds;
        }
        public void Cancel() { ID = -1; Progress = 0; }
        /// <summary>Call every frame; cancels when the card has been away for too long.</summary>
        public void Tick(float now) { if (Active && now - last > Gap) Cancel(); }
        /// <summary>True exactly once, when the same card has been held long enough.</summary>
        public bool Observe(int id, float now)
        {
            Tick(now);
            if (!Active) return false;
            if (id != ID) { Cancel(); return false; }
            last = now; Progress = (now - start) / duration;
            if (Progress < 1) return false;
            Cancel(); return true;
        }
    }
}
