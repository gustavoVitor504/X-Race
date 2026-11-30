using UnityEngine;

/// Som do carro: motor com troca de marchas simulada (pitch pela velocidade/acelerador)
/// e batida (volume pela força do impacto). Adicionado automaticamente pelo RaceManager.
/// Sem clips definidos, usa os sons gerados pelo ProceduralAudio.
[RequireComponent(typeof(CarController))]
public class CarAudio : MonoBehaviour
{
    [Header("Motor")]
    [Tooltip("Loop do motor (opcional). Vazio = som gerado")]
    public AudioClip engineClip;
    [Range(0f, 1f)] public float engineVolume = 0.45f;
    public float minPitch = 0.55f;
    public float maxPitch = 2.1f;
    [Min(1)] public int gears = 5;

    [Header("Batida")]
    [Tooltip("Som de batida (opcional). Vazio = som gerado")]
    public AudioClip crashClip;
    [Range(0f, 1f)] public float crashVolume = 0.9f;
    [Tooltip("Velocidade de impacto mínima (m/s) para tocar a batida")]
    public float minImpact = 3f;
    [Tooltip("Velocidade de impacto (m/s) que toca no volume máximo")]
    public float fullImpact = 18f;

    [Header("3D")]
    [Tooltip("Abaixo dessa distância o som fica no volume total")]
    public float minDistance = 6f;
    public float maxDistance = 120f;

    CarController car;
    AudioSource engineSource, crashSource;
    float rpm;
    float lastCrashTime = -10f;

    void Start()
    {
        car = GetComponent<CarController>();

        engineSource = MakeSource("EngineAudio");
        engineSource.clip = engineClip ? engineClip : ProceduralAudio.EngineLoop;
        engineSource.loop = true;
        engineSource.volume = 0f;
        engineSource.Play();
        // começa em ponto aleatório do loop para os carros não soarem iguais
        engineSource.time = Random.Range(0f, engineSource.clip.length * 0.9f);

        crashSource = MakeSource("CrashAudio");
    }

    AudioSource MakeSource(string n)
    {
        var go = new GameObject(n);
        go.transform.SetParent(transform, false);
        var src = go.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.spatialBlend = 1f;               // 3D: bots longe soam mais baixo
        src.rolloffMode = AudioRolloffMode.Linear;
        src.minDistance = minDistance;
        src.maxDistance = maxDistance;
        src.dopplerLevel = 0.3f;
        return src;
    }

    void Update()
    {
        if (!car || !engineSource) return;

        // Marcha simulada: a rotação sobe dentro de cada faixa de velocidade e cai ao trocar
        float speed = Mathf.Abs(car.ForwardSpeed) * 3.6f;
        float gearSize = Mathf.Max(car.maxSpeedKmh, 1f) / gears;
        int gear = Mathf.Min((int)(speed / gearSize), gears - 1);
        float within = Mathf.Clamp01((speed - gear * gearSize) / gearSize);
        float target = gear == 0 ? Mathf.Lerp(0.15f, 1f, within) : Mathf.Lerp(0.45f, 1f, within);

        float throttle = Mathf.Abs(car.Throttle);
        if (!car.canDrive) throttle = 0f;
        // acelerando parado ou derrapando: giro sobe mais
        if (throttle > 0.1f && speed < 15f) target = Mathf.Max(target, 0.45f * throttle);
        if (car.IsDrifting) target = Mathf.Min(target + 0.15f, 1f);

        rpm = Mathf.Lerp(rpm, target, Time.deltaTime * (target > rpm ? 6f : 3f));
        engineSource.pitch = Mathf.Lerp(minPitch, maxPitch, rpm);
        float vol = engineVolume * Mathf.Lerp(0.45f, 1f, Mathf.Max(throttle, rpm * 0.6f));
        engineSource.volume = Mathf.Lerp(engineSource.volume, vol, Time.deltaTime * 8f);
    }

    void OnCollisionEnter(Collision c)
    {
        if (!crashSource) return;
        float impact = c.relativeVelocity.magnitude;
        if (impact < minImpact || Time.time - lastCrashTime < 0.25f) return;
        lastCrashTime = Time.time;

        crashSource.pitch = Random.Range(0.85f, 1.15f);
        float volume = crashVolume * Mathf.Clamp01(Mathf.InverseLerp(minImpact, fullImpact, impact) * 0.85f + 0.15f);
        crashSource.PlayOneShot(crashClip ? crashClip : ProceduralAudio.Crash, volume);
    }
}
