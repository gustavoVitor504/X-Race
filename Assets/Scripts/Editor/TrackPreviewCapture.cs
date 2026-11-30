using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Menu "Corrida > Capturar imagem da pista": tira uma foto do que aparece na janela Scene
/// e salva em Assets/Resources/TrackPreviews/&lt;nome da cena&gt;.png (o menu usa sozinho).
/// </summary>
public static class TrackPreviewCapture
{
    const int Width = 1280, Height = 720;

    [MenuItem("Corrida/Capturar imagem da pista (vista da Scene)")]
    static void Capture()
    {
        var sv = SceneView.lastActiveSceneView;
        if (sv == null || sv.camera == null)
        {
            EditorUtility.DisplayDialog("Capturar imagem", "Abra a janela Scene e enquadre a pista primeiro.", "OK");
            return;
        }

        var src = sv.camera;
        var go = new GameObject("TrackPreviewCamera") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>();
        cam.transform.SetPositionAndRotation(src.transform.position, src.transform.rotation);
        cam.orthographic = src.orthographic;
        cam.orthographicSize = src.orthographicSize;
        cam.fieldOfView = src.fieldOfView;
        cam.nearClipPlane = src.nearClipPlane;
        cam.farClipPlane = Mathf.Max(src.farClipPlane, 5000f);
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.aspect = (float)Width / Height;

        var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
        try
        {
            var request = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, request))
                RenderPipeline.SubmitRenderRequest(cam, request);
            else
            {
                cam.targetTexture = rt;
                cam.Render();
                cam.targetTexture = null;
            }

            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;

            string sceneName = SceneManager.GetActiveScene().name;
            string dir = "Assets/Resources/TrackPreviews";
            Directory.CreateDirectory(dir);
            string path = $"{dir}/{sceneName}.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();

            EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<Sprite>(path));
            Debug.Log($"Imagem da pista salva em {path}. O menu usa automaticamente para a cena '{sceneName}'.");
        }
        finally
        {
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(go);
        }
    }
}
