using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// Menu inicial: escolher carro (com prévia 3D girando), número de voltas e de bots.
/// Coloque num objeto vazio da cena de menu e arraste os prefabs dos carros na lista.
/// O HUD é criado automaticamente.
public class MainMenu : MonoBehaviour
{
    public List<GameObject> carPrefabs = new List<GameObject>();

    [System.Serializable]
    public class Track
    {
        [Tooltip("Nome que aparece no menu")]
        public string displayName = "Oval";
        [Tooltip("Nome da cena (precisa estar em File > Build Profiles)")]
        public string sceneName = "pista_oval";
        [Tooltip("Marque para pistas sem volta (ex.: rodovia reta). Esconde o seletor de voltas")]
        public bool pointToPoint;
        [Tooltip("Imagem da pista no menu. Vazio = procura Resources/TrackPreviews/<Scene Name>")]
        public Sprite preview;

        public Sprite GetPreview() => preview ? preview : LoadPreview(sceneName);
    }

    static readonly Dictionary<string, Sprite> previewCache = new Dictionary<string, Sprite>();

    /// Procura Resources/TrackPreviews/<cena> como Sprite ou, se não der, como textura.
    static Sprite LoadPreview(string sceneName)
    {
        if (previewCache.TryGetValue(sceneName, out var cached) && cached) return cached;
        string path = "TrackPreviews/" + sceneName;
        Sprite s = Resources.Load<Sprite>(path);
        if (!s)
        {
            var tex = Resources.Load<Texture2D>(path);
            if (tex) s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
        }
        if (s) previewCache[sceneName] = s;
        else Debug.LogWarning($"MainMenu: imagem da pista não encontrada em Resources/{path}.png");
        return s;
    }

    [Tooltip("Pistas disponíveis. Vazio = usa Race Scene Name")]
    public List<Track> tracks = new List<Track>();
    [Tooltip("Usado só quando a lista de pistas está vazia")]
    public string raceSceneName = "pista_oval";
    public string title = "ESCOLHA SEU CARRO";

    [Header("Limites")]
    public int minLaps = 1;
    public int maxLaps = 20;
    public int maxBots = 8;

    [Header("Prévia 3D")]
    [Tooltip("Onde o carro aparece. Vazio = origem da cena")]
    public Transform previewSpot;
    public float turnSpeed = 30f;
    public bool positionCamera = true;

    int carIndex;
    int trackIndex;
    int laps = 3;
    int bots = 3;
    Difficulty difficulty = Difficulty.Medio;

    GameObject preview;
    Transform previewPivot;
    Text carNameText, carCountText, lapsText, botsText, difficultyText, trackText, noPreviewText;
    Image trackPreview;

    void Start()
    {
        Time.timeScale = 1f;
        AudioListener.pause = false;

        if (RaceSettings.HasSettings)
        {
            carIndex = RaceSettings.PlayerCarIndex;
            laps = RaceSettings.Laps;
            bots = RaceSettings.Bots;
            difficulty = RaceSettings.Difficulty;
            trackIndex = RaceSettings.TrackIndex;
        }
        trackIndex = Mathf.Clamp(trackIndex, 0, Mathf.Max(tracks.Count - 1, 0));
        carIndex = Mathf.Clamp(carIndex, 0, Mathf.Max(carPrefabs.Count - 1, 0));
        laps = Mathf.Clamp(laps, minLaps, maxLaps);
        bots = Mathf.Clamp(bots, 0, MaxBotsAllowed);

        SetupStage();
        BuildUI();
        ShowCar(carIndex);
        RefreshTexts();
    }

    Track CurrentTrack => tracks.Count > 0 ? tracks[trackIndex] : null;
    string CurrentScene => CurrentTrack != null ? CurrentTrack.sceneName : raceSceneName;
    bool CurrentIsSprint => CurrentTrack != null && CurrentTrack.pointToPoint;

