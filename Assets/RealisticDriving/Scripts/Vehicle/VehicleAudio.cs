using UnityEngine;

namespace RealisticDriving
{
    /// <summary>RBJ biquad filter (audio-thread safe, allocation free).</summary>
    public struct Biquad
    {
        float b0, b1, b2, a1, a2, z1, z2;

        public void SetBandpass(float freq, float q, float sr)
        {
            float w = 2f * Mathf.PI * Mathf.Clamp(freq, 10f, sr * 0.45f) / sr;
            float alpha = Mathf.Sin(w) / (2f * q);
            float a0 = 1f + alpha;
            b0 = alpha / a0; b1 = 0f; b2 = -alpha / a0;
            a1 = -2f * Mathf.Cos(w) / a0; a2 = (1f - alpha) / a0;
        }

        public void SetLowpass(float freq, float q, float sr)
        {
            float w = 2f * Mathf.PI * Mathf.Clamp(freq, 10f, sr * 0.45f) / sr;
            float alpha = Mathf.Sin(w) / (2f * q);
            float cw = Mathf.Cos(w);
            float a0 = 1f + alpha;
            b0 = (1f - cw) * 0.5f / a0; b1 = (1f - cw) / a0; b2 = b0;
            a1 = -2f * cw / a0; a2 = (1f - alpha) / a0;
        }

        public void SetHighpass(float freq, float q, float sr)
        {
            float w = 2f * Mathf.PI * Mathf.Clamp(freq, 10f, sr * 0.45f) / sr;
            float alpha = Mathf.Sin(w) / (2f * q);
            float cw = Mathf.Cos(w);
            float a0 = 1f + alpha;
            b0 = (1f + cw) * 0.5f / a0; b1 = -(1f + cw) / a0; b2 = b0;
            a1 = -2f * cw / a0; a2 = (1f - alpha) / a0;
        }

        public float Process(float x)
        {
            float y = b0 * x + z1;
            z1 = b1 * x - a1 * y + z2;
            z2 = b2 * x - a2 * y;
            if (float.IsNaN(y) || y > 1e4f || y < -1e4f) { z1 = z2 = 0f; return 0f; }
            return y;
        }
    }

    /// <summary>The sound character of one engine layout.</summary>
    public sealed class EngineVoice
    {
        public float[] Pattern;
        public float[] ResFreq, ResQ, ResGain;
        public float LpIdle, LpOpen;
        public float Noise, PulseGain, Sub, Crackle, Volume;

