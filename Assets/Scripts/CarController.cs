using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// Controle arcade de carro: WASD / setas para dirigir, SPACE para derrapar (freio de mão).
/// Coloque no objeto PAI do carro. O eixo Z (seta azul) do pai deve apontar para a frente do carro.
/// As WheelColliders são criadas automaticamente a partir das rodas visuais.
[RequireComponent(typeof(Rigidbody))]
public class CarController : MonoBehaviour
{
    [Header("Rodas visuais (vazio = procura filhos com 'wheel' no nome)")]
    public List<Transform> wheelMeshes = new List<Transform>();

    [Header("Motor")]
    public float motorTorque = 1500f;
    public float brakeTorque = 3000f;
    public float maxSpeedKmh = 180f;

    [Header("Direção")]
    public float maxSteerAngle = 30f;
    [Tooltip("Quanto da direção sobra em velocidade máxima (0-1)")]
    public float steerAtMaxSpeed = 0.25f;
    [Tooltip("Velocidade com que o volante gira (graus/seg). Evita esterço instantâneo do teclado")]
    public float steerSpeed = 90f;
    [Tooltip("Velocidade com que o volante volta ao centro (graus/seg)")]
    public float steerReturnSpeed = 140f;

    [Header("Aderência")]
    [Tooltip("Aderência lateral das rodas dianteiras")]
    public float frontGrip = 1.8f;
    [Tooltip("Aderência lateral das traseiras. Manter MAIOR que a dianteira = carro estável")]
    public float rearGrip = 2.4f;
    [Tooltip("Corrige o deslizamento lateral fora da derrapagem (0 = nada, 1 = trilho)")]
    [Range(0f, 1f)] public float stability = 0.5f;
    [Tooltip("Freia a rotação do carro em torno do eixo Y fora da derrapagem")]
    public float yawDamping = 2f;

    [Header("Derrapagem (SPACE)")]
    [Tooltip("Aderência lateral das rodas traseiras durante a derrapagem")]
    public float driftRearGrip = 0.9f;
    [Tooltip("Velocidade da transição entre grip normal e derrapando")]
    public float gripChangeSpeed = 4f;
    [Tooltip("Torque extra de giro aplicado ao derrapar e esterçar")]
    public float driftYawAssist = 1f;
    [Tooltip("Velocidade angular máxima na derrapagem (rad/s) - impede rodar no próprio eixo")]
    public float maxDriftYawRate = 1.6f;

    [Header("Física")]
    public float mass = 1200f;
    public float downforce = 40f;
    public Vector3 centerOfMassOffset = new Vector3(0f, -0.5f, 0f);
    public float suspensionDistance = 0.2f;
    [Tooltip("Barra estabilizadora: segura a carroceria nas curvas e evita capotar")]
    public float antiRoll = 9000f;
    [Tooltip("Força que endireita o carro quando ele inclina demais")]
    public float uprightAssist = 6f;

    [Tooltip("Desligado = carro travado (usado pelo RaceManager na largada e na chegada)")]
    public bool canDrive = true;

    [Header("Piloto")]
    [Tooltip("Ligado = controlado pela IA (CarAI) em vez do teclado")]
    public bool isAI;
    public string displayName;
    [Tooltip("Centraliza o pivô do carro no modelo (corrige prefabs com o modelo deslocado)")]
    public bool recenterPivot = true;

    [Header("Tamanho")]
    [Tooltip("Escala o modelo para todos os carros terem o mesmo comprimento")]
    public bool normalizeSize = true;
    [Tooltip("Comprimento do carro em metros (para-choque a para-choque)")]
    public float targetLength = 4.5f;
    [Tooltip("Ajuste fino deste carro (1 = normal, 1.1 = 10% maior)")]
    public float sizeMultiplier = 1f;

    // Entradas usadas quando isAI = true (preenchidas pelo CarAI)
    [HideInInspector] public float aiThrottle;
    [HideInInspector] public float aiSteer;
    [HideInInspector] public bool aiHandbrake;

    public float ForwardSpeed => rb ? Vector3.Dot(rb.linearVelocity, transform.forward) : 0f;
    public Rigidbody Body => rb;

    public float SpeedKmh => rb ? rb.linearVelocity.magnitude * 3.6f : 0f;
    public bool IsDrifting { get; private set; }
    /// Acelerador atual (-1 ré/freio .. 1 acelerando), usado pelo som do motor.
    public float Throttle { get; private set; }