    int MaxBotsAllowed => Mathf.Clamp(carPrefabs.Count - 1, 0, maxBots);

    // ------------------------------------------------------------------ prévia

    void SetupStage()
    {
        Vector3 spot = previewSpot ? previewSpot.position : Vector3.zero;
        previewPivot = new GameObject("PreviewPivot").transform;
        previewPivot.position = spot;

        // Plataforma giratória
        var platform = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        platform.name = "Platform";
        platform.transform.SetParent(previewPivot, false);
        platform.transform.localPosition = new Vector3(0f, -0.05f, 0f);
        platform.transform.localScale = new Vector3(8f, 0.05f, 8f);
        var mat = platform.GetComponent<Renderer>().material;
        mat.SetColor("_BaseColor", new Color(0.12f, 0.12f, 0.14f));
        mat.color = new Color(0.12f, 0.12f, 0.14f);

        var cam = Camera.main;
        if (positionCamera && cam)
        {
            cam.transform.position = spot + new Vector3(0f, 2.6f, -8.5f);
            cam.transform.LookAt(spot + Vector3.down * 0.9f);
            cam.fieldOfView = 45f;
        }
    }

    void ShowCar(int index)
    {
        if (preview) Destroy(preview);
        if (carPrefabs.Count == 0 || !carPrefabs[index]) return;

        preview = Instantiate(carPrefabs[index], previewPivot);
        preview.transform.localPosition = Vector3.zero;
        preview.transform.localRotation = Quaternion.identity;

        // Só para exibição: sem física nem controle
        var car = preview.GetComponent<CarController>();
        if (car) car.enabled = false;
        var rb = preview.GetComponent<Rigidbody>();
        if (rb) rb.isKinematic = true;
        foreach (var c in preview.GetComponentsInChildren<Collider>()) c.enabled = false;
    }