        public static EngineVoice For(EngineSoundType t)
        {
            switch (t)
            {
                case EngineSoundType.Inline4:
                    return new EngineVoice
                    {
                        Pattern = new[] { 1f, 0.9f, 0.97f, 0.88f },
                        ResFreq = new[] { 115f, 420f, 1500f }, ResQ = new[] { 1.3f, 2.2f, 3f }, ResGain = new[] { 0.55f, 0.35f, 0.16f },
                        LpIdle = 900f, LpOpen = 4200f, Noise = 0.11f, PulseGain = 0.55f, Sub = 0.04f, Crackle = 0.04f, Volume = 1.0f,
                    };
                case EngineSoundType.FlatSix:
                    return new EngineVoice
                    {
                        Pattern = new[] { 1f, 0.8f, 0.96f, 0.84f, 0.98f, 0.79f },
                        ResFreq = new[] { 130f, 680f, 2300f }, ResQ = new[] { 1.2f, 3f, 5f }, ResGain = new[] { 0.5f, 0.48f, 0.26f },
                        LpIdle = 1300f, LpOpen = 6500f, Noise = 0.08f, PulseGain = 0.5f, Sub = 0.12f, Crackle = 0.08f, Volume = 0.95f,
                    };
                case EngineSoundType.V6:
                    return new EngineVoice
                    {
                        Pattern = new[] { 1f, 0.9f, 0.96f, 0.87f, 0.98f, 0.91f },
                        ResFreq = new[] { 125f, 480f, 1650f }, ResQ = new[] { 1.3f, 2.2f, 3.5f }, ResGain = new[] { 0.55f, 0.36f, 0.18f },
                        LpIdle = 1000f, LpOpen = 4600f, Noise = 0.13f, PulseGain = 0.55f, Sub = 0.06f, Crackle = 0.05f, Volume = 1.0f,
                    };
                case EngineSoundType.V8CrossPlane:
                    return new EngineVoice
                    {
                        Pattern = new[] { 1f, 0.6f, 0.95f, 0.68f, 0.88f, 0.57f, 1f, 0.66f },
                        ResFreq = new[] { 82f, 290f, 920f }, ResQ = new[] { 1f, 1.8f, 2.5f }, ResGain = new[] { 0.8f, 0.36f, 0.15f },
                        LpIdle = 650f, LpOpen = 3200f, Noise = 0.1f, PulseGain = 0.62f, Sub = 0.32f, Crackle = 0.1f, Volume = 1.05f,
                    };
                case EngineSoundType.V10:
                    return new EngineVoice
                    {
                        Pattern = new[] { 1f, 0.93f, 0.98f, 0.9f, 0.97f, 0.92f, 1f, 0.9f, 0.96f, 0.94f },
                        ResFreq = new[] { 165f, 720f, 2700f }, ResQ = new[] { 1.5f, 3f, 5f }, ResGain = new[] { 0.45f, 0.46f, 0.32f },
                        LpIdle = 1600f, LpOpen = 8500f, Noise = 0.07f, PulseGain = 0.48f, Sub = 0.05f, Crackle = 0.1f, Volume = 0.9f,
                    };
                default: // Inline6
                    return new EngineVoice
                    {
                        Pattern = new[] { 1f, 0.95f, 0.98f, 0.93f, 0.99f, 0.96f },
                        ResFreq = new[] { 140f, 540f, 1900f }, ResQ = new[] { 1.4f, 2.5f, 4f }, ResGain = new[] { 0.5f, 0.42f, 0.22f },
                        LpIdle = 1150f, LpOpen = 5200f, Noise = 0.09f, PulseGain = 0.5f, Sub = 0.03f, Crackle = 0.06f, Volume = 0.95f,
                    };
            }
        }
    }

    /// <summary>
    /// Synthesized car sound. The engine is modelled as a train of combustion pulses at the firing
    /// frequency (with per-cylinder amplitude patterns that create the character of each engine
    /// layout) exciting exhaust resonances, followed by a load-dependent muffler filter.
    ///
    /// Used two ways: in real time from OnAudioFilterRead (desktop and editor), and offline to
    /// pre-render loops for web builds, which can't run OnAudioFilterRead (see BakedCarAudio).
    /// </summary>
    public sealed class CarSynth
    {
        /// <summary>One output sample, split into the separate sounds that make up the mix.</summary>
        public struct Parts
        {
            public float Engine, Intake, Whistle, Blowoff, Squeal, Wind, Road, Shift, Impact, Horn;
        }

        readonly EngineVoice _v;
        readonly float _sr;
        readonly bool _turbo;

        // Inputs written by the main thread, read by the audio thread.
        public volatile float Rpm, Load, Throttle, Boost, Speed, Squeal, SquealPitch, Rough, Volume = 1f;
        public volatile bool Interior, Horn;
        volatile int _shiftEvents, _blowoffEvents, _impactEvents, _crackleEvents;
        volatile float _impactStrength;

        /// <summary>When true the engine outputs only its overrun pops (used to pre-render the crackle).</summary>
        public bool PopsOnly;

        // Synth state (audio thread)
        double _crank;
        int _lastFire = -1;
        float _pulse, _subPulse, _rpmS, _loadS, _thrS, _boostS, _speedS, _squealS, _volS;
        readonly Biquad[] _res = new Biquad[3];
        Biquad _muffler, _muffler2, _dc, _intake, _whistleBp, _blowBp, _squealBp, _squealBp2, _windLp, _roadLp, _impactLp, _hornLp;
        FastRandom _rng = new FastRandom(1234);
        float _whistlePhase, _blowEnv, _shiftEnv, _shiftPhase, _impactEnv, _crackEnv, _hornPh1, _hornPh2, _vibPh;
        int _seenShift, _seenBlow, _seenImpact, _seenCrackle;
        int _filterCounter;

