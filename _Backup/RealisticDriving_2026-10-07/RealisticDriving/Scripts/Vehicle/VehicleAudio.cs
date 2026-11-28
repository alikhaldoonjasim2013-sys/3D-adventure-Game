using UnityEngine;

namespace RealisticDriving
{
    /// <summary>
    /// Fully procedural vehicle audio (no sound files): exhaust pulse-train engine synthesis with
    /// per-engine firing character, intake roar, overrun crackle, turbo whistle and blow-off,
    /// tyre squeal, wind and road noise, gear-shift clunks and horn.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class VehicleAudio : MonoBehaviour
    {
        CarController car;
        AudioSource source;
        int sampleRate = 48000;

        // parameters written on the main thread, read on the audio thread
        volatile float pRpm = 800f, pLoad, pBoost, pSquealAmt, pSpeed, pHorn, pMaster = 1f;
        volatile int pBlowOff, pClunk, pCrackle;
        int cylinders = 6;
        float[] pulseAmp;
        float idleRpm = 800f, maxRpm = 7000f;
        bool turbo;
        float brightness = 1f;

        // audio-thread state
        float rpmS = 800f, loadS, boostS, squealS, speedS, hornS;
        double cyclePhase, whistlePhase, squealPhase, hornPhase1, hornPhase2;
        float[] jitter;
        uint rng = 0x9E3779B9u;
        float dcPrev, dcOut;
        Svf exhaust = new Svf(), intake = new Svf(), squealFilt = new Svf(), wind = new Svf(), road = new Svf(), blowFilt = new Svf(), crackleFilt = new Svf();
        float blowEnv, clunkEnv, crackleEnv, crackleTimer;
        int lastBlow, lastClunk, lastCrackle;
        float squealWobble;

        class Svf
        {
            float low, band;
            public float Low, Band, High;

            public void Process(float input, float cutoff, float damping, float sr)
            {
                float f = 2f * Mathf.Sin(Mathf.PI * Mathf.Min(cutoff, sr * 0.16f) / sr);
                low += f * band;
                float high = input - low - damping * band;
                band += f * high;
                Low = low; Band = band; High = high;
            }
        }

        public void Initialize(CarController controller)
        {
            car = controller;
            var s = car.Spec;
            cylinders = Mathf.Max(2, s.cylinders);
            idleRpm = s.idleRPM;
            maxRpm = s.revLimitRPM;
            turbo = s.forcedInduction;
            pulseAmp = new float[cylinders];
            jitter = new float[cylinders];
            for (int i = 0; i < cylinders; i++) { pulseAmp[i] = 1f; jitter[i] = 1f; }
            switch (s.soundCharacter)
            {
                case 1: // cross-plane V8: uneven bank pulses => burble
                    float[] v8 = { 1f, 0.62f, 0.95f, 0.7f, 1f, 0.58f, 0.9f, 0.74f };
                    for (int i = 0; i < cylinders; i++) pulseAmp[i] = v8[i % v8.Length];
                    brightness = 0.8f;
                    break;
                case 2: // flat-six: slightly uneven, metallic
                    float[] f6 = { 1f, 0.88f, 0.97f, 0.9f, 1f, 0.86f };
                    for (int i = 0; i < cylinders; i++) pulseAmp[i] = f6[i % f6.Length];
                    brightness = 1.35f;
                    break;
                case 3: // V10: even fire, bright rasp
                    for (int i = 0; i < cylinders; i++) pulseAmp[i] = i % 2 == 0 ? 1f : 0.9f;
                    brightness = 1.5f;
                    break;
                default:
                    brightness = cylinders <= 4 ? 1.1f : 1f;
                    break;
            }

            source = GetComponent<AudioSource>();
            sampleRate = AudioSettings.outputSampleRate;
            var clip = AudioClip.Create("silence", sampleRate, 1, sampleRate, false);
            clip.SetData(new float[sampleRate], 0);
            source.clip = clip;
            source.loop = true;
            source.spatialBlend = 0f;
            source.volume = 0.85f;
            source.playOnAwake = false;
            source.dopplerLevel = 0f;
            source.Play();

            car.Powertrain.OnShift += (from, to) => { pClunk++; if (turbo && pBoost > 0.4f) pBlowOff++; };
        }

        float prevThrottle;

        void Update()
        {
            if (car == null || car.Powertrain == null) return;
            var pt = car.Powertrain;
            pRpm = pt.Rpm;
            pLoad = pt.Load;
            pBoost = pt.Boost;
            pSpeed = car.SpeedKmh / 3.6f;
            pHorn = car.ControlsEnabled && car.Input != null && car.Input.Horn ? 1f : 0f;
            pMaster = Time.timeScale > 0f ? 1f : 0f;

            float thr = car.ThrottleInput;
            if (turbo && prevThrottle > 0.6f && thr < 0.15f && pt.Boost > 0.45f) pBlowOff++;
            if (prevThrottle > 0.5f && thr < 0.05f && pt.Rpm > maxRpm * 0.55f) pCrackle++;
            prevThrottle = thr;

            float squeal = 0f;
            for (int i = 0; i < 4; i++)
            {
                var st = car.State[i];
                if (!st.grounded) continue;
                float lat = Mathf.Clamp01((Mathf.Abs(st.slipAngleDeg) - 7f) / 12f);
                float lon = Mathf.Clamp01((Mathf.Abs(st.slipRatio) - 0.15f) / 0.4f);
                squeal = Mathf.Max(squeal, Mathf.Max(lat, lon));
            }
            if (car.SpeedKmh < 8f) squeal *= car.SpeedKmh / 8f;
            pSquealAmt = squeal;
        }

        float Rand()
        {
            rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
            return (rng & 0xFFFFFF) / 16777215f * 2f - 1f;
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            if (pulseAmp == null) return;
            float sr = sampleRate;
            float tRpm = pRpm, tLoad = pLoad, tBoost = pBoost, tSqueal = pSquealAmt, tSpeed = pSpeed, tHorn = pHorn, master = pMaster;
            if (pBlowOff != lastBlow) { lastBlow = pBlowOff; blowEnv = 1f; }
            if (pClunk != lastClunk) { lastClunk = pClunk; clunkEnv = 1f; }
            if (pCrackle != lastCrackle) { lastCrackle = pCrackle; crackleTimer = 1.4f; }

            int n = cylinders;
            for (int i = 0; i < data.Length; i += channels)
            {
                rpmS += (tRpm - rpmS) * 0.0025f;
                loadS += (tLoad - loadS) * 0.002f;
                boostS += (tBoost - boostS) * 0.001f;
                squealS += (tSqueal - squealS) * 0.0015f;
                speedS += (tSpeed - speedS) * 0.001f;
                hornS += (tHorn - hornS) * 0.01f;

                float rpmN = Mathf.Clamp01((rpmS - idleRpm) / (maxRpm - idleRpm));
                double cycleHz = rpmS / 120.0; // one 4-stroke cycle = two crank revolutions
                cyclePhase += cycleHz / sr;
                if (cyclePhase >= 1.0)
                {
                    cyclePhase -= 1.0;
                    float rough = Mathf.Lerp(0.18f, 0.05f, rpmN);
                    for (int k = 0; k < n; k++) jitter[k] = 1f + Rand() * rough;
                }

                // --- exhaust pulse train
                float cycleSec = (float)(1.0 / cycleHz);
                float tau = Mathf.Lerp(0.0022f, 0.0009f, loadS * 0.6f + rpmN * 0.4f);
                float pulse = 0f;
                for (int k = 0; k < n; k++)
                {
                    float x = (float)cyclePhase - k / (float)n;
                    if (x < 0f) x += 1f;
                    float t = x * cycleSec;
                    if (t < tau * 7f) pulse += pulseAmp[k] * jitter[k] * Mathf.Exp(-t / tau);
                }
                // DC blocker
                dcOut = pulse - dcPrev + 0.995f * dcOut;
                dcPrev = pulse;
                float p = dcOut;

                float cutoff = Mathf.Lerp(260f, 1700f, Mathf.Clamp01(loadS * 0.65f + rpmN * 0.45f)) * Mathf.Lerp(0.85f, 1.15f, brightness - 0.5f);
                exhaust.Process(p, cutoff, 0.55f, sr);
                float eng = exhaust.Low * 0.9f + exhaust.Band * 0.35f * brightness + exhaust.High * 0.04f * brightness * (0.3f + loadS);

                // intake / induction roar (load dependent filtered noise)
                float noise = Rand();
                intake.Process(noise, 400f + rpmN * 2200f, 0.9f, sr);
                eng += intake.Band * (0.05f + loadS * 0.25f) * (0.4f + rpmN);

                float vol = Mathf.Lerp(0.32f, 1f, loadS) * (0.45f + 0.55f * rpmN);
                eng *= vol * 0.55f;

                // overrun crackles
                float crackle = 0f;
                if (crackleTimer > 0f)
                {
                    crackleTimer -= 1f / sr;
                    if (Rand() > 0.9994f) crackleEnv = 0.7f + Rand() * 0.3f;
                }
                crackleEnv *= 0.9965f;
                crackleFilt.Process(Rand(), 1500f, 0.5f, sr);
                crackle = crackleFilt.Band * crackleEnv * 1.2f;

                // turbo whistle and blow-off
                float tb = 0f;
                if (turbo)
                {
                    whistlePhase += (2500.0 + boostS * 5500.0) / sr;
                    if (whistlePhase > 1.0) whistlePhase -= 1.0;
                    tb = Mathf.Sin((float)(whistlePhase * Mathf.PI * 2.0)) * boostS * boostS * 0.025f;
                    blowEnv *= 0.99985f;
                    blowFilt.Process(Rand(), 2800f, 0.6f, sr);
                    tb += blowFilt.Band * blowEnv * blowEnv * 0.22f;
                }

                // tyre squeal: tonal, wobbling
                squealWobble += (Rand() * 0.02f - squealWobble * 0.0005f);
                squealPhase += (820.0 + squealWobble * 120.0 + speedS * 2.0) / sr;
                if (squealPhase > 1.0) squealPhase -= 1.0;
                float sq = Mathf.Sin((float)(squealPhase * Mathf.PI * 2.0));
                sq = sq * 0.7f + Mathf.Sin((float)(squealPhase * Mathf.PI * 4.0)) * 0.2f;
                squealFilt.Process(Rand(), 1100f, 0.4f, sr);
                float squeal = (sq * 0.6f + squealFilt.Band * 0.6f) * squealS * squealS * 0.35f;

                // wind and road
                float spN = speedS / 70f;
                wind.Process(Rand(), 300f + speedS * 12f, 0.8f, sr);
                road.Process(Rand(), 90f + speedS * 1.5f, 0.7f, sr);
                float env = wind.Low * spN * spN * 0.35f + road.Low * Mathf.Clamp01(speedS / 30f) * 0.12f;

                // gear clunk
                clunkEnv *= 0.9985f;
                float clunk = Rand() * clunkEnv * clunkEnv * 0.12f;

                // horn (two-tone)
                float horn = 0f;
                if (hornS > 0.001f)
                {
                    hornPhase1 += 415.0 / sr; if (hornPhase1 > 1.0) hornPhase1 -= 1.0;
                    hornPhase2 += 498.0 / sr; if (hornPhase2 > 1.0) hornPhase2 -= 1.0;
                    horn = (Mathf.Sign(Mathf.Sin((float)(hornPhase1 * 6.2831853))) + Mathf.Sign(Mathf.Sin((float)(hornPhase2 * 6.2831853)))) * 0.06f * hornS;
                }

                float s = eng + crackle + tb + squeal + env + clunk + horn;
                s = (float)System.Math.Tanh(s * 1.3f) * 0.8f * master;
                for (int c = 0; c < channels; c++) data[i + c] += s;
            }
        }
    }
}
