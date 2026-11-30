using UnityEngine;

/// Câmera de terceira pessoa estilo jogo de corrida arcade.
/// Coloque na Main Camera. Se o alvo ficar vazio, ela procura o CarController da cena.
public class CarCamera : MonoBehaviour
{
    public Transform target;

    [Header("Posição")]
    public float distance = 6.5f;
    public float height = 2.2f;
    [Tooltip("Ponto para onde a câmera olha, acima do carro")]
    public float lookHeight = 1.1f;
    [Tooltip("Olha um pouco à frente do carro conforme a velocidade")]
    public float lookAhead = 3f;

    [Header("Suavização")]
    [Tooltip("Rapidez com que a câmera gira para ficar atrás do carro")]
    public float rotationDamping = 4f;
    [Tooltip("Rapidez com que acompanha a altura")]
    public float heightDamping = 6f;
    [Tooltip("Rapidez com que acompanha a posição")]
    public float positionDamping = 12f;

    [Header("Efeito de velocidade")]
    public float baseFov = 60f;
    public float maxFov = 78f;
    [Tooltip("A câmera se afasta um pouco em alta velocidade")]
    public float extraDistanceAtSpeed = 1.5f;
    public float speedForMaxEffectKmh = 180f;

    [Header("Derrapagem")]
    [Tooltip("Na derrapagem a câmera segue a direção do movimento, não o bico do carro")]
    public float driftVelocityFollow = 0.6f;

    [Header("Colisão")]
    public bool avoidObstacles = true;
    public LayerMask obstacleMask = ~0;

    Camera cam;
    CarController car;
    Rigidbody rb;
    float currentYaw;
    float currentHeight;
    Vector3 smoothedPos;

    void Start()
    {
        cam = GetComponent<Camera>();
        if (!target)
        {
            foreach (var c in FindObjectsByType<CarController>(FindObjectsSortMode.None))
                if (!c.isAI) { target = c.transform; break; }
        }
        if (!target)
        {
            Debug.LogWarning("CarCamera: nenhum alvo definido.", this);
            enabled = false;
            return;
        }

        car = target.GetComponent<CarController>();
        rb = target.GetComponent<Rigidbody>();
        currentYaw = target.eulerAngles.y;
        currentHeight = target.position.y + height;
        smoothedPos = DesiredPosition(distance);
        transform.position = smoothedPos;
        transform.LookAt(LookPoint(0f));
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        float speedKmh = rb ? rb.linearVelocity.magnitude * 3.6f : 0f;
        float speed01 = Mathf.Clamp01(speedKmh / speedForMaxEffectKmh);

        // Direção alvo: atrás do carro. Na derrapagem, mistura com a direção do movimento.
        float targetYaw = target.eulerAngles.y;
        if (rb && rb.linearVelocity.sqrMagnitude > 4f)
        {
            Vector3 flatVel = Vector3.ProjectOnPlane(rb.linearVelocity, Vector3.up);
            float velYaw = Quaternion.LookRotation(flatVel).eulerAngles.y;
            bool reversing = Vector3.Dot(flatVel, target.forward) < 0f;
            if (!reversing)
            {
                float follow = (car && car.IsDrifting) ? driftVelocityFollow : 0.2f;
                targetYaw = Mathf.LerpAngle(targetYaw, velYaw, follow);
            }
        }

        currentYaw = Mathf.LerpAngle(currentYaw, targetYaw, rotationDamping * dt);
        currentHeight = Mathf.Lerp(currentHeight, target.position.y + height, heightDamping * dt);

        float dist = distance + extraDistanceAtSpeed * speed01;
        Vector3 desired = DesiredPosition(dist);
        smoothedPos = Vector3.Lerp(smoothedPos, desired, positionDamping * dt);

        Vector3 lookPoint = LookPoint(speed01);
        Vector3 finalPos = smoothedPos;

        // Evita atravessar paredes
        if (avoidObstacles)
        {
            Vector3 dir = finalPos - lookPoint;
            if (Physics.SphereCast(lookPoint, 0.3f, dir.normalized, out var hit, dir.magnitude, obstacleMask, QueryTriggerInteraction.Ignore)
                && !hit.transform.IsChildOf(target))
            {
                finalPos = lookPoint + dir.normalized * Mathf.Max(hit.distance - 0.1f, 1f);
            }
        }

        transform.position = finalPos;
        transform.rotation = Quaternion.LookRotation(lookPoint - finalPos, Vector3.up);

        if (cam)
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, Mathf.Lerp(baseFov, maxFov, speed01), 3f * dt);
    }

    Vector3 DesiredPosition(float dist)
    {
        Quaternion rot = Quaternion.Euler(0f, currentYaw, 0f);
        Vector3 pos = target.position - rot * Vector3.forward * dist;
        pos.y = currentHeight;
        return pos;
    }

    Vector3 LookPoint(float speed01)
    {
        Vector3 flatForward = Vector3.ProjectOnPlane(target.forward, Vector3.up).normalized;
        return target.position + Vector3.up * lookHeight + flatForward * lookAhead * speed01;
    }
}
