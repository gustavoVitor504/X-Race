using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// Controla a corrida: cria os carros no grid (jogador + bots), semáforo com contagem,
/// voltas pelos checkpoints, classificação em tempo real e tela de resultado.
/// As escolhas vêm do menu (RaceSettings). Dando Play direto na pista, usa os valores padrão abaixo.
public class RaceManager : MonoBehaviour
{
    public enum RaceState { Countdown, Racing, Finished }
    public enum GridSlot { Last, First, Random }
    public enum RaceType { Circuito, PontoAPonto }

    public class Racer
    {
        public CarController car;
        public CarAI ai;
        public string name;
        public bool isPlayer;
        public int laps;
        public int nextCheckpoint;
        public float lapStart;
        public float bestLap = float.MaxValue;
        public bool finished;
        public float finishTime;
        public int finishOrder;
        public int position;
        public readonly List<float> lapTimes = new List<float>();
        public Vector3 lastSafePos;
        public Quaternion lastSafeRot;
    }

    [Header("Carros (usado ao dar Play direto na pista, sem menu)")]
    public List<GameObject> carPrefabs = new List<GameObject>();
    public int defaultPlayerCar = 0;
    [Min(1)] public int totalLaps = 3;
    [Min(0)] public int defaultBots = 3;
    public Difficulty defaultDifficulty = Difficulty.Medio;

    [System.Serializable]
    public class DifficultyLevel
    {
        [Tooltip("Fração da velocidade máxima dos bots (mín / máx sorteado para cada bot)")]
        public Vector2 skill;
        [Tooltip("Quanto freiam nas curvas (maior = mais cuidadosos = mais lentos)")]
        public Vector2 cornerCaution;
    }

    [Header("Dificuldade dos bots")]
    public DifficultyLevel facil = new DifficultyLevel { skill = new Vector2(0.70f, 0.80f), cornerCaution = new Vector2(0.75f, 0.90f) };
    public DifficultyLevel medio = new DifficultyLevel { skill = new Vector2(0.84f, 0.93f), cornerCaution = new Vector2(0.55f, 0.75f) };
    public DifficultyLevel dificil = new DifficultyLevel { skill = new Vector2(0.95f, 1.03f), cornerCaution = new Vector2(0.40f, 0.55f) };

    Difficulty difficulty;

    [Header("Grid de largada")]
    [Tooltip("Posição do pole (1º lugar). Vazio = 8 m atrás da linha de chegada")]
    public Transform gridStart;
    public float gridRowSpacing = 9f;
    public float gridColumnSpacing = 5f;
    public GridSlot playerGridSlot = GridSlot.Last;

    [Header("Pista")]
    [Tooltip("Circuito = voltas. Ponto a Ponto = da largada até a chegada uma vez (ex.: rodovia reta)")]
    public RaceType raceType = RaceType.Circuito;
    [Tooltip("Cria o minimapa a partir do AIPath (adicione o componente Minimap aqui para ajustar)")]
    public bool showMinimap = true;
    public Checkpoint finishLine;
    [Tooltip("Checkpoints NA ORDEM (sem a linha de chegada). Vazio = filhos do objeto 'Checkpoints'")]
    public List<Checkpoint> checkpoints = new List<Checkpoint>();
    public AIPath aiPath;
    [Tooltip("Só usado quando não há checkpoints: tempo mínimo de uma volta")]
    public float minLapTime = 10f;

    [Header("Semáforo")]
    public float lightInterval = 1f;
    public float startDelay = 1f;
    [Tooltip("Se definido, cria um semáforo 3D simples nessa posição/rotação")]
    public Transform trafficLight3DAnchor;

    [Header("Sons (opcional)")]
    public AudioClip beepCountdown;
    public AudioClip beepGo;
    public AudioClip lapSound;
    public AudioClip finishSound;

    [Header("Eventos")]
    public UnityEvent onRaceStart;
    public UnityEvent<int> onLapCompleted;
    public UnityEvent onRaceFinished;

    public RaceState State { get; private set; } = RaceState.Countdown;
    public Racer Player { get; private set; }
    public readonly List<Racer> racers = new List<Racer>();
    readonly List<Racer> standings = new List<Racer>();