        // Inputs captured once per audio buffer.
        float _tRpm, _tLoad, _tThr, _tBoost, _tSpeed, _tSq, _tVol;
        bool _tInterior;

        public CarSynth(EngineVoice voice, bool turbo, float sampleRate, float idleRpm)
        {
            _v = voice;
            _turbo = turbo;
            _sr = sampleRate;
            for (int i = 0; i < 3; i++) _res[i].SetBandpass(_v.ResFreq[i], _v.ResQ[i], _sr);
            _dc.SetHighpass(25f, 0.707f, _sr);
            _intake.SetBandpass(1800f, 1.2f, _sr);
            _whistleBp.SetBandpass(6000f, 6f, _sr);
            _blowBp.SetBandpass(3200f, 1.4f, _sr);
            _squealBp.SetBandpass(900f, 9f, _sr);
            _squealBp2.SetBandpass(1800f, 6f, _sr);
            _windLp.SetLowpass(500f, 0.7f, _sr);
            _roadLp.SetLowpass(220f, 0.7f, _sr);
            _impactLp.SetLowpass(500f, 0.9f, _sr);
            _hornLp.SetLowpass(2500f, 0.8f, _sr);
            _muffler.SetLowpass(_v.LpIdle, 0.8f, _sr);
            _muffler2.SetLowpass(_v.LpIdle * 1.6f, 0.6f, _sr);
            _rpmS = idleRpm;
        }

        public void TriggerShift() { _shiftEvents++; }
        public void TriggerBlowoff() { _blowoffEvents++; }
        public void TriggerCrackle() { _crackleEvents++; }
        public void TriggerImpact(float strength) { _impactStrength = strength; _impactEvents++; }

        /// <summary>Real-time output: fills an audio buffer with the full mix.</summary>
        public void Render(float[] data, int channels, float masterVolume)
        {
            BeginBuffer();
            int frames = data.Length / channels;
            for (int i = 0; i < frames; i++)
            {
                Step(out Parts p);
                float mix = p.Engine + p.Intake + (p.Whistle + p.Blowoff) + p.Squeal + p.Wind + p.Road + p.Shift + p.Impact + p.Horn;
                mix *= masterVolume * _volS;
                // Soft clip.
                mix = mix / (1f + Mathf.Abs(mix));
                int o = i * channels;
                for (int c = 0; c < channels; c++) data[o + c] = mix;
            }
        }

        /// <summary>
        /// Offline use: fixes every input at the given values (no smoothing towards them).
        /// </summary>
        public void Hold(float rpm, float load = 0f, float throttle = 0f, float boost = 0f, float speed = 0f,
                         float squeal = 0f, float squealPitch = 0f, float rough = 0f, bool horn = false)
        {
            Rpm = _rpmS = rpm;
            Load = _loadS = load;
            Throttle = _thrS = throttle;
            Boost = _boostS = boost;
            Speed = _speedS = speed;
            Squeal = _squealS = squeal;
            SquealPitch = squealPitch;
            Rough = rough;
            Horn = horn;
            Interior = false;
            Volume = _volS = 1f;
        }

        /// <summary>Offline use: renders samples into a buffer, keeping only the chosen part(s).</summary>
        public void RenderPart(float[] buffer, System.Func<Parts, float> pick)
        {
            BeginBuffer();
            for (int i = 0; i < buffer.Length; i++)
            {
                Step(out Parts p);
                buffer[i] = pick(p);
            }
        }

