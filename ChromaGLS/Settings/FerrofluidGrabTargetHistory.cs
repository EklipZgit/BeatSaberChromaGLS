using UnityEngine;

namespace ChromaGLS.Settings
{
    // Fixed-size record of the filtered grab target at real hand-sample times. Physics
    // substeps query at their own clock times, which can land between rendered samples or one
    // input frame past the newest one, so the ring interpolates measured points and forecasts
    // a bounded step instead of holding the latest canonical value.
    internal sealed class FerrofluidGrabTargetHistory
    {
        private const int Capacity = 8;

        private readonly Entry[] _samples = new Entry[Capacity];
        private int _start;
        private int _count;

        internal void Clear()
        {
            _start = 0;
            _count = 0;
        }

        internal void Record(Vector3 previous, Vector3 filtered, float stamp, float sampleDt)
        {
            if (_count == 0)
            {
                // The first sample seeds the pre-update position one period earlier so the
                // initial window spans real time instead of collapsing to a point.
                _samples[0] = new Entry(previous, stamp - Mathf.Max(0f, sampleDt));
                _samples[1] = new Entry(filtered, stamp);
                _start = 0;
                _count = 2;
                return;
            }

            int latest = LatestIndex();
            if (_samples[latest].Timestamp == stamp)
            {
                // A repeated stamp replaces the newest point rather than creating a
                // zero-time interval.
                _samples[latest].Position = filtered;
                return;
            }

            int index = (_start + _count) % Capacity;
            if (_count == Capacity)
            {
                index = _start;
                _start = (_start + 1) % Capacity;
            }
            else
            {
                _count += 1;
            }

            _samples[index] = new Entry(filtered, stamp);
        }

        internal Vector3 Sample(float requestedTime, Vector3 fallback)
        {
            if (_count == 0)
                return fallback;

            if (_count == 1 || requestedTime <= _samples[_start].Timestamp)
                return _samples[_start].Position;

            ref Entry latest = ref _samples[LatestIndex()];
            if (requestedTime >= latest.Timestamp)
            {
                ref Entry beforeLatest = ref _samples[(_start + _count - 2) % Capacity];
                float interval = latest.Timestamp - beforeLatest.Timestamp;
                if (interval <= 0f)
                    return latest.Position;

                // Forecast at most one input frame past the newest measured target so a
                // fast filter sitting near the raw pointer never starves the drive.
                float ahead = Mathf.Clamp((requestedTime - latest.Timestamp) / interval, 0f, 1f);
                return latest.Position + ((latest.Position - beforeLatest.Position) * ahead);
            }

            for (int i = 0; i < _count - 1; i += 1)
            {
                ref Entry from = ref _samples[(_start + i) % Capacity];
                ref Entry to = ref _samples[(_start + i + 1) % Capacity];
                if (requestedTime <= to.Timestamp)
                {
                    float span = to.Timestamp - from.Timestamp;
                    float t = span > 0f ? (requestedTime - from.Timestamp) / span : 0f;
                    return Vector3.LerpUnclamped(from.Position, to.Position, Mathf.Clamp01(t));
                }
            }

            return latest.Position;
        }

        internal void BlendToward(Vector3 target, float fraction)
        {
            for (int i = 0; i < _count; i += 1)
            {
                ref Vector3 position = ref _samples[(_start + i) % Capacity].Position;
                position = Vector3.LerpUnclamped(position, target, fraction);
            }
        }

        internal void Translate(Vector3 delta)
        {
            for (int i = 0; i < _count; i += 1)
            {
                _samples[(_start + i) % Capacity].Position += delta;
            }
        }

        private int LatestIndex()
        {
            return (_start + _count - 1) % Capacity;
        }

        private struct Entry
        {
            internal Vector3 Position;
            internal float Timestamp;

            internal Entry(Vector3 position, float timestamp)
            {
                Position = position;
                Timestamp = timestamp;
            }
        }
    }
}
