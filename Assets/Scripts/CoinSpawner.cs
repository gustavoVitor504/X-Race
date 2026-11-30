using System.Collections.Generic;
using UnityEngine;

/// Espalha moedas ao longo do traçado do AIPath.
public class CoinSpawner : MonoBehaviour
{
    public AIPath aiPath;
    public GameObject coinPrefab;

    [Header("Distribuição")]
    [Tooltip("Distância entre moedas ao longo do traçado (m)")]
    public float spacing = 14f;
    [Tooltip("Não gera moedas nos primeiros metros (grid de largada)")]
    public float startOffset = 40f;
    [Tooltip("Deslocamento lateral aleatório em relação ao traçado (m)")]
    public float lateralRange = 2.5f;
    [Range(0f, 1f)] public float spawnChance = 1f;

    [Header("Posição")]
    [Tooltip("Altura acima do chão")]
    public float heightAboveGround = 1f;
    public LayerMask groundMask = ~0;
    [Tooltip("Marque se as moedas aparecerem deslocadas do traçado (pontos em espaço local)")]
    public bool pointsInLocalSpace = false;

    void Awake() => Coin.Score = 0;   // novo começo de corrida = pontuação zerada

    void Start()
    {
        if (!aiPath) aiPath = FindFirstObjectByType<AIPath>();
        if (!aiPath || aiPath.points == null || aiPath.points.Count < 2 || !coinPrefab)
        {
            Debug.LogWarning("CoinSpawner: falta AIPath com pontos ou o prefab da moeda.", this);
            return;
        }

        // Pontos em mundo
        var pts = new List<Vector3>();
        foreach (var p in aiPath.points)
            pts.Add(pointsInLocalSpace ? aiPath.transform.TransformPoint(p) : p);
        if (aiPath.loop) pts.Add(pts[0]);   // fecha o circuito

        var parent = new GameObject("Coins").transform;
        float walked = 0f;
        float nextAt = startOffset;

        for (int i = 0; i < pts.Count - 1; i++)
        {
            Vector3 a = pts[i], b = pts[i + 1];
            float seg = Vector3.Distance(a, b);
            if (seg < 0.01f) continue;
            Vector3 dir = (b - a) / seg;

            while (nextAt <= walked + seg)
            {
                if (Random.value <= spawnChance)
                {
                    Vector3 pos = a + dir * (nextAt - walked);
                    Vector3 right = Vector3.Cross(Vector3.up, dir);
                    pos += right * Random.Range(-lateralRange, lateralRange);
                    Spawn(pos, parent);
                }
                nextAt += spacing;
            }
            walked += seg;
        }
    }

    void Spawn(Vector3 pos, Transform parent)
    {
        if (Physics.Raycast(pos + Vector3.up * 20f, Vector3.down, out var hit, 60f, groundMask, QueryTriggerInteraction.Ignore))
            pos.y = hit.point.y + heightAboveGround;
        else
            pos.y += heightAboveGround;

        Instantiate(coinPrefab, pos, Quaternion.identity, parent);
    }
}