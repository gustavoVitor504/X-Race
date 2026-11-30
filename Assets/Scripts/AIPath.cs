using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// Traçado que os bots seguem. Pode ser um circuito fechado (loop) ou um trecho aberto
/// (ponto a ponto, ex.: rodovia reta).
/// Formas de criar:
///  1) Gravar: dê Play com 0 bots, aperte F9, percorra a pista, aperte F9 de novo e saia do Play.
///  2) Manual: crie objetos vazios como filhos deste objeto, na ordem do percurso.
///  3) Automático (só ponto a ponto): sem pontos, o RaceManager cria uma reta da largada até a chegada.
public class AIPath : MonoBehaviour
{
    [Tooltip("Ligado = circuito fechado (o último ponto liga no primeiro). Desligado = percurso aberto")]
    public bool loop = true;

    [Tooltip("Pontos do traçado (preenchido pela gravação). Vazio = usa os filhos")]
    public List<Vector3> points = new List<Vector3>();

    [Header("Gravação (F9 no Play)")]
    public float recordSpacing = 4f;

    public float Length { get; private set; }
    public int Count => pts.Count;
    public IReadOnlyList<Vector3> Points => pts;
    public bool IsValid => pts.Count >= (loop ? 3 : 2);

    readonly List<Vector3> pts = new List<Vector3>();
    readonly List<float> dist = new List<float>(); // distância acumulada até cada ponto

    bool recording;
    CarController recordCar;
    readonly List<Vector3> recorded = new List<Vector3>();

    int SegmentCount => loop ? pts.Count : Mathf.Max(pts.Count - 1, 0);

    void Awake() => Rebuild();

    public void Rebuild()
    {
        pts.Clear();
        if (points.Count >= 2) pts.AddRange(points);
        else foreach (Transform c in transform) pts.Add(c.position);

        dist.Clear();
        Length = 0f;
        for (int i = 0; i < pts.Count; i++)
        {
            dist.Add(Length);
            if (i < SegmentCount) Length += Vector3.Distance(pts[i], pts[(i + 1) % pts.Count]);
        }
    }

    public float Delta(float from, float to)
    {
        if (!loop || Length <= 0f) return to - from;
        return Mathf.Repeat(to - from + Length * 0.5f, Length) - Length * 0.5f;
    }

