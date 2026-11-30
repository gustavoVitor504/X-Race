using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// Linha grossa (com contorno) feita de Images comuns da UI, uma por segmento.
public class MinimapLine : MonoBehaviour
{
    public bool closed;
    public float width = 6f;
    public Color color = Color.white;
    public Color outlineColor = Color.black;

    RectTransform outlineLayer, mainLayer;
    readonly List<RectTransform> outlinePool = new List<RectTransform>();
    readonly List<RectTransform> mainPool = new List<RectTransform>();

    void EnsureLayers()
    {
        if (mainLayer) return;
        outlineLayer = MakeLayer("Outline");
        mainLayer = MakeLayer("Main");
    }

    RectTransform MakeLayer(string n)
    {
        var go = new GameObject(n, typeof(RectTransform));
        go.transform.SetParent(transform, false);
        var rt = (RectTransform)go.transform;
        UIFactory.Stretch(rt);
        return rt;
    }

    public void SetPoints(List<Vector2> pts)
    {
        EnsureLayers();
        int n = pts.Count;
        int segs = n < 2 ? 0 : (closed ? n : n - 1);
        int used = 0;
        for (int i = 0; i < segs; i++)
        {
            Vector2 a = pts[i], b = pts[(i + 1) % n];
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 0.01f) continue;
            float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            Vector2 mid = (a + b) * 0.5f;
            Place(Get(outlinePool, outlineLayer, used, outlineColor), mid, len + width + 4f, width + 4f, angle);
            Place(Get(mainPool, mainLayer, used, color), mid, len + width, width, angle);
            used++;
        }
        for (int i = used; i < mainPool.Count; i++)
        {
            mainPool[i].gameObject.SetActive(false);
            outlinePool[i].gameObject.SetActive(false);
        }
    }

    static RectTransform Get(List<RectTransform> pool, RectTransform parent, int index, Color c)
    {
        while (pool.Count <= index)
        {
            var img = UIFactory.MakePanel(parent, "Seg", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one, c, false);
            pool.Add(img.rectTransform);
        }
        var rt = pool[index];
        if (!rt.gameObject.activeSelf) rt.gameObject.SetActive(true);
        rt.GetComponent<Image>().color = c;
        return rt;
    }

    static void Place(RectTransform rt, Vector2 pos, float length, float thickness, float angle)
    {
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(length, thickness);
        rt.localEulerAngles = new Vector3(0f, 0f, angle);
    }
}