    static readonly Color RedOn = new Color(1f, 0.1f, 0.05f);
    static readonly Color GreenOn = new Color(0.1f, 1f, 0.25f);
    static readonly Color LampOff = new Color(0.12f, 0.12f, 0.12f);
    static readonly Color Gold = new Color(1f, 0.84f, 0.3f);

    int laps;
    float raceStartTime;
    int finishCounter;
    int lastPlayerPosition;
    AudioSource audioSource;

    // HUD
    Text lapText, timeText, lapTimeText, bestText, speedText, centerText, posText, finishText, coinText;
    readonly List<Text> boardRows = new List<Text>();
    GameObject lightsPanel, finishPanel;
    readonly List<Image> uiLamps = new List<Image>();
    readonly List<Material> lamps3D = new List<Material>();
    Coroutine messageRoutine;

    // ================================================================== setup

    void Awake()
    {
        if (!finishLine)
            foreach (var cp in FindObjectsByType<Checkpoint>(FindObjectsSortMode.None))
                if (cp.isFinishLine) { finishLine = cp; break; }

        if (checkpoints.Count == 0)
        {
            var parent = GameObject.Find("Checkpoints");
            if (parent)
                foreach (Transform child in parent.transform)
                    if (child.TryGetComponent(out Checkpoint cp) && !cp.isFinishLine)
                        checkpoints.Add(cp);
        }
        if (!aiPath) aiPath = FindFirstObjectByType<AIPath>();
        if (IsSprint) SetupSprintPath();

        if (!finishLine) Debug.LogError("RaceManager: nenhuma linha de chegada (Checkpoint com 'Is Finish Line').", this);
        if (finishLine) finishLine.manager = this;
        foreach (var cp in checkpoints) cp.manager = this;

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;

        SpawnCars();
        BuildHud();
        if (trafficLight3DAnchor) Build3DTrafficLight();
        if (showMinimap && !GetComponent<Minimap>()) gameObject.AddComponent<Minimap>();

        var cam = FindFirstObjectByType<CarCamera>();
        if (cam && Player != null) cam.target = Player.car.transform;
    }

    public bool IsSprint => raceType == RaceType.PontoAPonto;
    float finishPathDistance;

    /// Ponto a ponto: garante um traçado aberto. Sem traçado, cria uma reta da largada até a chegada.
    void SetupSprintPath()
    {
        if (!gridStart) Debug.LogError("RaceManager (Ponto a Ponto): defina o Grid Start (posição de largada).", this);

        if (!aiPath)
        {
            aiPath = new GameObject("AIPath (automático)").AddComponent<AIPath>();
            aiPath.loop = false;
        }
        if (aiPath.loop)
        {
            Debug.LogWarning("RaceManager: corrida Ponto a Ponto com AIPath em loop. Desligando o loop.", aiPath);
            aiPath.loop = false;
        }
        // O Awake do AIPath pode ainda não ter rodado: monta o traçado agora com os pontos gravados.
        aiPath.Rebuild();
        if (aiPath.IsValid)
            Debug.Log($"RaceManager: usando o traçado do AIPath ({aiPath.Count} pontos, {aiPath.Length:0} m).", aiPath);

        if (!aiPath.IsValid && gridStart && finishLine)
        {
            Vector3 start = gridStart.position;
            Vector3 end = finishLine.transform.position;
            Vector3 dir = Vector3.ProjectOnPlane(end - start, Vector3.up).normalized;
            Vector3 from = start - dir * 60f;           // um pouco antes do grid
            Vector3 to = end + dir * 300f;              // continua depois da chegada
            float total = Vector3.Distance(Flat(from), Flat(to));
            var pts = new List<Vector3>();
            for (float d = 0f; d <= total; d += 10f)
            {
                Vector3 p = from + dir * d;
                p.y = Mathf.Lerp(from.y, to.y, d / total);
                if (Physics.Raycast(p + Vector3.up * 50f, Vector3.down, out var hit, 150f, ~0, QueryTriggerInteraction.Ignore))
                    p.y = hit.point.y + 0.5f;
                pts.Add(p);
            }
            aiPath.points = pts;
            aiPath.Rebuild();
            Debug.Log($"RaceManager: traçado reto automático criado ({aiPath.Length:0} m).");
        }

        if (aiPath.IsValid && finishLine)
        {
            int hint = -1;
            finishPathDistance = aiPath.Project(finishLine.transform.position, ref hint);
        }
    }

