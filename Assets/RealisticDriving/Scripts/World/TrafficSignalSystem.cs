using System.Collections.Generic;
using UnityEngine;

namespace RealisticDriving
{
    public enum SignalState { Green, Yellow, Red }

    /// <summary>
    /// Runs a two-phase cycle (north-south, then east-west) at every intersection with a
    /// coordinated offset, and swaps lamp materials when a head changes state.
    /// </summary>
    public sealed class TrafficSignalSystem : MonoBehaviour
    {
        public float GreenTime = 16f;
        public float YellowTime = 3.5f;
        public float AllRedTime = 1.5f;

        CityLayout _layout;
        PropFactory _props;
        readonly Dictionary<int, SignalIntersection> _nodes = new Dictionary<int, SignalIntersection>();
        readonly Dictionary<int, float> _offsets = new Dictionary<int, float>();
        readonly Dictionary<int, int> _lastState = new Dictionary<int, int>();
        float _time;

        float Cycle { get { return 2f * (GreenTime + YellowTime + AllRedTime); } }

        public void Initialize(CityLayout layout, PropFactory props, List<SignalIntersection> intersections)
        {
            _layout = layout;
            _props = props;
            foreach (var n in intersections)
            {
                int idx = n.I * layout.Lines + n.J;
                _nodes[idx] = n;
                _offsets[idx] = ((n.I + n.J) * 4.5f) % Cycle;
            }
            _time = Random.Range(0f, Cycle);
            UpdateLamps(true);
        }

        public SignalState GetState(int node, int axis)
        {
            float off;
            if (!_offsets.TryGetValue(node, out off)) return SignalState.Green;
            float t = Mathf.Repeat(_time + off, Cycle);
            float phase = GreenTime + YellowTime + AllRedTime;
            int activeAxis = t < phase ? 0 : 1;
            float local = t < phase ? t : t - phase;
            if (axis != activeAxis) return SignalState.Red;
            if (local < GreenTime) return SignalState.Green;
            if (local < GreenTime + YellowTime) return SignalState.Yellow;
            return SignalState.Red;
        }

        /// <summary>Seconds until this axis next turns red (0 if already red).</summary>
        public float TimeToRed(int node, int axis)
        {
            float off;
            if (!_offsets.TryGetValue(node, out off)) return 99f;
            float t = Mathf.Repeat(_time + off, Cycle);
            float phase = GreenTime + YellowTime + AllRedTime;
            float start = axis == 0 ? 0f : phase;
            float local = t - start;
            if (local < 0f || local > GreenTime + YellowTime) return 0f;
            return GreenTime + YellowTime - local;
        }

        void Update()
        {
            if (_layout == null) return;
            _time += Time.deltaTime;
            UpdateLamps(false);
        }

        void UpdateLamps(bool force)
        {
            foreach (var kv in _nodes)
            {
                var s0 = GetState(kv.Key, 0);
                var s1 = GetState(kv.Key, 1);
                int code = (int)s0 * 3 + (int)s1;
                int last;
                if (!force && _lastState.TryGetValue(kv.Key, out last) && last == code) continue;
                _lastState[kv.Key] = code;
                Apply(kv.Value.Axis[0], s0);
                Apply(kv.Value.Axis[1], s1);
            }
        }

        void Apply(List<SignalHeadSet> sets, SignalState s)
        {
            foreach (var set in sets)
                foreach (var head in set.Heads)
                {
                    if (head.Length < 3) continue;
                    head[0].sharedMaterial = s == SignalState.Red ? _props.SignalRedOn : _props.SignalRedOff;
                    head[1].sharedMaterial = s == SignalState.Yellow ? _props.SignalYellowOn : _props.SignalYellowOff;
                    head[2].sharedMaterial = s == SignalState.Green ? _props.SignalGreenOn : _props.SignalGreenOff;
                }
        }
    }
}