        // Picks up events and captures the inputs, once per buffer.
        void BeginBuffer()
        {
            if (_seenShift != _shiftEvents) { _seenShift = _shiftEvents; _shiftEnv = 1f; _shiftPhase = 0f; }
            if (_seenBlow != _blowoffEvents) { _seenBlow = _blowoffEvents; _blowEnv = Mathf.Max(_blowEnv, _boostS); }
            if (_seenImpact != _impactEvents) { _seenImpact = _impactEvents; _impactEnv = Mathf.Max(_impactEnv, _impactStrength); }
            if (_seenCrackle != _crackleEvents) { _seenCrackle = _crackleEvents; _crackEnv = 1f; }

            _tRpm = Rpm; _tLoad = Load; _tThr = Throttle; _tBoost = Boost; _tSpeed = Speed; _tSq = Squeal;
            _tInterior = Interior;
            _tVol = Volume;
        }

        // Computes one sample.
        void Step(out Parts p)
        {
            var v = _v;
            float sr = _sr;
            int cyl = v.Pattern.Length;

            // Parameter smoothing per sample.
            _rpmS += (_tRpm - _rpmS) * 0.002f;
            _loadS += (_tLoad - _loadS) * 0.0015f;
            _thrS += (_tThr - _thrS) * 0.002f;
            _boostS += (_tBoost - _boostS) * 0.001f;
            _speedS += (_tSpeed - _speedS) * 0.001f;
            _squealS += (_tSq - _squealS) * 0.0015f;
            _volS += (_tVol - _volS) * 0.001f;

            if (--_filterCounter <= 0)
            {
                _filterCounter = 64;
                float rpmFrac = Mathf.Clamp01(_rpmS / 8000f);
                float cutoff = Mathf.Lerp(v.LpIdle, v.LpOpen, Mathf.Clamp01(_thrS * 0.7f + _loadS * 0.3f)) * (0.65f + 0.6f * rpmFrac);
                if (_tInterior) cutoff *= 0.55f;
                _muffler.SetLowpass(cutoff, 0.75f, sr);
                _muffler2.SetLowpass(cutoff * 1.7f, 0.6f, sr);
                _windLp.SetLowpass(350f + _speedS * 14f, 0.7f, sr);
                _squealBp.SetBandpass(780f + 260f * SquealPitch + 60f * Mathf.Sin(_vibPh), 9f, sr);
            }

            // ---- Engine: firing pulses
            float crankHz = Mathf.Max(5f, _rpmS) / 60f;
            _crank += crankHz / sr;
            if (_crank >= 2.0) _crank -= 2.0;
            float cyclePos = (float)(_crank * 0.5);
            int fireIndex = (int)(cyclePos * cyl) % cyl;
            float excite = 0f, pop = 0f;
            if (fireIndex != _lastFire)
            {
                _lastFire = fireIndex;
                float jitter = 1f + _rng.NextSigned() * 0.07f;
                float amp = v.Pattern[fireIndex] * (0.3f + 0.7f * _loadS) * jitter;
                excite = amp;
                _pulse = Mathf.Max(_pulse, amp);
                if (fireIndex == 0) _subPulse = 1f;
                // Overrun crackle: occasional unburnt fuel pops off throttle at high rpm.
                if (_thrS < 0.08f && _rpmS > 3200f && _crackEnv > 0.02f && _rng.Chance(v.Crackle * 2.5f))
                    pop = _rng.Range(1.2f, 2.6f);
                excite += pop;
            }
            float firingHz = crankHz * cyl * 0.5f;
            float decay = Mathf.Exp(-firingHz * 3.2f / sr);
            _pulse *= decay;
            _subPulse *= Mathf.Exp(-crankHz * 1.4f / sr);

            float noise = _rng.NextSigned();
            float src = PopsOnly
                ? pop * 0.9f
                : (_pulse - 0.35f) * v.PulseGain + excite * 0.9f + noise * v.Noise * (0.25f + _loadS);
            float res = 0f;
            for (int r = 0; r < 3; r++) res += _res[r].Process(src) * v.ResGain[r];
            float sub = PopsOnly ? 0f : (_subPulse - 0.3f) * v.Sub;
            float engine = _muffler2.Process(_muffler.Process(src * 0.35f + res * 2.2f + sub));
            float level = (0.35f + 0.65f * _loadS) * (0.45f + 0.55f * Mathf.Clamp01(_rpmS / 6000f));
            engine *= level * v.Volume * 2.2f;
            p.Engine = _dc.Process(engine);
            _crackEnv *= 0.99995f;

            // ---- Intake / induction roar
            p.Intake = _intake.Process(noise) * 0.05f * _thrS * Mathf.Clamp01(_rpmS / 7000f);

            // ---- Turbo whistle and blow-off valve
            p.Whistle = 0f;
            p.Blowoff = 0f;
            if (_turbo)
            {
                float wf = 2200f + 5200f * _boostS * Mathf.Clamp01(_rpmS / 6500f);
                _whistlePhase += wf / sr;
                if (_whistlePhase > 1f) _whistlePhase -= 1f;
                p.Whistle = Mathf.Sin(_whistlePhase * 6.2831853f) * 0.018f * _boostS * _boostS
                          + _whistleBp.Process(noise) * 0.03f * _boostS;
                if (_blowEnv > 0.001f)
                {
                    p.Blowoff = _blowBp.Process(noise) * _blowEnv * 0.5f;
                    _blowEnv *= Mathf.Exp(-4.5f / sr);
                }
            }

            // ---- Tires, wind, road
            _vibPh += 6.5f / sr * 6.2831853f;
            if (_vibPh > 6.2831853f) _vibPh -= 6.2831853f;
            p.Squeal = (_squealBp.Process(noise) * 1.6f + _squealBp2.Process(noise) * 0.5f) * _squealS * 0.55f;
            float spd = Mathf.Clamp01(_speedS / 70f);
            p.Wind = _windLp.Process(noise) * spd * spd * (_tInterior ? 0.35f : 0.6f);
            p.Road = _roadLp.Process(noise) * Mathf.Clamp01(_speedS / 30f) * (0.12f + Rough * 0.5f);

            // ---- Gear shift clunk
            p.Shift = 0f;
            if (_shiftEnv > 0.001f)
            {
                _shiftPhase += 55f / sr;
                p.Shift = Mathf.Sin(_shiftPhase * 6.2831853f) * _shiftEnv * 0.18f;
                _shiftEnv *= Mathf.Exp(-28f / sr);
            }

            // ---- Impacts
            p.Impact = 0f;
            if (_impactEnv > 0.001f)
            {
                p.Impact = _impactLp.Process(noise) * _impactEnv * 2.4f;
                _impactEnv *= Mathf.Exp(-9f / sr);
            }

            // ---- Horn (dual tone)
            p.Horn = 0f;
            if (Horn)
            {
                _hornPh1 += 415f / sr; if (_hornPh1 > 1f) _hornPh1 -= 1f;
                _hornPh2 += 498f / sr; if (_hornPh2 > 1f) _hornPh2 -= 1f;
                p.Horn = _hornLp.Process((_hornPh1 < 0.5f ? 0.5f : -0.5f) + (_hornPh2 < 0.5f ? 0.5f : -0.5f)) * 0.22f;
            }
        }
    }