    float RemainingDistance(Racer r)
    {
        if (aiPath && aiPath.IsValid && r.ai) return finishPathDistance - r.ai.PathDistance;
        return finishLine ? Vector3.Distance(r.car.transform.position, finishLine.transform.position) : 0f;
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    void SpawnCars()
    {
        List<GameObject> prefabs;
        int playerIndex, bots;
        if (RaceSettings.HasSettings && RaceSettings.CarPrefabs.Count > 0)
        {
            prefabs = RaceSettings.CarPrefabs;
            playerIndex = RaceSettings.PlayerCarIndex;
            laps = RaceSettings.Laps;
            bots = RaceSettings.Bots;
            difficulty = RaceSettings.Difficulty;
        }
        else
        {
            prefabs = carPrefabs;
            playerIndex = defaultPlayerCar;
            laps = totalLaps;
            bots = defaultBots;
            difficulty = defaultDifficulty;
        }
        if (IsSprint) laps = 1;

        var sceneCars = FindObjectsByType<CarController>(FindObjectsSortMode.None);

        // Sem prefabs configurados: usa o carro que já está na cena (modo antigo).
        if (prefabs.Count == 0)
        {
            if (sceneCars.Length == 0) { Debug.LogError("RaceManager: nenhum carro na cena e nenhum prefab.", this); return; }
            AddRacer(sceneCars[0], true);
            return;
        }

        // Carros colocados à mão na cena são removidos: o grid é montado aqui.
        foreach (var c in sceneCars)
        {
            c.gameObject.SetActive(false);
            Destroy(c.gameObject);
        }

        playerIndex = Mathf.Clamp(playerIndex, 0, prefabs.Count - 1);
        var botPool = new List<GameObject>();
        for (int i = 0; i < prefabs.Count; i++)
            if (i != playerIndex && prefabs[i]) botPool.Add(prefabs[i]);
        Shuffle(botPool);
        bots = Mathf.Clamp(bots, 0, botPool.Count);

        int total = bots + 1;
        int playerSlot = playerGridSlot == GridSlot.First ? 0
                       : playerGridSlot == GridSlot.Last ? total - 1
                       : Random.Range(0, total);

        int botIdx = 0;
        for (int slot = 0; slot < total; slot++)
        {
            bool isPlayer = slot == playerSlot;
            var prefab = isPlayer ? prefabs[playerIndex] : botPool[botIdx++];
            GridPose(slot, out var pos, out var rot);
            var go = Instantiate(prefab, pos, rot);
            go.name = prefab.name;
            var car = go.GetComponent<CarController>();
            if (!car) car = go.AddComponent<CarController>();
            car.displayName = prefab.name;
            car.Teleport(pos, rot);
            AddRacer(car, isPlayer);
        }
    }

    void AddRacer(CarController car, bool isPlayer)
    {
        car.isAI = !isPlayer;
        car.canDrive = false;
        if (!car.GetComponent<CarAudio>()) car.gameObject.AddComponent<CarAudio>();
        var ai = car.GetComponent<CarAI>();
        if (!ai) ai = car.gameObject.AddComponent<CarAI>();
        ai.path = aiPath;
        if (!isPlayer)
        {
            var lvl = difficulty == Difficulty.Facil ? facil : difficulty == Difficulty.Dificil ? dificil : medio;
            ai.skill = Random.Range(lvl.skill.x, lvl.skill.y);
            ai.cornerCaution = Random.Range(lvl.cornerCaution.x, lvl.cornerCaution.y);
            ai.laneOffset = Random.Range(-1.5f, 1.5f);
        }

        var r = new Racer
        {
            car = car,
            ai = ai,
            isPlayer = isPlayer,
            name = isPlayer ? "VOCÊ" : (string.IsNullOrEmpty(car.displayName) ? car.name : car.displayName),
            lastSafePos = car.transform.position,
            lastSafeRot = car.transform.rotation
        };
        racers.Add(r);
        standings.Add(r);
        if (isPlayer) Player = r;
    }

    void GridPose(int slot, out Vector3 pos, out Quaternion rot)
    {
        Vector3 fwd, pole;
        if (gridStart)
        {
            fwd = gridStart.forward;
            pole = gridStart.position;
        }
        else if (finishLine)
        {
            fwd = finishLine.transform.forward;
            pole = finishLine.transform.position - fwd * 8f;
        }
        else
        {
            fwd = transform.forward;
            pole = transform.position;
        }
        fwd = Vector3.ProjectOnPlane(fwd, Vector3.up).normalized;
        Vector3 right = Vector3.Cross(Vector3.up, fwd);

        int row = slot / 2, col = slot % 2;
        pos = pole - fwd * (row * gridRowSpacing + col * gridRowSpacing * 0.5f)
                   + right * (col == 0 ? -gridColumnSpacing * 0.5f : gridColumnSpacing * 0.5f);

        // Encosta no chão
        if (Physics.Raycast(pos + Vector3.up * 30f, Vector3.down, out var hit, 80f, ~0, QueryTriggerInteraction.Ignore))
            pos = hit.point + Vector3.up * 0.3f;
        rot = Quaternion.LookRotation(fwd, Vector3.up);
    }

    static void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    // ================================================================== corrida

    void Start() => StartCoroutine(CountdownRoutine());

    IEnumerator CountdownRoutine()
    {
        State = RaceState.Countdown;
        SetLamps(-1, false);
        lightsPanel.SetActive(true);
        centerText.text = "PREPARAR";
        yield return new WaitForSeconds(startDelay);

        for (int i = 0; i < 3; i++)
        {
            SetLamps(i, false);
            centerText.text = (3 - i).ToString();
            Play(beepCountdown ? beepCountdown : ProceduralAudio.CountdownBeep);
            yield return new WaitForSeconds(lightInterval);
        }

        SetLamps(2, true);
        centerText.text = "GO!";
        Play(beepGo ? beepGo : ProceduralAudio.GoBeep);

        State = RaceState.Racing;
        raceStartTime = Time.time;
        foreach (var r in racers)
        {
            r.lapStart = Time.time;
            r.car.canDrive = true;
        }
        lastPlayerPosition = Player != null ? Player.position : 0;
        onRaceStart?.Invoke();

        yield return new WaitForSeconds(1.2f);
        if (centerText.text == "GO!") centerText.text = "";
        lightsPanel.SetActive(false);
        SetLamps(-1, false);
    }

    Racer Find(CarController car)
    {
        foreach (var r in racers) if (r.car == car) return r;
        return null;
    }

    public void OnCheckpointPassed(Checkpoint cp, CarController car)
    {
        if (State == RaceState.Countdown) return;
        var r = Find(car);
        if (r == null || r.finished) return;

        if (cp.isFinishLine)
        {
            bool lapValid = checkpoints.Count == 0
                ? Time.time - r.lapStart >= minLapTime
                : r.nextCheckpoint >= checkpoints.Count;

            if (lapValid)
            {
                r.lastSafePos = cp.transform.position;
                r.lastSafeRot = Quaternion.LookRotation(Vector3.ProjectOnPlane(cp.transform.forward, Vector3.up));
                CompleteLap(r);
            }
            else if (r.isPlayer && checkpoints.Count > 0 && r.nextCheckpoint > 0)
                ShowMessage("CHECKPOINT PERDIDO!", 1.5f);
            return;
        }

        int index = checkpoints.IndexOf(cp);
        if (index == r.nextCheckpoint)
        {
            r.nextCheckpoint++;
            r.lastSafePos = cp.transform.position;
            r.lastSafeRot = Quaternion.LookRotation(Vector3.ProjectOnPlane(cp.transform.forward, Vector3.up));
        }
    }

    void CompleteLap(Racer r)
    {
        float lapTime = Time.time - r.lapStart;
        r.lapTimes.Add(lapTime);
        if (lapTime < r.bestLap) r.bestLap = lapTime;
        r.laps++;
        r.lapStart = Time.time;
        r.nextCheckpoint = 0;

        if (r.laps >= laps)
        {
            r.finished = true;
            r.finishTime = Time.time - raceStartTime;
            r.finishOrder = ++finishCounter;
            // Ponto a ponto: depois da chegada o carro freia e para (bots seguem desviando dele)
            if (IsSprint) r.ai.speedLimitKmh = 0f;
            if (r.isPlayer) FinishRaceForPlayer();
            return;
        }

        if (r.isPlayer)
        {
            onLapCompleted?.Invoke(r.laps);
            Play(lapSound ? lapSound : ProceduralAudio.LapChime);
            ShowMessage(r.laps == laps - 1 ? "ÚLTIMA VOLTA!" : $"VOLTA {r.laps + 1}", 1.5f);
        }
    }

    void FinishRaceForPlayer()
    {
        State = RaceState.Finished;
        // O carro do jogador continua andando sozinho (volta de desaceleração)
        Player.car.isAI = true;
        if (!IsSprint) Player.ai.skill = 0.6f;
        Play(finishSound ? finishSound : ProceduralAudio.FinishFanfare);
        if (messageRoutine != null) StopCoroutine(messageRoutine);
        centerText.text = "";
        UpdateStandings();
        finishPanel.SetActive(true);
        onRaceFinished?.Invoke();
    }

    /// Ordena: quem terminou (pela ordem de chegada), depois voltas, checkpoints e distância.
    void UpdateStandings()
    {
        standings.Sort((a, b) =>
        {
            if (a.finished != b.finished) return a.finished ? -1 : 1;
            if (a.finished) return a.finishOrder.CompareTo(b.finishOrder);
            if (a.laps != b.laps) return b.laps.CompareTo(a.laps);
            if (a.nextCheckpoint != b.nextCheckpoint) return b.nextCheckpoint.CompareTo(a.nextCheckpoint);
            return DistanceToNext(a).CompareTo(DistanceToNext(b));
        });
        for (int i = 0; i < standings.Count; i++) standings[i].position = i + 1;
    }

    float DistanceToNext(Racer r)
    {
        Transform target = r.nextCheckpoint < checkpoints.Count ? checkpoints[r.nextCheckpoint].transform
                         : finishLine ? finishLine.transform : null;
        return target ? Vector3.Distance(r.car.transform.position, target.position) : 0f;
    }

    void Update()
    {
        if (Player == null) return;
        UpdateStandings();
        UpdateHud();

        // Mensagem de liderança
        if (State == RaceState.Racing && Time.time - raceStartTime > 2f && Player.position != lastPlayerPosition)
        {
            if (Player.position == 1) ShowMessage("VOCÊ ASSUMIU A LIDERANÇA!", 1.8f);
            else if (lastPlayerPosition == 1) ShowMessage("VOCÊ PERDEU A LIDERANÇA", 1.5f);
        }
        lastPlayerPosition = Player.position;

        var kb = Keyboard.current;
        if (kb == null) return;

        // ESC = pausar / continuar (durante a largada e a corrida)
        if (State != RaceState.Finished && kb.escapeKey.wasPressedThisFrame)
        {
            if (Paused) Resume(); else Pause();
            return;
        }
        if (Paused) return;

        // R durante a corrida = reposiciona o carro no último checkpoint
        if (State == RaceState.Racing && kb.rKey.wasPressedThisFrame) RespawnPlayer();

        if (State == RaceState.Finished)
        {
            if (kb.rKey.wasPressedThisFrame) Restart();
            if (kb.mKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame) GoToMenu();
        }
    }

    void RespawnPlayer()
    {
        if (aiPath && aiPath.IsValid) Player.ai.Respawn();
        else Player.car.Teleport(Player.lastSafePos + Vector3.up * 1f, Player.lastSafeRot);
    }

    // ================================================================== pause

    public bool Paused { get; private set; }
    GameObject pausePanel;

    public void Pause()
    {
        if (Paused || State == RaceState.Finished) return;
        Paused = true;
        Time.timeScale = 0f;
        AudioListener.pause = true;
        pausePanel.SetActive(true);
    }

    public void Resume()
    {
        if (!Paused) return;
        Paused = false;
        Time.timeScale = 1f;
        AudioListener.pause = false;
        pausePanel.SetActive(false);
        if (UnityEngine.EventSystems.EventSystem.current)
            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
    }

    public void Restart()
    {
        UnpauseTime();
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    static void UnpauseTime()
    {
        Time.timeScale = 1f;
        AudioListener.pause = false;
    }
    void OnCoinScore(int s) { 
        if (coinText) coinText.text = $"MOEDAS <b>{s}</b>"; 
    }

    void OnDestroy()
    {
        UnpauseTime();
        Coin.OnScoreChanged -= OnCoinScore;   // evento estático: tem que desinscrever
    }

    void BuildPauseMenu()
    {
        UIFactory.EnsureEventSystem();
        var root = UIFactory.CreateCanvas("PauseUI", transform, 20); // acima do HUD e do minimapa
        var bg = UIFactory.MakePanel(root, "PausePanel", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, 0.7f), false);
        UIFactory.Stretch(bg.rectTransform);
        bg.raycastTarget = true; // bloqueia cliques no que está atrás
        pausePanel = bg.gameObject;

        var center = new Vector2(0.5f, 0.5f);
        var title = UIFactory.MakeText(bg.transform, "Title", center, new Vector2(0, 230), new Vector2(1000, 120), 100, TextAnchor.MiddleCenter, "PAUSADO");
        title.fontStyle = FontStyle.Bold;

        var btn = new Color(0.16f, 0.16f, 0.2f, 0.95f);
        UIFactory.MakeButton(bg.transform, "Resume", center, new Vector2(0, 70), new Vector2(520, 100), "CONTINUAR", 46, new Color(0.15f, 0.6f, 0.25f, 1f), Resume);
        UIFactory.MakeButton(bg.transform, "Restart", center, new Vector2(0, -50), new Vector2(520, 100), "REINICIAR CORRIDA", 40, btn, Restart);
        UIFactory.MakeButton(bg.transform, "Menu", center, new Vector2(0, -170), new Vector2(520, 100), "MENU PRINCIPAL", 40, new Color(0.75f, 0.2f, 0.15f, 1f), GoToMenu);

        var hint = UIFactory.MakeText(bg.transform, "Hint", center, new Vector2(0, -280), new Vector2(800, 40), 26, TextAnchor.MiddleCenter, "ESC para continuar");
        hint.color = new Color(1f, 1f, 1f, 0.6f);
        pausePanel.SetActive(false);
    }

    public void GoToMenu()
    {
        UnpauseTime();
        if (Application.CanStreamedLevelBeLoaded(RaceSettings.MenuSceneName))
            SceneManager.LoadScene(RaceSettings.MenuSceneName);
        else
            Debug.LogWarning($"Cena '{RaceSettings.MenuSceneName}' não está no Build Profiles.");
    }

    // ================================================================== HUD

    void UpdateHud()
    {
        int shownLap = Mathf.Clamp(Player.laps + 1, 1, laps);
        float raceTime = State == RaceState.Countdown ? 0f
                       : Player.finished ? Player.finishTime : Time.time - raceStartTime;

        if (IsSprint)
        {
            float remaining = Mathf.Max(RemainingDistance(Player), 0f);
            lapText.text = remaining >= 1000f ? $"FALTAM <b>{remaining / 1000f:0.0}</b> km" : $"FALTAM <b>{remaining:0}</b> m";
        }
        else lapText.text = $"VOLTA <b>{shownLap}</b>/{laps}";
        timeText.text = $"TEMPO  {FormatTime(raceTime)}";
        lapTimeText.text = State == RaceState.Racing && !IsSprint ? $"VOLTA  {FormatTime(Time.time - Player.lapStart)}" : "";
        bestText.text = Player.bestLap < float.MaxValue && !IsSprint ? $"MELHOR  {FormatTime(Player.bestLap)}" : "";
        speedText.text = $"<b>{Mathf.RoundToInt(Player.car.SpeedKmh)}</b> <size=36>km/h</size>";
        posText.text = $"<size=60>POS</size> <b>{Player.position}</b><size=60>/{racers.Count}</size>";

        // Tabela lateral
        for (int i = 0; i < boardRows.Count; i++)
        {
            if (i >= standings.Count) { boardRows[i].text = ""; continue; }
            var r = standings[i];
            string extra = r.finished ? "  <color=#7CFF8A>FIM</color>" : "";
            string line = $"{i + 1}.  {r.name}{extra}";
            boardRows[i].text = r.isPlayer ? $"<color=#FFD54A><b>{line}</b></color>" : line;
        }

        if (State == RaceState.Finished) finishText.text = BuildResults();
    }

    string BuildResults()
    {
        var sb = new System.Text.StringBuilder();
        string title = Player.position == 1 ? "VITÓRIA!" : $"DERROTA - {Player.position}º LUGAR";
        sb.AppendLine($"<size=96><b>{title}</b></size>");
        sb.AppendLine($"<size=40>FIM DA CORRIDA  ·  {RaceSettings.Label(difficulty)}</size>");
        sb.AppendLine();
        foreach (var r in standings)
        {
            string time = r.finished ? FormatTime(r.finishTime) : "<color=#999999>correndo...</color>";
            string best = r.bestLap < float.MaxValue ? FormatTime(r.bestLap) : "--:--.---";
            string line = IsSprint
                ? $"{r.position}º   {r.name,-12}   {time}"
                : $"{r.position}º   {r.name,-12}   {time}   <size=26>melhor volta {best}</size>";
            sb.AppendLine(r.isPlayer ? $"<size=38><color=#FFD54A><b>{line}</b></color></size>" : $"<size=36>{line}</size>");
        }
        sb.AppendLine();
        sb.AppendLine($"<size=34><color=#FFD54A>Moedas: {Coin.Score}</color></size>");
        sb.Append("<size=30><color=#BBBBBB>R = correr de novo     M = menu</color></size>");
        return sb.ToString();
    }

    void ShowMessage(string msg, float duration)
    {
        if (messageRoutine != null) StopCoroutine(messageRoutine);
        messageRoutine = StartCoroutine(MessageRoutine(msg, duration));
    }

    IEnumerator MessageRoutine(string msg, float duration)
    {
        centerText.text = msg;
        yield return new WaitForSeconds(duration);
        if (State != RaceState.Countdown) centerText.text = "";
    }

    void Play(AudioClip clip)
    {
        if (clip) audioSource.PlayOneShot(clip);
    }

    static string FormatTime(float t)
    {
        if (t >= float.MaxValue || t < 0f) return "--:--.---";
        int min = (int)(t / 60f);
        float sec = t - min * 60;
        return $"{min:00}:{sec:00.000}";
    }

    void SetLamps(int litUntil, bool green)
    {
        for (int i = 0; i < uiLamps.Count; i++)
            uiLamps[i].color = green ? GreenOn : (i <= litUntil ? RedOn : LampOff);

        for (int i = 0; i < lamps3D.Count; i++)
        {
            bool on = green || i <= litUntil;
            Color c = green ? GreenOn : (on ? RedOn : LampOff);
            lamps3D[i].SetColor("_BaseColor", c);
            lamps3D[i].color = c;
            lamps3D[i].SetColor("_EmissionColor", on ? c * 4f : Color.black);
        }
    }

    void BuildHud()
    {
        var root = UIFactory.CreateCanvas("RaceHUD", transform, 10);
        var TL = new Vector2(0, 1);

        lapText = UIFactory.MakeText(root, "Lap", TL, new Vector2(40, -30), new Vector2(600, 80), 64, TextAnchor.UpperLeft);
        timeText = UIFactory.MakeText(root, "Time", TL, new Vector2(40, -115), new Vector2(600, 50), 36, TextAnchor.UpperLeft);
        lapTimeText = UIFactory.MakeText(root, "LapTime", TL, new Vector2(40, -160), new Vector2(600, 50), 30, TextAnchor.UpperLeft);
        bestText = UIFactory.MakeText(root, "Best", TL, new Vector2(40, -200), new Vector2(600, 50), 30, TextAnchor.UpperLeft);
        bestText.color = Gold;

        // Posição (canto superior direito)
        posText = UIFactory.MakeText(root, "Position", new Vector2(1, 1), new Vector2(-40, -20), new Vector2(500, 130), 110, TextAnchor.UpperRight);

        coinText = UIFactory.MakeText(root, "Coins", new Vector2(1, 1), new Vector2(-40, -150), new Vector2(500, 60), 44, TextAnchor.UpperRight);
        coinText.color = Gold;
        coinText.text = "MOEDAS <b>0</b>";
        Coin.OnScoreChanged += OnCoinScore;

        // Tabela de classificação (lado esquerdo)
        int rows = Mathf.Max(racers.Count, 1);
        var board = UIFactory.MakePanel(root, "Leaderboard", TL, new Vector2(30, -260), new Vector2(360, 24 + rows * 40), new Color(0f, 0f, 0f, 0.45f));
        for (int i = 0; i < rows; i++)
            boardRows.Add(UIFactory.MakeText(board.transform, $"Row{i}", TL, new Vector2(18, -12 - i * 40), new Vector2(330, 40), 30, TextAnchor.UpperLeft));

        speedText = UIFactory.MakeText(root, "Speed", new Vector2(1, 0), new Vector2(-40, 40), new Vector2(500, 120), 96, TextAnchor.LowerRight);

        centerText = UIFactory.MakeText(root, "Center", new Vector2(0.5f, 0.5f), new Vector2(0, 60), new Vector2(1600, 200), 110, TextAnchor.MiddleCenter);
        centerText.fontStyle = FontStyle.Bold;

        // Semáforo
        var lp = UIFactory.MakePanel(root, "TrafficLight", new Vector2(0.5f, 1f), new Vector2(0, -40), new Vector2(420, 150), new Color(0.05f, 0.05f, 0.05f, 0.9f));
        lightsPanel = lp.gameObject;
        for (int i = 0; i < 3; i++)
        {
            var lamp = UIFactory.MakePanel(lp.transform, $"Lamp{i}", new Vector2(0.5f, 0.5f), new Vector2((i - 1) * 130, 0), new Vector2(110, 110), LampOff, false);
            lamp.sprite = UIFactory.Circle;
            uiLamps.Add(lamp);
        }

        // Resultado final
        var fp = UIFactory.MakePanel(root, "FinishPanel", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, 0.75f), false);
        UIFactory.Stretch(fp.rectTransform);
        finishPanel = fp.gameObject;
        finishText = UIFactory.MakeText(fp.transform, "Results", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1400, 1000), 36, TextAnchor.MiddleCenter);
        finishPanel.SetActive(false);

