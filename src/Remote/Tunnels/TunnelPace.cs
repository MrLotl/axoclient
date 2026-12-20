namespace AxoClient.Remote.Tunnels
{
    // Höchstgeschwindigkeit einer Verbindung zwischen zwei Rechnern. Die mitgelieferte Version von libjuice beendet die Verbindung ohne
    // Meldung, wenn sie mehr als 1000 Pakete (etwa 1,2 MB) am Stück abholen muss. Behoben ist das dort seit März 2026 (libjuice #329).
    // Zusammen mit dem Fenster in TunnelStream kommt es so gar nicht erst dazu.
    internal sealed class TunnelPace
    {
        private const double BytesPerSecond = 8_000_000;
        private static readonly TimeSpan _burst = TimeSpan.FromMilliseconds(30);
        private readonly Lock _lock = new();
        private readonly TimeProvider _time;
        private DateTimeOffset _due;

        public TunnelPace(TimeProvider? time = null)
        {
            _time = time ?? TimeProvider.System;
        }

        // Wie lange muss man warten, bevor diese Daten hinausdürfen?
        public TimeSpan Next(int length)
        {
            lock (_lock)
            {
                var now = _time.GetUtcNow();
                // Wer eine Weile nichts geschickt hat, darf kurz schneller sein. Wer die Uhr zurückstellt, muss nicht ewig warten.
                _due = _due < now - _burst || _due > now + TimeSpan.FromSeconds(1) ? now - _burst : _due;
                var wait = _due - now;
                _due += TimeSpan.FromSeconds(length / BytesPerSecond);
                return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
            }
        }
    }
}
