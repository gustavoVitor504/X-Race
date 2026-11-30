using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// Piloto automático: segue o AIPath, freia antes das curvas, respeita o carro da frente,
/// só ultrapassa quando o lado está livre e se recupera quando bate ou capota.
/// Fica também no carro do jogador (só para medir a posição na pista e para o respawn).
[DefaultExecutionOrder(-10)]
[RequireComponent(typeof(CarController))]
public class CarAI : MonoBehaviour
{
    public static readonly List<CarAI> All = new List<CarAI>();

    public AIPath path;

    [Header("Habilidade")]
    [Tooltip("Fração da velocidade máxima que o bot usa (0.8 = mais lento, 1 = máximo)")]
    [Range(0.5f, 1.1f)] public float skill = 0.95f;
    [Tooltip("Quanto o bot reduz nas curvas (maior = mais cuidadoso)")]
    [Range(0f, 1f)] public float cornerCaution = 0.6f;
    [Tooltip("Faixa preferida em relação ao traçado (m) - espalha os bots")]
    public float laneOffset;

    [Header("Direção")]
    public float lookAheadMin = 7f;
    [Tooltip("Metros a mais de antecipação por m/s de velocidade")]
    public float lookAheadPerSpeed = 0.45f;

    [Header("Tráfego")]
    [Tooltip("Largura ocupada por um carro (m) - abaixo disso dois carros estão na mesma faixa")]
    public float carWidth = 2.6f;
    public float carLength = 5f;
    [Tooltip("Afastamento máximo do traçado para ultrapassar (m)")]
    public float maxLaneOffset = 4f;
    [Tooltip("Velocidade de troca de faixa (m/s)")]
    public float laneChangeSpeed = 2.5f;
    [Tooltip("Segundos após a largada sem tentar ultrapassar (evita engavetamento)")]
    public float noOvertakeAfterStart = 5f;
    [Tooltip("Distância de segurança mínima para o carro da frente (m)")]
    public float minGap = 3f;
    [Tooltip("Distância de segurança extra por m/s de velocidade")]
    public float gapPerSpeed = 0.35f;

    [Header("Recuperação")]
    public float flippedRespawnTime = 1.5f;
    public float noProgressRespawnTime = 5f;
    public float ghostTime = 2.5f;

    [Tooltip("Limite de velocidade imposto (km/h). 0 = frear e parar (depois da chegada)")]
    public float speedLimitKmh = float.MaxValue;

    public float PathDistance { get; private set; }
    public float Lateral { get; private set; }
    public float Speed { get; private set; }

    CarController car;
    int pathHint = -1;
    float currentLane;
    float startLane;
    bool laneInitialized;
    float driveTime;
    float stuckTimer, reverseTimer, flippedTimer;
    float progressTimer, progressMark;
    Coroutine ghostRoutine;

