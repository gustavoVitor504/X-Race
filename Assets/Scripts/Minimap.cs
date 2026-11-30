using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// Minimapa desenhado a partir do AIPath: mostra o traçado, a linha de chegada,
/// o seu carro (seta amarela) e os bots (pontos).
/// Modos:
///  - Pista Inteira: o circuito todo, fixo (bom para o oval).
///  - Seguir: zoom ao redor do carro, girando junto, mostrando as curvas à frente (bom para a rodovia).
///  - Auto: Pista Inteira em circuitos fechados, Seguir em percursos abertos.
/// O RaceManager adiciona este componente sozinho; ajuste os valores nele.
public class Minimap : MonoBehaviour
{
    public enum Mode { Auto, PistaInteira, Seguir }

    public Mode mode = Mode.Auto;
    [Tooltip("Tamanho do minimapa na tela (px em 1920x1080)")]
    public float size = 320f;
    [Tooltip("Distância da borda inferior esquerda da tela")]
    public Vector2 screenOffset = new Vector2(30f, 30f);

    [Header("Pista Inteira")]
    [Tooltip("Gira o mapa (graus) para ficar na orientação que você preferir")]
    public float mapRotation;

    [Header("Seguir")]
    [Tooltip("Metros visíveis do centro até a borda")]
    public float followRadius = 180f;
    [Tooltip("Posição do carro no mapa (0 = centro, 0.4 = mais para baixo, mostra mais à frente)")]
    [Range(0f, 0.6f)] public float followLowerOffset = 0.35f;

    [Header("Aparência")]
    public float lineWidth = 7f;
    public Color trackColor = new Color(0.92f, 0.92f, 0.92f, 1f);
    public Color trackOutline = new Color(0f, 0f, 0f, 0.8f);
    public Color backgroundColor = new Color(0f, 0f, 0f, 0.5f);
    public Color playerColor = new Color(1f, 0.84f, 0.2f);
    public Color botColor = new Color(1f, 0.3f, 0.25f);
    public Color finishColor = new Color(0.2f, 1f, 0.4f);

    AIPath path;
    RaceManager race;
    bool follow;
    MinimapLine trackLine, finishLine;
    RectTransform playerArrow;
    readonly Dictionary<CarAI, RectTransform> dots = new Dictionary<CarAI, RectTransform>();
    RectTransform dotLayer;

    // Pista Inteira: transformação fixa
    Vector2 fullCenter;
    float fullScale;

    // Seguir: referência atual
    Vector2 followCenter;
    float followYaw;

    readonly List<Vector2> buffer = new List<Vector2>();

    void Start()
    {
        race = FindFirstObjectByType<RaceManager>();
        path = race && race.aiPath ? race.aiPath : FindFirstObjectByType<AIPath>();
        if (!path || !path.IsValid)
        {
            Debug.LogWarning("Minimap: sem AIPath válido, minimapa desligado.");
            enabled = false;
            return;
        }

        follow = mode == Mode.Seguir || (mode == Mode.Auto && !path.loop);
        BuildUI();
        if (!follow) SetupFullMap();
        RedrawTrack();
    }

    // ------------------------------------------------------------------ UI

    void BuildUI()
    {
        var root = UIFactory.CreateCanvas("MinimapUI", transform, 11);

        // Fundo (redondo no Seguir, cantos arredondados no Pista Inteira).
        // Sem máscara: no Seguir o recorte do traçado é feito por código.
        var bg = UIFactory.MakePanel(root, "Minimap", Vector2.zero, screenOffset, new Vector2(size, size), backgroundColor, !follow);
        if (follow) bg.sprite = UIFactory.Circle;

        trackLine = MakeLine(bg.transform, "Track");
        trackLine.closed = path.loop;
        trackLine.width = lineWidth;
        trackLine.color = trackColor;
        trackLine.outlineColor = trackOutline;

        finishLine = MakeLine(bg.transform, "Finish");
        finishLine.width = lineWidth * 0.8f;
        finishLine.color = finishColor;
        finishLine.outlineColor = trackOutline;

        var layer = new GameObject("Cars", typeof(RectTransform));
        layer.transform.SetParent(bg.transform, false);
        dotLayer = (RectTransform)layer.transform;
        UIFactory.Stretch(dotLayer);

        // Seta do jogador: triângulo com contorno escuro
        var arrowOutline = UIFactory.MakePanel(bg.transform, "Player", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(32f, 36f), new Color(0f, 0f, 0f, 0.85f), false);
        arrowOutline.sprite = UIFactory.Triangle;
        var arrow = UIFactory.MakePanel(arrowOutline.transform, "Arrow", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(24f, 28f), playerColor, false);
        arrow.sprite = UIFactory.Triangle;
        playerArrow = arrowOutline.rectTransform;
    }

