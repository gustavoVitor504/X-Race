using UnityEngine;

/// Portal invisível que o carro precisa atravessar.
[RequireComponent(typeof(BoxCollider))]
public class Checkpoint : MonoBehaviour
{
    public bool isFinishLine;

    [HideInInspector] public RaceManager manager;

    void Reset()
    {
        var box = GetComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(20f, 6f, 1f);
        box.center = new Vector3(0f, 3f, 0f);
    }

    void OnValidate()
    {
        var box = GetComponent<BoxCollider>();
        if (box) box.isTrigger = true;
    }

    void OnTriggerEnter(Collider other)
    {
        if (!manager) return;
        var car = other.GetComponentInParent<CarController>();
        if (car) manager.OnCheckpointPassed(this, car);
    }

    void OnDrawGizmos()
    {
        var box = GetComponent<BoxCollider>();
        if (!box) return;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = isFinishLine ? new Color(1f, 1f, 1f, 0.45f) : new Color(0f, 1f, 0.3f, 0.3f);
        Gizmos.DrawCube(box.center, box.size);
        Gizmos.color = isFinishLine ? Color.white : Color.green;
        Gizmos.DrawWireCube(box.center, box.size);
        // Seta indicando o sentido da corrida (eixo Z azul do checkpoint)
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(box.center, box.center + Vector3.forward * 3f);
    }
}