    void Awake()
    {
        car = GetComponent<CarController>();
        if (!path) path = FindFirstObjectByType<AIPath>();
    }

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    void FixedUpdate()
    {
        if (!path || !path.IsValid)
        {
            if (car.isAI) { car.aiThrottle = 0f; car.aiSteer = 0f; }
            return;
        }

        float dt = Time.fixedDeltaTime;
        Vector3 pos = transform.position;
        Speed = car.Body.linearVelocity.magnitude;

        // Posição em relação ao traçado (usada por todos, inclusive pelo jogador)
        PathDistance = path.Project(pos, ref pathHint);
        Vector3 nearest = path.PointAt(PathDistance);
        Lateral = Vector3.Dot(pos - nearest, RightAt(PathDistance));

        if (!laneInitialized)
        {
            startLane = currentLane = Mathf.Clamp(Lateral, -maxLaneOffset, maxLaneOffset);
            laneInitialized = true;
        }

        if (!car.isAI) return;

        if (car.canDrive) driveTime += dt;
        else
        {
            driveTime = 0f;
            car.aiThrottle = 0f;
            car.aiSteer = 0f;
            return;
        }

        bool stopping = speedLimitKmh <= 0f;

        // ---- Recuperação
        bool flipped = Vector3.Dot(transform.up, Vector3.up) < 0.3f;
        bool lost = Mathf.Abs(Lateral) > 25f;
        flippedTimer = flipped || lost ? flippedTimer + dt : 0f;
        if (flippedTimer > flippedRespawnTime && !stopping) { Respawn(); return; }

        progressTimer += dt;
        if (progressTimer > noProgressRespawnTime)
        {
            float moved = path.Delta(progressMark, PathDistance);
            progressTimer = 0f;
            progressMark = PathDistance;
            if (moved < 5f && driveTime > noProgressRespawnTime && !stopping) { Respawn(); return; }
        }

        // ---- Velocidade alvo pela curvatura à frente
        float maxTurn = 0f;
        Vector3 dirNow = path.DirectionAt(PathDistance);
        float scan = 15f + Speed * 1.6f;
        for (float s = 8f; s <= scan; s += 6f)
        {
            float turn = Vector3.Angle(dirNow, path.DirectionAt(PathDistance + s));
            turn *= Mathf.Lerp(1f, 0.6f, s / scan);
            if (turn > maxTurn) maxTurn = turn;
        }
        float maxKmh = car.maxSpeedKmh * skill;
        float cornerFactor = Mathf.Clamp01(maxTurn / 75f) * cornerCaution;
        float targetKmh = Mathf.Max(maxKmh * (1f - cornerFactor), 45f);

        // ---- Tráfego: faixa e distância de segurança
        float preferredLane = driveTime < noOvertakeAfterStart
            ? startLane
            : Mathf.MoveTowards(startLane, laneOffset, (driveTime - noOvertakeAfterStart) * 0.5f);
        float laneTarget = preferredLane;
        float followKmh = float.MaxValue;
        bool mustBrake = false;

        CarAI blocker = FindBlocker(currentLane, out float gap);
        if (blocker != null)
        {
            float safeGap = minGap + Speed * gapPerSpeed;
            bool canOvertake = driveTime >= noOvertakeAfterStart && blocker.Speed < Speed + 3f;
            float freeLane;
            if (canOvertake && FindFreeLane(blocker, out freeLane))
            {
                laneTarget = freeLane;
            }
            else
            {
                laneTarget = currentLane; // segura a faixa
            }

            // Enquanto ainda está atrás dele na mesma faixa, não encosta
            if (Mathf.Abs(blocker.Lateral - Lateral) < carWidth)
            {
                followKmh = blocker.Speed * 3.6f - (gap < safeGap ? 8f : 0f);
                if (gap < safeGap * 0.6f && Speed > blocker.Speed) mustBrake = true;
            }
        }
        else if (!LaneIsFree(preferredLane, -carLength, 8f))
        {
            laneTarget = currentLane; // a faixa preferida está ocupada ao lado
        }

        currentLane = Mathf.MoveTowards(currentLane, Mathf.Clamp(laneTarget, -maxLaneOffset, maxLaneOffset), laneChangeSpeed * dt);
        targetKmh = Mathf.Min(targetKmh, followKmh, speedLimitKmh);

        // ---- Direção
        float lookAhead = lookAheadMin + Speed * lookAheadPerSpeed;
        float d = PathDistance + lookAhead;
        Vector3 target = path.PointAt(d) + RightAt(d) * currentLane;
        Vector3 local = transform.InverseTransformPoint(target);
        float angle = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
        float steer = Mathf.Clamp(angle / Mathf.Max(car.maxSteerAngle, 1f), -1f, 1f);

        // ---- Acelerador
        float speedKmh = Speed * 3.6f;
        float throttle;
        if (stopping) throttle = Speed > 1f ? -1f : 0f;
        else if (mustBrake) throttle = -1f;
        else if (speedKmh < targetKmh) throttle = 1f;
        else if (speedKmh > targetKmh + 10f) throttle = -1f;
        else throttle = 0.1f;

        if (Mathf.Abs(steer) > 0.8f && speedKmh > 80f) throttle = Mathf.Min(throttle, 0.3f);

        // ---- Preso (num muro ou outro carro): ré
        if (reverseTimer > 0f)
        {
            reverseTimer -= dt;
            throttle = -1f;
            steer = -steer;
        }
        else if (Speed < 1.5f && throttle > 0f && !stopping)
        {
            stuckTimer += dt;
            if (stuckTimer > 1.5f)
            {
                stuckTimer = 0f;
                reverseTimer = 1.2f;
            }
        }
        else stuckTimer = 0f;

        car.aiThrottle = throttle;
        car.aiSteer = steer;
        car.aiHandbrake = false;
    }