    /// <summary>
    /// The player car's sound. On desktop and in the editor the CarSynth runs live in
    /// OnAudioFilterRead. Web builds can't run OnAudioFilterRead, so there BakedCarAudio
    /// plays loops that the same CarSynth pre-renders when the car spawns.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class VehicleAudio : MonoBehaviour
    {
        public float MasterVolume = 0.55f;
        public bool InteriorView;

        VehicleController _car;
        CarSynth _synth;        // live sound (desktop, editor)
        BakedCarAudio _baked;   // pre-rendered sound (web)
        volatile bool _ready;
        bool _horn;
        int _lastShiftCount, _lastBackfireCount;

        static bool UsePreRenderedSound { get { return Application.platform == RuntimePlatform.WebGLPlayer; } }

        public void Initialize(VehicleController car)
        {
            _car = car;
            var voice = EngineVoice.For(car.Spec.soundType);
            int sampleRate = AudioSettings.outputSampleRate;

            if (UsePreRenderedSound)
            {
                _baked = new BakedCarAudio(gameObject, car.Spec, voice, sampleRate, MasterVolume);
                _ready = true;
            }
            else
            {
                _synth = new CarSynth(voice, car.Spec.turbo, sampleRate, car.Spec.idleRpm);
                var src = GetComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = true;
                src.spatialBlend = 0f;
                src.dopplerLevel = 0f;
                src.volume = 1f;
                src.clip = AudioClip.Create("SynthCarrier", sampleRate, 1, sampleRate, false);
                _ready = true;
                src.Play();
            }
            car.OnImpact += HandleImpact;
        }

        void HandleImpact(Collision c, float speed)
        {
            if (speed < 1.5f) return;
            float strength = Mathf.Clamp01(speed / 15f);
            if (_synth != null) _synth.TriggerImpact(strength);
            else if (_baked != null) _baked.PlayImpact(strength);
        }

        public void SetHorn(bool on)
        {
            _horn = on;
            if (_synth != null) _synth.Horn = on;
        }

        void Update()
        {
            if (!_ready || _car == null || _car.Powertrain == null) return;
            var pt = _car.Powertrain;
            float rpm = pt.Rpm;
            float torqueFrac = Mathf.Clamp01(pt.EngineTorqueOut / Mathf.Max(1f, _car.Spec.maxTorqueNm));
            float load = Mathf.Clamp01(Mathf.Max(pt.AppliedThrottle * 0.9f, torqueFrac));
            float throttle = pt.AppliedThrottle;
            float boost = pt.Boost;
            float speed = Mathf.Abs(_car.ForwardSpeed);

            float squeal = 0f, rough = 0f;
            foreach (var w in _car.Wheels)
            {
                if (w == null || !w.Grounded) continue;
                float s = Mathf.Clamp01((w.NormalizedSlip - 0.85f) * 1.1f) * Mathf.Clamp01(w.Load / (w.CornerMass * 9.81f));
                if (w.OffRoad) { rough = Mathf.Max(rough, 1f); s *= 0.25f; }
                squeal = Mathf.Max(squeal, s * Mathf.Clamp01(w.SlidingSpeed / 3f));
            }
            float squealPitch = Mathf.Clamp01(speed / 40f);

            bool shifted = pt.ShiftCount != _lastShiftCount;
            _lastShiftCount = pt.ShiftCount;
            bool backfired = pt.BackfireCount != _lastBackfireCount;
            _lastBackfireCount = pt.BackfireCount;
            bool blowoff = backfired && _car.Spec.turbo && pt.Boost > 0.25f;

            if (_synth != null)
            {
                _synth.Rpm = rpm;
                _synth.Load = load;
                _synth.Throttle = throttle;
                _synth.Boost = boost;
                _synth.Speed = speed;
                _synth.Interior = InteriorView;
                _synth.Volume = AudioListener.pause ? 0f : 1f;
                _synth.Squeal = squeal;
                _synth.SquealPitch = squealPitch;
                _synth.Rough = rough;
                if (shifted) _synth.TriggerShift();
                if (blowoff) _synth.TriggerBlowoff();
                if (backfired) _synth.TriggerCrackle();
            }
            else if (_baked != null)
            {
                _baked.Update(rpm, load, throttle, boost, speed, squeal, squealPitch, rough, InteriorView, _horn);
                if (shifted) _baked.PlayShift();
                if (blowoff) _baked.PlayBlowoff(boost);
                if (backfired) _baked.PlayCrackle(rpm, throttle);
            }
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            var synth = _synth;
            if (!_ready || synth == null) { System.Array.Clear(data, 0, data.Length); return; }
            synth.Render(data, channels, MasterVolume);
        }

        void OnDestroy()
        {
            _ready = false;
            if (_car != null) _car.OnImpact -= HandleImpact;
            if (_baked != null) _baked.Dispose();
        }
    }
}