        BuildPauseMenu();
    }

    // ================================================================== semáforo 3D

    void Build3DTrafficLight()
    {
        var root = new GameObject("TrafficLight3D").transform;
        root.SetParent(trafficLight3DAnchor, false);

        MakePrimitive(PrimitiveType.Cylinder, root, new Vector3(0, 2f, 0), new Vector3(0.15f, 2f, 0.15f), new Color(0.2f, 0.2f, 0.2f));
        MakePrimitive(PrimitiveType.Cube, root, new Vector3(0, 4.6f, 0), new Vector3(0.6f, 1.8f, 0.5f), new Color(0.05f, 0.05f, 0.05f));

        for (int i = 0; i < 3; i++)
        {
            var lamp = MakePrimitive(PrimitiveType.Sphere, root, new Vector3(0, 5.15f - i * 0.55f, 0.22f), Vector3.one * 0.42f, LampOff);
            var mat = lamp.GetComponent<Renderer>().material;
            mat.EnableKeyword("_EMISSION");
            lamps3D.Add(mat);
        }
    }

    static GameObject MakePrimitive(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale, Color color)
    {
        var go = GameObject.CreatePrimitive(type);
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        var mat = go.GetComponent<Renderer>().material;
        mat.SetColor("_BaseColor", color);
        mat.color = color;
        return go;
    }
}