    // ------------------------------------------------------------------ tráfego

    Vector3 RightAt(float d) => Vector3.Cross(Vector3.up, path.DirectionAt(d)).normalized;

    /// Distância ao longo da pista até o outro carro (negativo = atrás).
    float AlongTrack(CarAI other)
    {
        return path.Delta(PathDistance, other.PathDistance);
    }

    CarAI FindBlocker(float lane, out float gap)
    {
        CarAI best = null;
        gap = float.MaxValue;
        float range = 12f + Speed * 1.2f;
        foreach (var o in All)
        {
            if (o == this || !o.laneInitialized) continue;
            float dz = AlongTrack(o);
            if (dz <= 0f || dz > range) continue;
            // na mesma faixa (pela posição atual ou pela faixa para onde estou indo)
            if (Mathf.Abs(o.Lateral - Lateral) >= carWidth && Mathf.Abs(o.Lateral - lane) >= carWidth) continue;
            float g = dz - carLength;
            if (g < gap) { gap = g; best = o; }
        }
        return best;
    }

    bool LaneIsFree(float lane, float behind, float ahead)
    {
        foreach (var o in All)
        {
            if (o == this || !o.laneInitialized) continue;
            float dz = AlongTrack(o);
            if (dz < behind || dz > ahead) continue;
            if (Mathf.Abs(o.Lateral - lane) < carWidth) return false;
        }
        return true;
    }

    bool FindFreeLane(CarAI blocker, out float lane)
    {
        float ahead = Mathf.Max(AlongTrack(blocker) + carLength * 2f, 15f);
        float left = blocker.Lateral - carWidth * 1.2f;
        float right = blocker.Lateral + carWidth * 1.2f;
        bool leftOk = left >= -maxLaneOffset && LaneIsFree(left, -carLength * 1.2f, ahead) && PathBetweenFree(left);
        bool rightOk = right <= maxLaneOffset && LaneIsFree(right, -carLength * 1.2f, ahead) && PathBetweenFree(right);

        if (leftOk && rightOk) lane = Mathf.Abs(left - currentLane) < Mathf.Abs(right - currentLane) ? left : right;
        else if (leftOk) lane = left;
        else if (rightOk) lane = right;
        else { lane = currentLane; return false; }
        return true;
    }

    // Não atravessa a faixa de um carro que está do meu lado
    bool PathBetweenFree(float lane)
    {
        float min = Mathf.Min(lane, Lateral), max = Mathf.Max(lane, Lateral);
        foreach (var o in All)
        {
            if (o == this || !o.laneInitialized) continue;
            float dz = AlongTrack(o);
            if (Mathf.Abs(dz) > carLength * 1.2f) continue;
            if (o.Lateral > min - carWidth * 0.5f && o.Lateral < max + carWidth * 0.5f) return false;
        }
        return true;
    }

    // ------------------------------------------------------------------ respawn

    /// Coloca o carro de volta no traçado, parado, virado no sentido certo
    /// e "fantasma" por alguns segundos para não bater em quem está passando.</summary>
    public void Respawn()
    {
        if (!path || !path.IsValid) return;
        pathHint = -1; // busca completa
        float d = path.Project(transform.position, ref pathHint);
        Vector3 p = path.PointAt(d) + Vector3.up * 1f;
        car.Teleport(p, Quaternion.LookRotation(path.DirectionAt(d), Vector3.up));
        flippedTimer = stuckTimer = reverseTimer = progressTimer = 0f;
        progressMark = d;
        currentLane = 0f;

        if (ghostRoutine != null) StopCoroutine(ghostRoutine);
        ghostRoutine = StartCoroutine(GhostRoutine(ghostTime));
    }

    IEnumerator GhostRoutine(float seconds)
    {
        var mine = GetComponentsInChildren<Collider>();
        var others = new List<Collider>();
        foreach (var o in All)
            if (o != this) others.AddRange(o.GetComponentsInChildren<Collider>());

        SetIgnore(mine, others, true);
        yield return new WaitForSeconds(seconds);
        SetIgnore(mine, others, false);
        ghostRoutine = null;
    }

    static void SetIgnore(Collider[] mine, List<Collider> others, bool ignore)
    {
        foreach (var a in mine)
            foreach (var b in others)
                if (a && b) Physics.IgnoreCollision(a, b, ignore);
    }
}