    int SegmentAt(float d)
    {
        int lo = 0, hi = SegmentCount - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (dist[mid] <= d) lo = mid; else hi = mid - 1;
        }
        return lo;
    }

    public Vector3 PointAt(float d)
    {
        if (loop) d = Length > 0f ? Mathf.Repeat(d, Length) : 0f;
        else
        {
            // Fora das pontas: continua em linha reta
            if (d <= 0f) return pts[0] + (pts[1] - pts[0]).normalized * d;
            if (d >= Length)
            {
                int n = pts.Count;
                return pts[n - 1] + (pts[n - 1] - pts[n - 2]).normalized * (d - Length);
            }
        }
        int i = SegmentAt(d);
        Vector3 a = pts[i], b = pts[(i + 1) % pts.Count];
        float segLen = Vector3.Distance(a, b);
        return segLen > 0.001f ? Vector3.Lerp(a, b, (d - dist[i]) / segLen) : a;
    }

    public Vector3 DirectionAt(float d)
    {
        Vector3 dir = PointAt(d + 2f) - PointAt(d - 2f);
        return dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward;
    }

    public float Project(Vector3 pos, ref int hint, int searchRange = 12)
    {
        int segs = SegmentCount;
        if (segs == 0) return 0f;
        bool full = hint < 0;
        int start = full ? 0 : hint - searchRange;
        int end = full ? segs : hint + searchRange;
        if (!loop) { start = Mathf.Max(start, 0); end = Mathf.Min(end, segs); }

        float best = float.MaxValue, bestD = 0f;
        int bestSeg = 0;
        int n = pts.Count;
        for (int k = start; k < end; k++)
        {
            int i = ((k % n) + n) % n;
            Vector3 a = pts[i], b = pts[(i + 1) % n];
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 0.0001f ? Vector3.Dot(pos - a, ab) / ab.sqrMagnitude : 0f;

            bool openStart = !loop && i == 0;
            bool openEnd = !loop && i == segs - 1;
            t = Mathf.Clamp(t, openStart ? float.MinValue : 0f, openEnd ? float.MaxValue : 1f);
            Vector3 p = a + ab * t;
            float sq = (pos - p).sqrMagnitude;
            if (sq < best)
            {
                best = sq;
                bestSeg = i;
                bestD = dist[i] + ab.magnitude * t;
            }
        }
        hint = bestSeg;
        return bestD;
    }

    // ------------------------------------------------------------------ gravação

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null && kb.f9Key.wasPressedThisFrame)
        {
            if (!recording) StartRecording();
            else StopRecording();
        }

        if (recording && recordCar)
        {
            Vector3 p = recordCar.transform.position + Vector3.up * 0.5f;
            if (recorded.Count == 0 || Vector3.Distance(recorded[recorded.Count - 1], p) >= recordSpacing)
                recorded.Add(p);
        }
    }

    void StartRecording()
    {
        recordCar = null;
        foreach (var c in FindObjectsByType<CarController>(FindObjectsSortMode.None))
            if (!c.isAI) { recordCar = c; break; }
        if (!recordCar) { Debug.LogWarning("AIPath: nenhum carro do jogador para gravar."); return; }

        recorded.Clear();
        recording = true;
        Debug.Log("AIPath: GRAVANDO traçado. Percorra a pista e aperte F9 de novo.");
    }

    void StopRecording()
    {
        recording = false;
        // Circuito: remove pontos finais que já encostam no início
        if (loop)
            while (recorded.Count > 3 && Vector3.Distance(recorded[recorded.Count - 1], recorded[0]) < recordSpacing * 1.5f)
                recorded.RemoveAt(recorded.Count - 1);

        if (recorded.Count < 5)
        {
            Debug.LogWarning("AIPath: traçado curto demais, nada salvo.");
            return;
        }

        points = new List<Vector3>(recorded);
        Rebuild();
        Debug.Log($"AIPath: traçado gravado com {points.Count} pontos ({Length:0} m). Saia do Play para salvar.");
#if UNITY_EDITOR
        AIPathEditorSaver.Store(this, points);
#endif
    }

    void OnGUI()
    {
        if (!recording) return;
        GUI.color = Color.red;
        GUI.Label(new Rect(20, Screen.height - 40, 600, 30), $"● GRAVANDO TRAÇADO ({recorded.Count} pontos) - F9 para parar");
    }

    void OnDrawGizmos()
    {
        var list = new List<Vector3>();
        if (Application.isPlaying && pts.Count >= 2) list.AddRange(pts);
        else if (points.Count >= 2) list.AddRange(points);
        else foreach (Transform c in transform) list.Add(c.position);
        if (list.Count < 2) return;

        Gizmos.color = Color.cyan;
        int segs = loop ? list.Count : list.Count - 1;
        for (int i = 0; i < segs; i++)
            Gizmos.DrawLine(list[i], list[(i + 1) % list.Count]);
        foreach (var p in list) Gizmos.DrawSphere(p, 0.3f);
        Gizmos.color = Color.magenta;
        Gizmos.DrawSphere(list[0], 0.8f);
    }
}

#if UNITY_EDITOR
/// <summary>Mantém o traçado gravado no Play e aplica ao componente quando sai do Play.</summary>
static class AIPathEditorSaver
{
    const string Key = "AIPath_Recorded";

    [System.Serializable]
    class Data
    {
        public string objectName;
        public List<Vector3> points;
    }

    public static void Store(AIPath path, List<Vector3> points)
    {
        UnityEditor.SessionState.SetString(Key, JsonUtility.ToJson(new Data { objectName = path.name, points = points }));
    }

    [UnityEditor.InitializeOnLoadMethod]
    static void Init()
    {
        UnityEditor.EditorApplication.playModeStateChanged += state =>
        {
            if (state != UnityEditor.PlayModeStateChange.EnteredEditMode) return;
            string json = UnityEditor.SessionState.GetString(Key, "");
            if (string.IsNullOrEmpty(json)) return;
            UnityEditor.SessionState.EraseString(Key);

            var data = JsonUtility.FromJson<Data>(json);
            foreach (var p in Object.FindObjectsByType<AIPath>(FindObjectsSortMode.None))
            {
                if (p.name != data.objectName) continue;
                UnityEditor.Undo.RecordObject(p, "Gravar traçado da IA");
                p.points = data.points;
                UnityEditor.EditorUtility.SetDirty(p);
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(p.gameObject.scene);
                Debug.Log($"AIPath: traçado salvo em '{p.name}'. Salve a cena (Ctrl+S).");
                break;
            }
        };
    }
}
#endif
