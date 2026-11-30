using UnityEngine;

/// Sons gerados por código (sem arquivos de áudio): bipes do semáforo, motor e batida.
/// Usados quando nenhum AudioClip próprio foi colocado nos componentes.
public static class ProceduralAudio
{
    const int Rate = 44100;

    static AudioClip countdown, go, lap, finish, engine, crash;

    public static AudioClip CountdownBeep => countdown ? countdown : (countdown = Tone("Bipe", 440f, 0.28f, 0.5f));
    public static AudioClip GoBeep => go ? go : (go = Tone("Largada", 880f, 0.75f, 0.55f));
    public static AudioClip LapChime => lap ? lap : (lap = Notes("Volta", new[] { 660f, 990f }, 0.16f, 0.45f));
    public static AudioClip FinishFanfare => finish ? finish : (finish = Notes("Chegada", new[] { 523f, 659f, 784f, 1047f }, 0.18f, 0.5f));
    public static AudioClip EngineLoop => engine ? engine : (engine = MakeEngine());
    public static AudioClip Crash => crash ? crash : (crash = MakeCrash());

    // Bipe com leve harmônico (som de semáforo / cronômetro)
    static AudioClip Tone(string name, float freq, float duration, float volume)
    {
        int n = (int)(Rate * duration);
        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / Rate;
            float attack = Mathf.Clamp01(t / 0.01f);
            float release = Mathf.Clamp01((duration - t) / 0.06f);
            float s = Mathf.Sin(2f * Mathf.PI * freq * t) + 0.3f * Mathf.Sin(2f * Mathf.PI * freq * 2f * t);
            data[i] = s * attack * release * volume * 0.8f;
        }
        return Make(name, data);
    }

    // Sequência rápida de notas
    static AudioClip Notes(string name, float[] freqs, float noteLength, float volume)
    {
        float duration = noteLength * freqs.Length + 0.35f;
        int n = (int)(Rate * duration);
        var data = new float[n];
        for (int k = 0; k < freqs.Length; k++)
        {
            int start = (int)(k * noteLength * Rate);
            bool last = k == freqs.Length - 1;
            float len = last ? noteLength + 0.35f : noteLength;
            for (int i = 0; i < (int)(len * Rate) && start + i < n; i++)
            {
                float t = (float)i / Rate;
                float env = Mathf.Clamp01(t / 0.008f) * Mathf.Exp(-t * (last ? 3.5f : 9f));
                float s = Mathf.Sin(2f * Mathf.PI * freqs[k] * t) + 0.25f * Mathf.Sin(2f * Mathf.PI * freqs[k] * 3f * t);
                data[start + i] += s * env * volume * 0.7f;
            }
        }
        return Make(name, data);
    }

    // Loop de motor: 1 s com número inteiro de ciclos para não "estalar" na emenda.
    // A rotação é simulada mudando o pitch do AudioSource.
    static AudioClip MakeEngine()
    {
        const float f0 = 50f;
        int n = Rate; // 1 segundo
        var data = new float[n];
        var rng = new System.Random(7);
        float noiseLp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / Rate;
            float w = 2f * Mathf.PI * f0 * t;
            // harmônicos de um motor a combustão + pulsos de explosão
            float s = Mathf.Sin(w) * 1.0f
                    + Mathf.Sin(2f * w + 0.4f) * 0.7f
                    + Mathf.Sin(3f * w + 1.1f) * 0.45f
                    + Mathf.Sin(4f * w + 0.2f) * 0.3f
                    + Mathf.Sin(6f * w) * 0.15f;
            float pulse = 0.65f + 0.35f * Mathf.Sin(2f * Mathf.PI * (f0 * 0.5f) * t); // 25 Hz, ciclos inteiros
            noiseLp += ((float)rng.NextDouble() * 2f - 1f - noiseLp) * 0.15f;
            s = s * pulse + noiseLp * 0.6f;
            data[i] = (float)System.Math.Tanh(s * 0.9f) * 0.55f; // saturação = ronco
        }
        return Make("Motor", data);
    }

    // Batida: estrondo grave + ruído de impacto + lata vibrando
    static AudioClip MakeCrash()
    {
        float duration = 0.9f;
        int n = (int)(Rate * duration);
        var data = new float[n];
        var rng = new System.Random(3);
        float lp = 0f;
        float peak = 0.0001f;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / Rate;
            float noise = (float)rng.NextDouble() * 2f - 1f;
            lp += (noise - lp) * 0.35f;
            float thump = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(90f, 45f, t / duration) * t) * Mathf.Exp(-t * 11f);
            float body = lp * Mathf.Exp(-t * 7f);
            float metal = (Mathf.Sin(2f * Mathf.PI * 1250f * t)
                         + 0.6f * Mathf.Sin(2f * Mathf.PI * 2730f * t)
                         + 0.4f * Mathf.Sin(2f * Mathf.PI * 4110f * t)) * Mathf.Exp(-t * 8f) * 0.22f;
            float rattle = t > 0.07f ? lp * Mathf.Exp(-(t - 0.07f) * 14f) * 0.5f : 0f; // pedaços caindo
            float s = body * 0.8f + thump * 1.1f + metal + rattle;
            data[i] = s;
            peak = Mathf.Max(peak, Mathf.Abs(s));
        }
        for (int i = 0; i < n; i++) data[i] = data[i] / peak * 0.9f;
        return Make("Batida", data);
    }

    static AudioClip Make(string name, float[] data)
    {
        var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
