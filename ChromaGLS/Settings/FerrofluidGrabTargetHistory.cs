using UnityEngine;

namespace ChromaGLS.Settings
{
    // Average raw pointer positions at render cadence and resample the averaged path at physics cadence.
    internal sealed class FerrofluidGrabTargetHistory
    {
        internal const float WindowSeconds = 0.032f;
        private const int Capacity = 16;

        private readonly Entry[] _samples = new Entry[Capacity];
        private int _start;
        private int _count;

        internal void Clear()
        {
            _start = 0;
            _count = 0;
        }

        private void Record(Vector3 previous, Vector3 position, float stamp, float sampleDt)
        {
            if (_count == 0)
            {
                // The first sample seeds the pre-update position one period earlier so the
                // initial window spans real time instead of collapsing to a point.
                _samples[0] = new Entry(previous, stamp - Mathf.Max(0f, sampleDt));
                _samples[1] = new Entry(position, stamp);
                _start = 0;
                _count = 2;
                return;
            }

            int latest = LatestIndex();
            if (_samples[latest].Timestamp == stamp)
            {
                // A repeated stamp replaces the newest point rather than creating a
                // zero-time interval.
                _samples[latest] = new Entry(position, stamp);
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

            _samples[index] = new Entry(position, stamp);
        }

        internal Vector3 RecordAverage(Vector3 previous, Vector3 position, float stamp, float sampleDt)
        {
            Record(previous, position, stamp, sampleDt);
            Vector3 integral = Vector3.zero;
            Vector3 finish = position;
            float finishAge = 0f;
            for (int i = _count - 2; i >= 0; i--)
            {
                ref Entry start = ref _samples[(_start + i) % Capacity];
                float startAge = stamp - start.Timestamp;
                if (startAge >= WindowSeconds)
                {
                    float duration = WindowSeconds - finishAge;
                    float fraction = duration / (startAge - finishAge);
                    Vector3 boundary = Vector3.LerpUnclamped(finish, start.RawPosition, fraction);
                    integral += (boundary + finish) * (0.5f * duration);
                    finishAge = WindowSeconds;
                    break;
                }

                integral += (start.RawPosition + finish) * (0.5f * (startAge - finishAge));
                finish = start.RawPosition;
                finishAge = startAge;
            }

            // At the start of a grip, fill the unobserved part of the window with the initial pivot.
            integral += finish * (WindowSeconds - finishAge);
            ref Entry latest = ref _samples[LatestIndex()];
            latest.Position = integral / WindowSeconds;
            return latest.Position;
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

                // Keep the anchor moving between hand samples with at most one frame of forecast.
                float ahead = Mathf.Clamp((requestedTime - latest.Timestamp) / interval, 0f, 1f);
                return latest.Position + ((latest.Position - beforeLatest.Position) * ahead);
            }

            for (int i = _count - 2; i >= 0; i--)
            {
                ref Entry from = ref _samples[(_start + i) % Capacity];
                ref Entry to = ref _samples[(_start + i + 1) % Capacity];
                if (requestedTime >= from.Timestamp)
                {
                    float span = to.Timestamp - from.Timestamp;
                    float t = span > 0f ? (requestedTime - from.Timestamp) / span : 0f;
                    return Vector3.LerpUnclamped(from.Position, to.Position, Mathf.Clamp01(t));
                }
            }

            return latest.Position;
        }

        internal void Translate(Vector3 delta)
        {
            for (int i = 0; i < _count; i += 1)
            {
                ref Entry sample = ref _samples[(_start + i) % Capacity];
                sample.Position += delta;
                sample.RawPosition += delta;
            }
        }

        private int LatestIndex()
        {
            return (_start + _count - 1) % Capacity;
        }

        private struct Entry
        {
            internal Vector3 Position;
            internal Vector3 RawPosition;
            internal float Timestamp;

            internal Entry(Vector3 position, float timestamp)
            {
                Position = position;
                RawPosition = position;
                Timestamp = timestamp;
            }
        }
    }
}
