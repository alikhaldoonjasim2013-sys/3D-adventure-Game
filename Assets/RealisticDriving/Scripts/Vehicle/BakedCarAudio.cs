using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealisticDriving
{
    /// <summary>
    /// Car sound for web (WebGL) builds. Browsers can't run OnAudioFilterRead, so when the car
    /// spawns the CarSynth pre-renders short sound clips: the engine at four rpm points (on and
    /// off throttle), tyre squeal, wind, road, turbo whistle, horn and one-shot effects. While
    /// driving, the engine loops are cross-faded and pitch-shifted to follow the rpm, and the
    /// other loops follow their own inputs.
    /// </summary>
    public sealed class BakedCarAudio
    {
        const float LoopSeconds = 1f;
        const int SeamSamples = 2048;      // loop ends are cross-faded over this many samples
        const float WarmupSeconds = 0.25f; // lets the filters settle before a loop is recorded

        // Conditions the loops are recorded at; at runtime, pitch = current / recorded.
        const float WindRefSpeed = 70f, WindRefHz = 350f + WindRefSpeed * 14f;
        const float SquealRefHz = 780f + 260f;
        const float WhistleRefRpm = 6500f, WhistleRefHz = 2200f + 5200f;
        const float CrackleRpm = 4500f;
        const float RoadRefGain = 0.12f + 0.5f; // road loop recorded at full speed and roughness

        readonly int _sr;
        readonly float _master;
        readonly CarSpec _spec;
        readonly EngineVoice _voice;
        readonly float[] _bandRpm;
        readonly AudioSource[] _engineOn, _engineOff;
        readonly AudioSource _squeal, _wind, _road, _horn, _whistle, _effects, _crackleSource;
        readonly AudioClip _shiftClip, _impactClip, _blowoffClip, _crackleClip;
        readonly List<AudioClip> _clips = new List<AudioClip>();

        public BakedCarAudio(GameObject owner, CarSpec spec, EngineVoice voice, int sampleRate, float masterVolume)
        {
            _spec = spec;
            _voice = voice;
            _sr = sampleRate;
            _master = masterVolume;

            // The AudioSources go on a child object: Unity allows only one AudioSource on an object
            // whose script has OnAudioFilterRead (VehicleAudio), or it reports errors and mutes them.
            var host = new GameObject("PreRenderedSound");
            host.transform.SetParent(owner.transform, false);

            // Engine: four rpm points, each recorded at full throttle (on) and closed throttle (off).
            _bandRpm = new[] { spec.idleRpm, spec.redlineRpm * 0.4f, spec.redlineRpm * 0.7f, spec.limiterRpm };
            _engineOn = new AudioSource[_bandRpm.Length];
            _engineOff = new AudioSource[_bandRpm.Length];
            for (int b = 0; b < _bandRpm.Length; b++)
            {
                float rpm = _bandRpm[b];
                _engineOn[b] = AddLoop(host, BakeEngineLoop("EngineOn" + b, rpm, 1f));
                _engineOff[b] = AddLoop(host, BakeEngineLoop("EngineOff" + b, rpm, 0f));
            }

            _squeal = AddLoop(host, BakeLoop("Squeal", s => s.Hold(1000f, squeal: 1f, squealPitch: 1f), p => p.Squeal));
            _wind = AddLoop(host, BakeLoop("Wind", s => s.Hold(1000f, speed: WindRefSpeed), p => p.Wind));
            _road = AddLoop(host, BakeLoop("Road", s => s.Hold(1000f, speed: 30f, rough: 1f), p => p.Road));
            _horn = AddLoop(host, BakeLoop("Horn", s => s.Hold(1000f, horn: true), p => p.Horn));
            if (spec.turbo)
                _whistle = AddLoop(host, BakeLoop("Whistle", s => s.Hold(WhistleRefRpm, boost: 1f), p => p.Whistle));

            // One-shot effects, each started by its event and recorded until it has died away.
            _shiftClip = BakeOneShot("Shift", 0.3f, s => { s.Hold(1000f); s.TriggerShift(); }, p => p.Shift);
            _impactClip = BakeOneShot("Impact", 0.8f, s => { s.Hold(1000f); s.TriggerImpact(1f); }, p => p.Impact);
            _crackleClip = BakeOneShot("Crackle", 1.6f, s => { s.Hold(CrackleRpm); s.PopsOnly = true; s.TriggerCrackle(); }, p => p.Engine);
            if (spec.turbo)
                _blowoffClip = BakeOneShot("Blowoff", 1.5f, s => { s.Hold(1000f, boost: 1f); s.TriggerBlowoff(); }, p => p.Blowoff);

            _effects = AddSource(host);
            _crackleSource = AddSource(host);
        }

        /// <summary>Called every frame with the car's current state.</summary>
        public void Update(float rpm, float load, float throttle, float boost, float speed,
                           float squeal, float squealPitch, float rough, bool interior, bool horn)
        {
            // Engine: equal-power cross-fade between the two nearest rpm points, and between
            // the on- and off-throttle recordings by engine load.
            int band = 0;
            while (band < _bandRpm.Length - 2 && rpm > _bandRpm[band + 1]) band++;
            float t = Mathf.Clamp01((rpm - _bandRpm[band]) / (_bandRpm[band + 1] - _bandRpm[band]));
            float on = Mathf.Sqrt(Mathf.Clamp01(load)), off = Mathf.Sqrt(1f - Mathf.Clamp01(load));
            float engineGain = interior ? 0.7f : 1f; // the live synth muffles the engine in the cockpit
            for (int b = 0; b < _bandRpm.Length; b++)
            {
                float w = b == band ? Mathf.Cos(t * Mathf.PI * 0.5f)
                        : b == band + 1 ? Mathf.Sin(t * Mathf.PI * 0.5f)
                        : 0f;
                float pitch = Mathf.Max(0.05f, rpm / _bandRpm[b]);
                Set(_engineOn[b], w * on * engineGain, pitch);
                Set(_engineOff[b], w * off * engineGain, pitch);
            }

            Set(_squeal, squeal, (780f + 260f * squealPitch) / SquealRefHz);
            float spd = Mathf.Clamp01(speed / WindRefSpeed);
            Set(_wind, spd * spd * (interior ? 0.35f / 0.6f : 1f), (350f + speed * 14f) / WindRefHz);
            Set(_road, Mathf.Clamp01(speed / 30f) * (0.12f + rough * 0.5f) / RoadRefGain, 1f);
            Set(_horn, horn ? 1f : 0f, 1f);
            if (_whistle != null)
            {
                float hz = 2200f + 5200f * boost * Mathf.Clamp01(rpm / WhistleRefRpm);
                Set(_whistle, Mathf.Pow(Mathf.Clamp01(boost), 1.5f), hz / WhistleRefHz);
            }
        }

        public void PlayShift() { _effects.PlayOneShot(_shiftClip, 1f); }
        public void PlayImpact(float strength) { _effects.PlayOneShot(_impactClip, strength); }
        public void PlayBlowoff(float boost) { if (_blowoffClip != null) _effects.PlayOneShot(_blowoffClip, Mathf.Clamp01(boost)); }

        /// <summary>Overrun pops: only off throttle at high rpm, like the live synth.</summary>
        public void PlayCrackle(float rpm, float throttle)
        {
            if (throttle >= 0.08f || rpm <= 3200f) return;
            _crackleSource.pitch = rpm / CrackleRpm;
            _crackleSource.PlayOneShot(_crackleClip, 1f);
        }

        public void Dispose()
        {
            foreach (var clip in _clips) if (clip != null) UnityEngine.Object.Destroy(clip);
            _clips.Clear();
        }

        // ---- Recording ----

        CarSynth NewSynth() { return new CarSynth(_voice, _spec.turbo, _sr, _spec.idleRpm); }

        // Engine loops last a whole number of engine cycles, so the firing pulses line up at the seam.
        AudioClip BakeEngineLoop(string name, float rpm, float throttle)
        {
            float cycleSamples = _sr * 120f / rpm; // one cycle = two crank revolutions
            int cycles = Mathf.Max(1, Mathf.RoundToInt(_sr * LoopSeconds / cycleSamples));
            int length = Mathf.RoundToInt(cycles * cycleSamples);
            return BakeLoop(name, s => s.Hold(rpm, load: throttle, throttle: throttle), p => p.Engine + p.Intake, length);
        }

        AudioClip BakeLoop(string name, Action<CarSynth> setup, Func<CarSynth.Parts, float> pick, int length = 0)
        {
            if (length <= 0) length = Mathf.RoundToInt(_sr * LoopSeconds);
            var synth = NewSynth();
            setup(synth);
            synth.RenderPart(new float[Mathf.RoundToInt(_sr * WarmupSeconds)], pick);

            var data = new float[length + SeamSamples];
            synth.RenderPart(data, pick);
            // Seamless loop: fade the samples that follow the end into the start, so playback
            // wraps from the last sample straight into a continuation of it.
            for (int i = 0; i < SeamSamples; i++)
            {
                float k = (float)i / SeamSamples;
                data[i] = data[i] * k + data[length + i] * (1f - k);
            }
            Array.Resize(ref data, length);
            return MakeClip(name, data);
        }

        AudioClip BakeOneShot(string name, float seconds, Action<CarSynth> setup, Func<CarSynth.Parts, float> pick)
        {
            var synth = NewSynth();
            setup(synth);
            var data = new float[Mathf.RoundToInt(_sr * seconds)];
            synth.RenderPart(data, pick);
            return MakeClip(name, data);
        }

        AudioClip MakeClip(string name, float[] data)
        {
            // Same master volume and soft clipping as the live mix.
            for (int i = 0; i < data.Length; i++)
            {
                float x = data[i] * _master;
                data[i] = x / (1f + Mathf.Abs(x));
            }
            var clip = AudioClip.Create(name, data.Length, 1, _sr, false);
            clip.SetData(data, 0);
            _clips.Add(clip);
            return clip;
        }

        // ---- Playback ----

        static AudioSource AddSource(GameObject host)
        {
            var src = host.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.dopplerLevel = 0f;
            return src;
        }

        static AudioSource AddLoop(GameObject host, AudioClip clip)
        {
            var src = AddSource(host);
            src.clip = clip;
            src.loop = true;
            src.volume = 0f;
            src.Play();
            return src;
        }

        static void Set(AudioSource src, float volume, float pitch)
        {
            src.volume = Mathf.Clamp01(volume);
            src.pitch = Mathf.Max(0.05f, pitch);
        }
    }
}