    void Update()
    {
        if (previewPivot) previewPivot.Rotate(0f, turnSpeed * Time.deltaTime, 0f, Space.World);

        var kb = Keyboard.current;
        if (kb == null) return;
        if (kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame) ChangeCar(-1);
        if (kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame) ChangeCar(1);
        if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) StartRace();
    }

    // ------------------------------------------------------------------ ações

    void ChangeCar(int dir)
    {
        if (carPrefabs.Count == 0) return;
        carIndex = (carIndex + dir + carPrefabs.Count) % carPrefabs.Count;
        ShowCar(carIndex);
        RefreshTexts();
    }

    void ChangeTrack(int dir)
    {
        if (tracks.Count == 0) return;
        trackIndex = (trackIndex + dir + tracks.Count) % tracks.Count;
        RefreshTexts();
    }

    void ChangeLaps(int dir)
    {
        if (CurrentIsSprint) return;
        laps = Mathf.Clamp(laps + dir, minLaps, maxLaps);
        RefreshTexts();
    }

    void ChangeBots(int dir)
    {
        bots = Mathf.Clamp(bots + dir, 0, MaxBotsAllowed);
        RefreshTexts();
    }

    void ChangeDifficulty(int dir)
    {
        int count = System.Enum.GetValues(typeof(Difficulty)).Length;
        difficulty = (Difficulty)Mathf.Clamp((int)difficulty + dir, 0, count - 1);
        RefreshTexts();
    }

    void StartRace()
    {
        if (carPrefabs.Count == 0)
        {
            Debug.LogError("MainMenu: nenhum prefab de carro na lista.");
            return;
        }
        string scene = CurrentScene;
        if (!Application.CanStreamedLevelBeLoaded(scene))
        {
            Debug.LogError($"MainMenu: a cena '{scene}' não está em File > Build Profiles > Scene List.");
            return;
        }

        RaceSettings.HasSettings = true;
        RaceSettings.CarPrefabs = new List<GameObject>(carPrefabs);
        RaceSettings.PlayerCarIndex = carIndex;
        RaceSettings.Laps = laps;
        RaceSettings.Bots = bots;
        RaceSettings.Difficulty = difficulty;
        RaceSettings.TrackIndex = trackIndex;
        RaceSettings.MenuSceneName = SceneManager.GetActiveScene().name;
        SceneManager.LoadScene(scene);
    }

    void RefreshTexts()
    {
        carNameText.text = carPrefabs.Count > 0 && carPrefabs[carIndex] ? carPrefabs[carIndex].name.ToUpper() : "-";
        carCountText.text = $"{carIndex + 1} / {carPrefabs.Count}";
        lapsText.text = CurrentIsSprint ? "—" : laps.ToString();
        trackText.text = CurrentTrack != null
            ? CurrentTrack.displayName.ToUpper() + (CurrentTrack.pointToPoint ? "  <size=26>(sem volta)</size>" : "")
            : CurrentScene.ToUpper();

        Sprite img = CurrentTrack != null ? CurrentTrack.GetPreview() : LoadPreview(CurrentScene);
        trackPreview.sprite = img;
        trackPreview.color = img ? Color.white : new Color(0.1f, 0.1f, 0.12f, 1f);
        noPreviewText.text = img ? "" : "sem imagem";
        botsText.text = bots.ToString();
        difficultyText.text = RaceSettings.Label(difficulty);
        difficultyText.color = difficulty == Difficulty.Facil ? new Color(0.5f, 1f, 0.55f)
                             : difficulty == Difficulty.Medio ? new Color(1f, 0.84f, 0.3f)
                             : new Color(1f, 0.4f, 0.35f);
    }

    // ------------------------------------------------------------------ UI

    void BuildUI()
    {
        UIFactory.EnsureEventSystem();
        var root = UIFactory.CreateCanvas("MenuUI", transform, 0);
        var top = new Vector2(0.5f, 1f);
        var bottom = new Vector2(0.5f, 0f);
        var gold = new Color(1f, 0.84f, 0.3f);
        var btnColor = new Color(0.16f, 0.16f, 0.2f, 0.92f);
        var accent = new Color(0.9f, 0.2f, 0.15f, 1f);

        var t = UIFactory.MakeText(root, "Title", top, new Vector2(0, -40), new Vector2(1600, 90), 72, TextAnchor.UpperCenter, title);
        t.fontStyle = FontStyle.Bold;
        carNameText = UIFactory.MakeText(root, "CarName", top, new Vector2(0, -140), new Vector2(1200, 70), 56, TextAnchor.UpperCenter);
        carNameText.color = gold;
        carCountText = UIFactory.MakeText(root, "CarCount", top, new Vector2(0, -210), new Vector2(400, 40), 28, TextAnchor.UpperCenter);

        // Setas de troca de carro
        UIFactory.MakeButton(root, "Prev", new Vector2(0f, 0.5f), new Vector2(80, 60), new Vector2(110, 110), "<", 72, btnColor, () => Click(() => ChangeCar(-1)));
        UIFactory.MakeButton(root, "Next", new Vector2(1f, 0.5f), new Vector2(-80, 60), new Vector2(110, 110), ">", 72, btnColor, () => Click(() => ChangeCar(1)));

        // Painel de opções
        var panel = UIFactory.MakePanel(root, "Options", bottom, new Vector2(0, 170), new Vector2(1300, 140), new Color(0f, 0f, 0f, 0.55f));
        lapsText = BuildStepper(panel.transform, "VOLTAS", -430f, btnColor, () => Click(() => ChangeLaps(-1)), () => Click(() => ChangeLaps(1)));
        botsText = BuildStepper(panel.transform, "BOTS", 0f, btnColor, () => Click(() => ChangeBots(-1)), () => Click(() => ChangeBots(1)));
        difficultyText = BuildStepper(panel.transform, "DIFICULDADE", 430f, btnColor, () => Click(() => ChangeDifficulty(-1)), () => Click(() => ChangeDifficulty(1)), 150f);

        // Imagem da pista (canto superior direito)
        var card = UIFactory.MakePanel(root, "TrackCard", new Vector2(1f, 1f), new Vector2(-30, -30), new Vector2(440, 290), new Color(0f, 0f, 0f, 0.6f));
        trackPreview = UIFactory.MakePanel(card.transform, "TrackPreview", new Vector2(0.5f, 1f), new Vector2(0, -12), new Vector2(416, 234), Color.white, false);
        trackPreview.preserveAspect = true;
        noPreviewText = UIFactory.MakeText(trackPreview.transform, "NoPreview", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(400, 40), 26, TextAnchor.MiddleCenter);
        noPreviewText.color = new Color(1f, 1f, 1f, 0.5f);
        UIFactory.MakeText(card.transform, "CardLabel", new Vector2(0.5f, 0f), new Vector2(0, 8), new Vector2(400, 34), 24, TextAnchor.LowerCenter, "PISTA SELECIONADA");

        // Seletor de pista
        var trackPanel = UIFactory.MakePanel(root, "Track", bottom, new Vector2(0, 325), new Vector2(900, 100), new Color(0f, 0f, 0f, 0.55f));
        UIFactory.MakeText(trackPanel.transform, "TrackLabel", new Vector2(0.5f, 0.5f), new Vector2(0, 28), new Vector2(400, 36), 26, TextAnchor.MiddleCenter, "PISTA");
        trackText = UIFactory.MakeText(trackPanel.transform, "TrackValue", new Vector2(0.5f, 0.5f), new Vector2(0, -14), new Vector2(640, 56), 42, TextAnchor.MiddleCenter);
        trackText.fontStyle = FontStyle.Bold;
        UIFactory.MakeButton(trackPanel.transform, "TrackPrev", new Vector2(0f, 0.5f), new Vector2(50, 0), new Vector2(70, 70), "<", 44, btnColor, () => Click(() => ChangeTrack(-1)));
        UIFactory.MakeButton(trackPanel.transform, "TrackNext", new Vector2(1f, 0.5f), new Vector2(-50, 0), new Vector2(70, 70), ">", 44, btnColor, () => Click(() => ChangeTrack(1)));

        UIFactory.MakeButton(root, "Race", bottom, new Vector2(0, 40), new Vector2(440, 100), "CORRER", 52, accent, () => Click(StartRace));

        var hint = UIFactory.MakeText(root, "Hint", new Vector2(1f, 0f), new Vector2(-30, 20), new Vector2(700, 40), 24, TextAnchor.LowerRight,
            "A/D ou ←/→ trocar carro    ENTER correr");
        hint.color = new Color(1f, 1f, 1f, 0.6f);
    }

    Text BuildStepper(Transform parent, string label, float x, Color btnColor,
                      UnityEngine.Events.UnityAction minus, UnityEngine.Events.UnityAction plus, float spread = 110f)
    {
        var center = new Vector2(0.5f, 0.5f);
        UIFactory.MakeText(parent, label + "Label", center, new Vector2(x, 38), new Vector2(300, 40), 30, TextAnchor.MiddleCenter, label);
        UIFactory.MakeButton(parent, label + "Minus", center, new Vector2(x - spread, -18), new Vector2(70, 70), "-", 48, btnColor, minus);
        UIFactory.MakeButton(parent, label + "Plus", center, new Vector2(x + spread, -18), new Vector2(70, 70), "+", 48, btnColor, plus);
        var value = UIFactory.MakeText(parent, label + "Value", center, new Vector2(x, -18), new Vector2(spread * 2f - 80f, 70), spread > 110f ? 40 : 54, TextAnchor.MiddleCenter);
        value.fontStyle = FontStyle.Bold;
        return value;
    }

    // Tira o foco do botão após o clique (para o ENTER não "clicar" de novo)
    static void Click(System.Action action)
    {
        action();
        if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
    }
}