    class Wheel
    {
        public Transform mesh;
        public WheelCollider col;
        public Quaternion rotOffset;
        public Vector3 posOffset;
        public bool front;
    }

    Rigidbody rb;
    readonly List<Wheel> wheels = new List<Wheel>();
    float currentRearGrip;
    float currentSteer; // -1..1, suavizado
    float driftBlend;   // 0 = normal, 1 = derrapando

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.mass = mass;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.Continuous;

        if (string.IsNullOrEmpty(displayName))
            displayName = name.Replace("(Clone)", "").Trim();

        if (recenterPivot) RecenterPivot();

        // Rodas: filhos com "wheel" no nome (ignora sub-peças dentro de outra roda).
        if (wheelMeshes.Count == 0)
            foreach (var t in GetComponentsInChildren<Transform>())
                if (t != transform && IsWheelName(t.name) && !(t.parent && IsWheelName(t.parent.name)))
                    wheelMeshes.Add(t);

        if (wheelMeshes.Count != 4)
            Debug.LogWarning($"CarController ({name}): esperava 4 rodas, encontrou {wheelMeshes.Count}.", this);

        EnsureBodyCollider();
        CreateWheelColliders();

        Physics.SyncTransforms();
        rb.ResetCenterOfMass();
        rb.centerOfMass += centerOfMassOffset;
        currentRearGrip = rearGrip;
    }

    static bool IsWheelName(string n) => n.ToLower().Contains("wheel");

    // Caixa do modelo no espaço local do carro (independe da rotação em que ele nasceu).
    bool GetLocalBounds(out Bounds b)
    {
        b = default;
        bool any = false;
        foreach (var mf in GetComponentsInChildren<MeshFilter>())
        {
            if (!mf.sharedMesh) continue;
            Bounds mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = mb.center + Vector3.Scale(mb.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 local = transform.InverseTransformPoint(mf.transform.TransformPoint(corner));
                if (!any) { b = new Bounds(local, Vector3.zero); any = true; }
                else b.Encapsulate(local);
            }
        }
        return any;
    }

    /// Comprimento atual do modelo (m), medido no eixo Z do carro.
    public float ModelLength => GetLocalBounds(out var b) ? b.size.z : 0f;

    // Ajusta o tamanho e move o modelo para que o pivô fique no centro dele, rente ao chão.
    void RecenterPivot()
    {
        if (!GetLocalBounds(out var b)) return;

        // 1) Tamanho: escala o modelo para o comprimento desejado
        float factor = sizeMultiplier;
        if (normalizeSize && b.size.z > 0.01f) factor *= targetLength / b.size.z;
        if (Mathf.Abs(factor - 1f) > 0.001f)
        {
            foreach (Transform child in transform)
            {
                child.localPosition *= factor;
                child.localScale *= factor;
            }
            GetLocalBounds(out b);
        }

        // 2) Pivô: centro do carro, na altura do ponto mais baixo (pneus)
        Vector3 target = b.center;
        target.y = b.min.y;
        if (target.sqrMagnitude < 0.000001f) return;
        foreach (Transform child in transform)
            child.localPosition -= target;
    }

    /// Reposiciona o carro parado (respawn / grid de largada).
    public void Teleport(Vector3 position, Quaternion rotation)
    {
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.position = position;
        rb.rotation = rotation;
        transform.SetPositionAndRotation(position, rotation);
        currentSteer = 0f;
    }

    // Adiciona um MeshCollider convexo na carroceria se ainda não houver collider.
    void EnsureBodyCollider()
    {
        foreach (var c in GetComponentsInChildren<Collider>())
            if (!(c is WheelCollider)) return;

        foreach (var mf in GetComponentsInChildren<MeshFilter>())
        {
            if (wheelMeshes.Contains(mf.transform)) continue;
            var mc = mf.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh;
            mc.convex = true;
        }
    }

    void CreateWheelColliders()
    {
        var holder = new GameObject("WheelColliders").transform;
        holder.SetParent(transform, false);

        // Rodas da frente = as duas mais à frente no eixo Z do carro.
        var sorted = new List<Transform>(wheelMeshes);
        sorted.Sort((a, b) =>
            transform.InverseTransformPoint(b.position).z.CompareTo(transform.InverseTransformPoint(a.position).z));

        for (int i = 0; i < sorted.Count; i++)
        {
            var mesh = sorted[i];
            float radius = 0.4f;
            var rend = mesh.GetComponent<Renderer>();
            if (rend) radius = rend.bounds.extents.y;

            var go = new GameObject(mesh.name + "_Collider");
            go.transform.SetParent(holder, false);
            Vector3 wheelCenter = rend ? rend.bounds.center : mesh.position;
            go.transform.position = wheelCenter + transform.up * suspensionDistance * 0.5f;
            go.transform.rotation = transform.rotation;

            var col = go.AddComponent<WheelCollider>();
            col.radius = radius;
            col.mass = 20f;
            col.wheelDampingRate = 0.5f;
            col.suspensionDistance = suspensionDistance;
            col.forceAppPointDistance = 0.1f;
            var spring = col.suspensionSpring;
            spring.spring = 35000f;
            spring.damper = 4500f;
            spring.targetPosition = 0.5f;
            col.suspensionSpring = spring;

            // Curvas de atrito sem "queda brusca" depois do limite: o carro escorrega
            // de forma progressiva em vez de perder a traseira de repente.
            var side = col.sidewaysFriction;
            side.extremumSlip = 0.25f;
            side.extremumValue = 1f;
            side.asymptoteSlip = 0.6f;
            side.asymptoteValue = 0.85f;
            col.sidewaysFriction = side;

            var fwd = col.forwardFriction;
            fwd.extremumSlip = 0.4f;
            fwd.extremumValue = 1f;
            fwd.asymptoteSlip = 0.8f;
            fwd.asymptoteValue = 0.75f;
            fwd.stiffness = 1.5f;
            col.forwardFriction = fwd;

            bool front = i < 2;
            SetSidewaysGrip(col, front ? frontGrip : rearGrip);

            wheels.Add(new Wheel
            {
                mesh = mesh,
                col = col,
                front = front,
                rotOffset = Quaternion.Inverse(go.transform.rotation) * mesh.rotation,
                // Pivô da roda pode não estar no centro do modelo
                posOffset = Quaternion.Inverse(go.transform.rotation) * (mesh.position - wheelCenter)
            });
        }
    }

    static void SetSidewaysGrip(WheelCollider col, float stiffness)
    {
        var f = col.sidewaysFriction;
        f.stiffness = stiffness;
        col.sidewaysFriction = f;
    }

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        var kb = Keyboard.current;
        float throttle = 0f, steerInput = 0f;
        bool handbrake = false;
        if (isAI)
        {
            throttle = Mathf.Clamp(aiThrottle, -1f, 1f);
            steerInput = Mathf.Clamp(aiSteer, -1f, 1f);
            handbrake = aiHandbrake;
        }
        else if (kb != null)
        {
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) throttle += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) throttle -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) steerInput += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) steerInput -= 1f;
            handbrake = kb.spaceKey.isPressed;
        }

        // Travado (antes da largada / depois da chegada): sem controle e freado.
        if (!canDrive)
        {
            throttle = 0f;
            steerInput = 0f;
            handbrake = false;
        }

        // Volante suavizado: o teclado não vira tudo de uma vez.
        float rate = (steerInput == 0f || Mathf.Sign(steerInput) != Mathf.Sign(currentSteer))
            ? steerReturnSpeed : steerSpeed;
        currentSteer = Mathf.MoveTowards(currentSteer, steerInput, rate / maxSteerAngle * dt);

        Throttle = throttle;
        float forwardSpeed = Vector3.Dot(rb.linearVelocity, transform.forward);
        float speedFactor = Mathf.Clamp01(SpeedKmh / maxSpeedKmh);

        // Frear quando aperta o sentido contrário ao movimento; senão acelera / dá ré.
        bool braking = Mathf.Abs(forwardSpeed) > 1f && throttle != 0f && Mathf.Sign(throttle) != Mathf.Sign(forwardSpeed);
        float motor = (braking || SpeedKmh > maxSpeedKmh) ? 0f : throttle * motorTorque;
        float brake = braking ? brakeTorque : (throttle == 0f ? brakeTorque * 0.05f : 0f);
        if (!canDrive) brake = brakeTorque;

        // Derrapagem: reduz aderência lateral das traseiras suavemente.
        IsDrifting = handbrake && SpeedKmh > 20f;
        driftBlend = Mathf.MoveTowards(driftBlend, IsDrifting ? 1f : 0f, gripChangeSpeed * dt);
        currentRearGrip = Mathf.Lerp(rearGrip, driftRearGrip, driftBlend);

        // Menos esterço em alta velocidade (exceto na derrapagem, para contra-esterçar).
        float steerLimit = Mathf.Lerp(Mathf.Lerp(1f, steerAtMaxSpeed, speedFactor), 1f, driftBlend);
        float steerAngle = currentSteer * maxSteerAngle * steerLimit;

        foreach (var w in wheels)
        {
            if (w.front)
            {
                w.col.steerAngle = steerAngle;
                w.col.motorTorque = 0f;
                w.col.brakeTorque = brake;
            }
            else
            {
                // Tração traseira
                w.col.motorTorque = motor;
                w.col.brakeTorque = handbrake ? brakeTorque * 0.1f : brake;
                SetSidewaysGrip(w.col, currentRearGrip);
            }
            UpdateWheelVisual(w);
        }

        bool grounded = IsGrounded();
        float normalBlend = 1f - driftBlend;

        if (grounded)
        {
            // Estabilidade: remove parte do deslizamento lateral quando NÃO está derrapando.
            Vector3 lateralVel = Vector3.Project(rb.linearVelocity, transform.right);
            rb.AddForce(-lateralVel * stability * normalBlend * 5f, ForceMode.Acceleration);

            // Amortece a rotação em Y (anti-pião) fora da derrapagem.
            float yawRate = Vector3.Dot(rb.angularVelocity, transform.up);
            float expectedYaw = forwardSpeed * Mathf.Tan(steerAngle * Mathf.Deg2Rad) / WheelBase();
            rb.AddTorque(transform.up * (expectedYaw - yawRate) * yawDamping * normalBlend, ForceMode.Acceleration);

            // Derrapagem: ajuda a girar, mas com limite de rotação.
            if (IsDrifting)
            {
                if (currentSteer != 0f)
                    rb.AddTorque(transform.up * currentSteer * driftYawAssist * speedFactor, ForceMode.Acceleration);

                if (Mathf.Abs(yawRate) > maxDriftYawRate)
                    rb.AddTorque(-transform.up * (yawRate - Mathf.Sign(yawRate) * maxDriftYawRate) * 10f, ForceMode.Acceleration);
            }
        }

        rb.AddForce(-transform.up * downforce * rb.linearVelocity.magnitude);

        ApplyAntiRoll(true);
        ApplyAntiRoll(false);

        // Endireita o carro quando inclina mais de ~25° (não age em pé normal)
        float tilt = Vector3.Angle(transform.up, Vector3.up);
        if (tilt > 25f)
        {
            Vector3 axis = Vector3.Cross(transform.up, Vector3.up);
            rb.AddTorque(axis.normalized * uprightAssist * Mathf.InverseLerp(25f, 90f, tilt) * 10f, ForceMode.Acceleration);
        }
    }

    float wheelBase = -1f;
    float WheelBase()
    {
        if (wheelBase > 0f) return wheelBase;
        float minZ = float.MaxValue, maxZ = float.MinValue;
        foreach (var w in wheels)
        {
            float z = transform.InverseTransformPoint(w.col.transform.position).z;
            minZ = Mathf.Min(minZ, z);
            maxZ = Mathf.Max(maxZ, z);
        }
        wheelBase = Mathf.Max(maxZ - minZ, 1f);
        return wheelBase;
    }

    // Barra estabilizadora: transfere força entre a roda esquerda e a direita do mesmo eixo.
    void ApplyAntiRoll(bool frontAxle)
    {
        WheelCollider left = null, right = null;
        foreach (var w in wheels)
        {
            if (w.front != frontAxle) continue;
            if (transform.InverseTransformPoint(w.col.transform.position).x < 0f) left = w.col;
            else right = w.col;
        }
        if (!left || !right) return;

        bool gl = left.GetGroundHit(out var hitL);
        bool gr = right.GetGroundHit(out var hitR);
        float travelL = gl ? (-left.transform.InverseTransformPoint(hitL.point).y - left.radius) / left.suspensionDistance : 1f;
        float travelR = gr ? (-right.transform.InverseTransformPoint(hitR.point).y - right.radius) / right.suspensionDistance : 1f;
        float force = (travelL - travelR) * antiRoll;

        if (gl) rb.AddForceAtPosition(left.transform.up * -force, left.transform.position);
        if (gr) rb.AddForceAtPosition(right.transform.up * force, right.transform.position);
    }

    bool IsGrounded()
    {
        foreach (var w in wheels)
            if (w.col.isGrounded) return true;
        return false;
    }

    void UpdateWheelVisual(Wheel w)
    {
        w.col.GetWorldPose(out var pos, out var rot);
        w.mesh.position = pos + rot * w.posOffset;
        w.mesh.rotation = rot * w.rotOffset;
    }
}