    static MinimapLine MakeLine(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(MinimapLine));
        go.transform.SetParent(parent, false);
        UIFactory.Stretch((RectTransform)go.transform);
        return go.GetComponent<MinimapLine>();
    }

    // ------------------------------------------------------------------ coordenadas

    void SetupFullMap()
    {
        Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
        foreach (var p in path.Points)
        {
            Vector2 r = Rotate(new Vector2(p.x, p.z), mapRotation * Mathf.Deg2Rad);
            min = Vector2.Min(min, r);
            max = Vector2.Max(max, r);
        }
        fullCenter = (min + max) * 0.5f;
        float extent = Mathf.Max(max.x - min.x, max.y - min.y, 1f);
        fullScale = (size - 40f) / extent;
    }

    Vector2 ToMap(Vector3 world)
    {
        var w = new Vector2(world.x, world.z);
        if (!follow)
            return (Rotate(w, mapRotation * Mathf.Deg2Rad) - fullCenter) * fullScale;

        float scale = size * 0.5f / followRadius;
        return Rotate(w - followCenter, followYaw) * scale + new Vector2(0f, -size * followLowerOffset);
    }

    // Gira no sentido anti-horário (no plano X/Z visto de cima)
    static Vector2 Rotate(Vector2 v, float rad)
    {
        float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }

    float playerPathDistance;

    void RedrawTrack()
    {
        buffer.Clear();
        if (!follow)
        {
            foreach (var p in path.Points) buffer.Add(ToMap(p));
            trackLine.closed = path.loop;
            trackLine.SetPoints(buffer);
        }
        else
        {
            // Só o trecho perto do carro, amostrado ao longo do traçado e recortado no círculo
            trackLine.closed = false;
            float radiusPx = size * 0.5f - lineWidth;
            float from = playerPathDistance - followRadius * 1.5f;
            float to = playerPathDistance + followRadius * 2f;
            if (!path.loop) { from = Mathf.Max(from, 0f); to = Mathf.Min(to, path.Length); }
            var segment = new List<Vector2>();
            for (float d = from; d <= to; d += 4f)
            {
                Vector2 m = ToMap(path.PointAt(d));
                if (m.magnitude <= radiusPx) segment.Add(m);
                else if (segment.Count > 0) break; // saiu do círculo depois de entrar
            }
            trackLine.SetPoints(segment);
        }

        buffer.Clear();
        if (race && race.finishLine)
        {
            var t = race.finishLine.transform;
            float half = 8f; // meia largura da marca de chegada em metros (no Seguir)
            Vector3 right = Vector3.ProjectOnPlane(t.right, Vector3.up).normalized;
            if (!follow) half = 10f / Mathf.Max(fullScale, 0.0001f); // ~10 px no Pista Inteira
            Vector2 a = ToMap(t.position - right * half), b = ToMap(t.position + right * half);
            bool visible = !follow || ((a + b) * 0.5f).magnitude < size * 0.5f - 10f;
            if (visible) { buffer.Add(a); buffer.Add(b); }
        }
        finishLine.SetPoints(buffer);
    }

    // ------------------------------------------------------------------ atualização

    void LateUpdate()
    {
        var player = race != null && race.Player != null ? race.Player.car : null;
        if (!player)
        {
            foreach (var c in CarAI.All)
                if (!c.GetComponent<CarController>().isAI) { player = c.GetComponent<CarController>(); break; }
        }
        if (!player) return;

        Vector3 fwd = Vector3.ProjectOnPlane(player.transform.forward, Vector3.up);
        float yaw = Mathf.Atan2(fwd.x, fwd.z); // 0 = +Z

        if (follow)
        {
            followCenter = new Vector2(player.transform.position.x, player.transform.position.z);
            followYaw = yaw; // gira o mundo para a frente do carro apontar para cima
            var pai = player.GetComponent<CarAI>();
            playerPathDistance = pai ? pai.PathDistance : 0f;
            RedrawTrack();
            playerArrow.anchoredPosition = ToMap(player.transform.position);
            playerArrow.localEulerAngles = Vector3.zero;
        }
        else
        {
            playerArrow.anchoredPosition = ToMap(player.transform.position);
            Vector2 dir = Rotate(new Vector2(fwd.x, fwd.z), mapRotation * Mathf.Deg2Rad);
            playerArrow.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(-dir.x, dir.y) * Mathf.Rad2Deg);
        }

        // Bots
        foreach (var ai in CarAI.All)
        {
            if (!ai || ai.transform == player.transform) continue;
            if (!dots.TryGetValue(ai, out var dot))
            {
                var img = UIFactory.MakePanel(dotLayer, "Bot", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(14f, 14f), botColor, false);
                img.sprite = UIFactory.Circle;
                dot = img.rectTransform;
                dots[ai] = dot;
            }
            Vector2 pos = ToMap(ai.transform.position);
            dot.anchoredPosition = pos;
            dot.gameObject.SetActive(!follow || pos.magnitude < size * 0.5f - 8f);
        }
        // Remove pontos de carros que sumiram
        if (dots.Count > CarAI.All.Count)
        {
            var dead = new List<CarAI>();
            foreach (var kv in dots) if (!kv.Key || !CarAI.All.Contains(kv.Key)) dead.Add(kv.Key);
            foreach (var k in dead) { if (dots[k]) Destroy(dots[k].gameObject); dots.Remove(k); }
        }
    }
}
