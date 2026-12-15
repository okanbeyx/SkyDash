using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using TMPro;
using Unity.Netcode;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Attach to a single, active, empty GameObject in OnlineGame.
// Player Prefab must be a registered network prefab, not a scene object.
[DisallowMultipleComponent]
public sealed class OnlinePlayerSpawner : MonoBehaviour
{
    private const string GameScene = "OnlineGame";
    private const string LobbyScene = "OnlineLobby";
    private const int Capacity = 8;
    private const double CountdownSeconds = 3d;
    private const double ScheduleLeadSeconds = 1.5d;
    private const double GoVisibleSeconds = 1d;

    [SerializeField] private NetworkObject playerPrefab;
    [SerializeField] private TMP_FontAsset countdownFont;

    // Available on the host for future synchronized obstacle spawning.
    public double ServerRoundStartsAt { get; private set; }

    private NetworkManager manager;
    private NetworkSceneManager networkScenes;
    private bool spawnRequested;
    private GameObject countdownCanvas;
    private TextMeshProUGUI countdownLabel;
    private TextMeshProUGUI scoreLabel;
    private int displayedScore = -1;
    private bool countdownFinished;

    private readonly List<OnlineBirdController> serverBirds = new List<OnlineBirdController>(Capacity);
    private readonly List<OnlineBirdController> visibleBirds = new List<OnlineBirdController>(Capacity);
    private bool finalPublished;
    private GameObject leaderboardPanel;
    private TextMeshProUGUI leaderboardTitle;
    private TextMeshProUGUI[] rankNames;
    private TextMeshProUGUI[] rankScores;
    private TextMeshProUGUI spectatorLabel;
    private GameObject resultPanel;
    private TextMeshProUGUI resultTitle;
    private TextMeshProUGUI resultHeading;
    private TextMeshProUGUI resultBody;
    private double nextRankRefresh;
    private double finalRevealAt = -1d;
    private bool resultShown;

    // Stage 6.11.1: leave the finished match and cleanly return to the online menu.
    private ISession matchSession;
    private bool beganAsHost;
    private ulong localClientId;
    private bool networkWasListening;
    private bool sessionRemoved;
    private bool pendingAutoExit;
    private bool exitInProgress;
    private Button exitButton;
    private TextMeshProUGUI exitButtonText;
    private TextMeshProUGUI exitStatus;

    private void Awake()
    {
        manager = NetworkManager.Singleton;
        matchSession = OnlineSessionManager.CurrentMatchSession;
        beganAsHost = manager != null && manager.IsHost;
        if (manager != null && manager.IsListening)
        {
            localClientId = manager.LocalClientId;
            networkWasListening = true;
            manager.OnClientDisconnectCallback += OnMatchDisconnected;
        }

        if (matchSession != null)
        {
            matchSession.Deleted += OnMatchSessionRemoved;
            matchSession.RemovedFromSession += OnMatchSessionRemoved;
        }

        if (manager == null || !manager.IsServer || !manager.IsListening)
            return;

        networkScenes = manager.SceneManager;
        if (networkScenes == null)
        {
            Debug.LogError("ONLINE SPAWN FAILED | No network scene manager.", this);
            return;
        }

        networkScenes.OnSceneEvent += OnSceneEvent;
    }

    private void OnDestroy()
    {
        if (manager != null)
            manager.OnClientDisconnectCallback -= OnMatchDisconnected;
        if (matchSession != null)
        {
            matchSession.Deleted -= OnMatchSessionRemoved;
            matchSession.RemovedFromSession -= OnMatchSessionRemoved;
        }

        if (networkScenes != null)
            networkScenes.OnSceneEvent -= OnSceneEvent;
        if (countdownCanvas != null)
            Destroy(countdownCanvas);
    }

    // Each client renders the same scheduled countdown using NGO's shared clock.
    // The offline Canvas remains disabled and untouched.
    private void Update()
    {
        // Detect a lost local connection even if a disconnect callback was missed.
        if (networkWasListening && (manager == null ||
            (!manager.IsListening && !manager.ShutdownInProgress)))
        {
            networkWasListening = false;
            if (!exitInProgress) pendingAutoExit = true;
        }

        if (pendingAutoExit && !exitInProgress)
        {
            pendingAutoExit = false;
            ExitMatch();
            return;
        }

        if (exitInProgress || manager == null || !manager.IsListening) return;

        // Only the host decides when the game is over and freezes the results.
        if (manager.IsServer) CheckForFinalResults();
        if (!manager.IsClient) return;

        if (countdownCanvas == null && !countdownFinished)
            CreateCountdownCanvas();

        if (countdownLabel == null) return;

        var player = manager.LocalClient?.PlayerObject;
        if (player == null || !player.IsSpawned ||
            !player.TryGetComponent<OnlineBirdController>(out var bird) ||
            bird.ScheduledRoundStart <= 0d)
        {
            if (!countdownFinished) SetCountdownText("GET READY");
            if (scoreLabel != null) scoreLabel.gameObject.SetActive(false);
            displayedScore = -1;
            return;
        }

        // Keep the personal score visible after the countdown and elimination.
        if (!resultShown && scoreLabel != null && bird.HasStarted)
        {
            if (!scoreLabel.gameObject.activeSelf) scoreLabel.gameObject.SetActive(true);
            if (displayedScore != bird.Score)
            {
                if (displayedScore >= 0 && bird.Score > displayedScore)
                    OnlineGameplayAudio.PlayScore();
                displayedScore = bird.Score;
                scoreLabel.text = displayedScore.ToString();
            }
        }

        UpdateMatchHud(bird);
        if (countdownFinished) return;
        double remaining = bird.ScheduledRoundStart - manager.ServerTime.Time;
        if (remaining > CountdownSeconds)
            SetCountdownText("GET READY");
        else if (remaining > 2d)
            SetCountdownText("3");
        else if (remaining > 1d)
            SetCountdownText("2");
        else if (remaining > 0d)
            SetCountdownText("1");
        else if (remaining > -GoVisibleSeconds)
            SetCountdownText("GO!");
        else
        {
            countdownFinished = true;
            countdownLabel.gameObject.SetActive(false);
        }
    }

    private void CreateCountdownCanvas()
    {
        TMP_FontAsset font = countdownFont != null ? countdownFont : TMP_Settings.defaultFontAsset;
        if (font == null)
        {
            countdownFinished = true;
            Debug.LogWarning("ONLINE COUNTDOWN | No TMP font assigned.", this);
            return;
        }

        // Screen-space overlay canvases are scene roots; never parent to a scaled bird.
        countdownCanvas = new GameObject("OnlineCountdownCanvas", typeof(RectTransform),
            typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        SceneManager.MoveGameObjectToScene(countdownCanvas, gameObject.scene);

        var canvas = countdownCanvas.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;

        var scaler = countdownCanvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var labelObject = new GameObject("CountdownText", typeof(RectTransform),
            typeof(TextMeshProUGUI));
        labelObject.transform.SetParent(countdownCanvas.transform, false);
        countdownLabel = labelObject.GetComponent<TextMeshProUGUI>();
        countdownLabel.font = font;
        countdownLabel.fontSize = 100f;
        countdownLabel.fontStyle = FontStyles.Bold;
        countdownLabel.alignment = TextAlignmentOptions.Center;
        countdownLabel.color = Color.white;
        countdownLabel.outlineColor = new Color32(15, 35, 50, 255);
        countdownLabel.outlineWidth = 0.25f;
        countdownLabel.raycastTarget = false;
        countdownLabel.richText = false;
        countdownLabel.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
        countdownLabel.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        countdownLabel.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        countdownLabel.rectTransform.anchoredPosition = new Vector2(0f, 60f);
        countdownLabel.rectTransform.sizeDelta = new Vector2(1000f, 180f);
        SetCountdownText("GET READY");

        // Reuse the scene's already assigned pixel font and existing Canvas.
        var scoreObject = new GameObject("OnlineScoreText", typeof(RectTransform),
            typeof(TextMeshProUGUI));
        scoreObject.transform.SetParent(countdownCanvas.transform, false);
        scoreLabel = scoreObject.GetComponent<TextMeshProUGUI>();
        scoreLabel.font = font;
        scoreLabel.fontSize = 100f;
        scoreLabel.fontStyle = FontStyles.Bold;
        scoreLabel.alignment = TextAlignmentOptions.Center;
        scoreLabel.color = Color.white;
        scoreLabel.outlineColor = new Color32(15, 35, 50, 255);
        scoreLabel.outlineWidth = 0.25f;
        scoreLabel.raycastTarget = false;
        scoreLabel.richText = false;
        scoreLabel.rectTransform.anchorMin = new Vector2(0.5f, 1f);
        scoreLabel.rectTransform.anchorMax = new Vector2(0.5f, 1f);
        scoreLabel.rectTransform.pivot = new Vector2(0.5f, 1f);
        scoreLabel.rectTransform.anchoredPosition = new Vector2(0f, -32f);
        scoreLabel.rectTransform.sizeDelta = new Vector2(900f, 132f);
        scoreLabel.text = "0";
        scoreObject.SetActive(false);
        CreateMatchHud(font);
    }

    private static string BirdName(OnlineBirdController bird)
    {
        return bird.TryGetComponent<OnlineBirdPresentation>(out var presentation)
            ? presentation.DisplayName : $"PLAYER {bird.OwnerClientId + 1}";
    }

    private static int CompareScore(OnlineBirdController a, OnlineBirdController b)
    {
        int difference = b.Score.CompareTo(a.Score);
        return difference != 0 ? difference : a.OwnerClientId.CompareTo(b.OwnerClientId);
    }

    private void CheckForFinalResults()
    {
        if (finalPublished || ServerRoundStartsAt <= 0d ||
            manager.ServerTime.Time < ServerRoundStartsAt) return;

        serverBirds.Clear();
        foreach (var client in manager.ConnectedClients.Values)
        {
            var obj = client.PlayerObject;
            // A disconnected player forfeits; only the active roster is ranked.
            // Do not complete while a connected player's object is unavailable.
            if (obj == null || !obj.IsSpawned || obj.gameObject.scene != gameObject.scene ||
                !obj.TryGetComponent<OnlineBirdController>(out var bird))
                return;
            if (bird.IsConfirmedAlive) return;
            serverBirds.Add(bird);
        }
        if (serverBirds.Count == 0 || serverBirds.Count > Capacity) return;

        serverBirds.Sort(CompareScore);
        int best = serverBirds[0].Score;
        int winners = 0;
        while (winners < serverBirds.Count && serverBirds[winners].Score == best)
            winners++;

        string heading = winners == 1
            ? $"WINNER: {BirdName(serverBirds[0])}  |  {best}"
            : $"DRAW: {winners} PLAYERS  |  {best} POINTS";

        // One immutable snapshot per player. This avoids inferring a winner
        // from potentially differently timed NetworkVariable updates on clients.
        foreach (var recipient in serverBirds)
        {
            var snapshot = new StringBuilder(720);
            snapshot.Append(heading).Append('\n');
            int rank = 1;
            for (int i = 0; i < serverBirds.Count; i++)
            {
                var competitor = serverBirds[i];
                if (i > 0 && competitor.Score != serverBirds[i - 1].Score) rank = i + 1;
                snapshot.Append(rank).Append(". ").Append(BirdName(competitor));
                if (competitor.OwnerClientId == recipient.OwnerClientId) snapshot.Append(" (YOU)");
                snapshot.Append("   |   ").Append(competitor.Score);
                if (i < serverBirds.Count - 1) snapshot.Append('\n');
            }
            recipient.PublishFinalResult(snapshot.ToString());
        }

        finalPublished = true;
        Debug.Log($"ONLINE MATCH FINISHED | WINNERS: {winners} | SCORE: {best} | {heading}");
    }

    private void UpdateMatchHud(OnlineBirdController local)
    {
        if (leaderboardPanel == null || resultShown || !local.HasStarted) return;

        if (local.HasFinalResult)
        {
            if (finalRevealAt < 0d)
                finalRevealAt = Time.unscaledTimeAsDouble + OnlineBirdController.HitAnimationDuration + 0.1d;
            if (Time.unscaledTimeAsDouble >= finalRevealAt)
            {
                ShowResult(local.FinalResultText);
                return;
            }
        }

        if (!leaderboardPanel.activeSelf) leaderboardPanel.SetActive(true);
        bool spectating = !local.IsAlive && !local.IsHitAnimationVisible && !local.HasFinalResult;
        if (spectatorLabel.gameObject.activeSelf != spectating)
            spectatorLabel.gameObject.SetActive(spectating);

        if (Time.unscaledTimeAsDouble < nextRankRefresh) return;
        nextRankRefresh = Time.unscaledTimeAsDouble + 0.12d;
        visibleBirds.Clear();

        foreach (var obj in manager.SpawnManager.SpawnedObjectsList)
        {
            if (obj != null && obj.IsSpawned && obj.gameObject.scene == gameObject.scene &&
                obj.TryGetComponent<OnlineBirdController>(out var bird))
                visibleBirds.Add(bird);
        }
        visibleBirds.Sort(CompareScore);

        int aliveCount = 0;
        foreach (var bird in visibleBirds)
            if (bird.IsAlive) aliveCount++;
        leaderboardTitle.text = $"{SkyDashLanguage.Text("LEADERBOARD")}   {aliveCount}/{visibleBirds.Count} {SkyDashLanguage.Text("ALIVE")}";
        ((RectTransform)leaderboardPanel.transform).sizeDelta =
            new Vector2(550f, 72f + Mathf.Clamp(visibleBirds.Count, 1, Capacity) * 40f);

        int rank = 1;
        for (int i = 0; i < Capacity; i++)
        {
            bool active = i < visibleBirds.Count;
            rankNames[i].gameObject.SetActive(active);
            rankScores[i].gameObject.SetActive(active);
            if (!active) continue;

            var bird = visibleBirds[i];
            if (i > 0 && bird.Score != visibleBirds[i - 1].Score) rank = i + 1;
            bool you = bird.OwnerClientId == local.OwnerClientId;
            rankNames[i].text = $"{rank}. {BirdName(bird)}{(you ? " (" + SkyDashLanguage.Text("YOU") + ")" : "")}";
            rankScores[i].text = bird.IsAlive ? bird.Score.ToString() : $"{bird.Score} {SkyDashLanguage.Text("OUT")}";
            Color color = !bird.IsAlive ? new Color32(160, 178, 183, 255) :
                you ? new Color32(255, 239, 132, 255) : Color.white;
            rankNames[i].color = color;
            rankScores[i].color = color;
        }
    }

    private void ShowResult(string snapshot)
    {
        if (resultShown || string.IsNullOrEmpty(snapshot)) return;
        int separator = snapshot.IndexOf('\n');
        resultHeading.text = SkyDashLanguage.ResultHeading(separator >= 0 ? snapshot.Substring(0, separator) : snapshot);
        resultBody.text = SkyDashLanguage.ResultBody(separator >= 0 ? snapshot.Substring(separator + 1) : string.Empty);
        resultShown = true;
        leaderboardPanel.SetActive(false);
        spectatorLabel.gameObject.SetActive(false);
        scoreLabel.gameObject.SetActive(false);
        countdownLabel.gameObject.SetActive(false);
        countdownFinished = true;
        resultPanel.SetActive(true);
        EnsureResultEventSystem();
    }

    private void CreateMatchHud(TMP_FontAsset font)
    {
        // Live HUD is non-interactive; the finished result has local navigation.
        leaderboardPanel = CreatePanel(countdownCanvas.transform, "OnlineLeaderboard",
            new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -24f),
            new Vector2(550f, 405f), new Color32(22, 52, 65, 204));

        leaderboardTitle = CreateHudLabel(leaderboardPanel.transform, font, "LeaderboardTitle",
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -12f),
            new Vector2(514f, 46f), 32f, TextAlignmentOptions.Left);
        rankNames = new TextMeshProUGUI[Capacity];
        rankScores = new TextMeshProUGUI[Capacity];
        for (int i = 0; i < Capacity; i++)
        {
            float y = -62f - i * 40f;
            rankNames[i] = CreateHudLabel(leaderboardPanel.transform, font, $"RankName{i}",
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, y),
                new Vector2(370f, 38f), 31f, TextAlignmentOptions.Left);
            rankScores[i] = CreateHudLabel(leaderboardPanel.transform, font, $"RankScore{i}",
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-18f, y),
                new Vector2(140f, 38f), 31f, TextAlignmentOptions.Right);
        }

        spectatorLabel = CreateHudLabel(countdownCanvas.transform, font, "SpectatingText",
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 92f),
            new Vector2(1100f, 90f), 48f, TextAlignmentOptions.Center);
        spectatorLabel.text = SkyDashLanguage.Text("ELIMINATED - SPECTATING");

        resultPanel = CreatePanel(countdownCanvas.transform, "OnlineMatchResult",
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
            new Vector2(1040f, 745f), new Color32(22, 52, 65, 238));
        resultTitle = CreateHudLabel(resultPanel.transform, font, "ResultTitle",
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -26f),
            new Vector2(960f, 106f), 82f, TextAlignmentOptions.Center);
        resultTitle.text = SkyDashLanguage.Text("MATCH OVER");
        resultHeading = CreateHudLabel(resultPanel.transform, font, "WinnerTitle",
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -142f),
            new Vector2(960f, 76f), 54f, TextAlignmentOptions.Center);
        resultHeading.color = new Color32(255, 235, 128, 255);
        resultBody = CreateHudLabel(resultPanel.transform, font, "FinalStandings",
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -236f),
            new Vector2(950f, 350f), 44f, TextAlignmentOptions.Top);
        // Final standings deliberately allow explicit line breaks.
        resultBody.textWrappingMode = TextWrappingModes.Normal;

        exitStatus = CreateHudLabel(resultPanel.transform, font, "ExitStatus",
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 116f),
            new Vector2(960f, 36f), 30f, TextAlignmentOptions.Center);
        exitStatus.text = SkyDashLanguage.Text(beganAsHost ? "HOST CLOSES THE ROOM FOR EVERYONE" : "RETURN TO MULTIPLAYER MENU");

        var exitObject = CreatePanel(resultPanel.transform, "ExitMatchButton",
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 18f),
            new Vector2(520f, 88f), new Color32(19, 165, 91, 255));
        var exitImage = exitObject.GetComponent<Image>();
        exitImage.raycastTarget = true;
        exitButton = exitObject.AddComponent<Button>();
        exitButton.targetGraphic = exitImage;
        var colors = exitButton.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color32(220, 255, 235, 255);
        colors.pressedColor = new Color32(160, 210, 180, 255);
        colors.disabledColor = new Color32(160, 160, 160, 180);
        exitButton.colors = colors;
        if (!OnlineSessionManager.ApplyMatchButtonStyle(exitImage, exitButton))
            Debug.LogWarning("ONLINE RESULT | Lobby button sprite unavailable; using fallback.");
        exitButtonText = CreateHudLabel(exitObject.transform, font, "ExitLabel",
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
            new Vector2(490f, 76f), 52f, TextAlignmentOptions.Center);
        exitButtonText.text = SkyDashLanguage.Text(beganAsHost ? "CLOSE ROOM" : "LEAVE ROOM");
        exitButton.onClick.AddListener(ExitMatch);
        SkyDashMenuAudio.BindButton(exitButton);

        leaderboardPanel.SetActive(false);
        spectatorLabel.gameObject.SetActive(false);
        resultPanel.SetActive(false);
    }

    private void EnsureResultEventSystem()
    {
        if (EventSystem.current != null && EventSystem.current.isActiveAndEnabled)
            return;

        // Offline Canvas is disabled in OnlineGame. Add a scene-local EventSystem
        // only when no active one exists; it is destroyed with this match scene.
        var eventRoot = new GameObject("OnlineResultEventSystem", typeof(EventSystem));
        SceneManager.MoveGameObjectToScene(eventRoot, gameObject.scene);
#if ENABLE_INPUT_SYSTEM
        eventRoot.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
        eventRoot.AddComponent<StandaloneInputModule>();
#endif
    }

    private void OnMatchSessionRemoved()
    {
        sessionRemoved = true;
        if (!exitInProgress) pendingAutoExit = true;
    }

    private void OnMatchDisconnected(ulong clientId)
    {
        // A remote client leaving is not a reason to close a host's result screen.
        if (beganAsHost || clientId != localClientId || exitInProgress) return;
        pendingAutoExit = true;
    }

    private void SetExitControls(string status, bool canRetry)
    {
        if (exitStatus != null) exitStatus.text = SkyDashLanguage.Text(status);
        if (exitButton != null) exitButton.interactable = canRetry;
        if (exitButtonText != null)
            exitButtonText.text = SkyDashLanguage.Text(canRetry ? "RETRY EXIT" : "LEAVING...");
    }

    private void ShowExitFailure(string status)
    {
        exitInProgress = false;
        if (resultPanel == null && countdownCanvas == null)
            CreateCountdownCanvas();

        if (resultPanel != null)
        {
            if (!resultShown)
            {
                resultShown = true;
                countdownFinished = true;
                resultTitle.text = SkyDashLanguage.Text("CONNECTION LOST");
                resultHeading.text = SkyDashLanguage.Text("RETURN TO MENU");
                resultBody.text = string.Empty;
                leaderboardPanel.SetActive(false);
                spectatorLabel.gameObject.SetActive(false);
                scoreLabel.gameObject.SetActive(false);
                countdownLabel.gameObject.SetActive(false);
            }
            resultPanel.SetActive(true);
            EnsureResultEventSystem();
        }
        SetExitControls(status, true);
    }

    private async void ExitMatch()
    {
        if (exitInProgress) return;
        exitInProgress = true;
        pendingAutoExit = false;

        if (!Application.CanStreamedLevelBeLoaded(LobbyScene))
        {
            ShowExitFailure("ONLINE LOBBY SCENE NOT AVAILABLE");
            return;
        }

        SetExitControls("CLOSING CONNECTION...", false);
        try
        {
            if (matchSession != null && !sessionRemoved)
            {
                // The original host closes the private room rather than migrating
                // a finished match to a new host. Clients leave only themselves.
                if (beganAsHost && matchSession.IsHost)
                    await matchSession.AsHost().DeleteAsync();
                else
                    await matchSession.LeaveAsync();
            }
            sessionRemoved = true;
        }
        catch (SessionException ex) when (sessionRemoved ||
            ex.Error == SessionError.SessionDeleted ||
            ex.Error == SessionError.SessionNotFound ||
            ex.Error == SessionError.NotInLobby ||
            (!beganAsHost && ex.Error == SessionError.InvalidOperation))
        {
            // Host closure and local leave can race; an already absent session is OK.
            sessionRemoved = true;
            Debug.Log($"ONLINE EXIT | Session already absent: {ex.Error}");
        }
        catch (Exception ex)
        {
            Debug.LogException(ex, this);
            if (this == null) return;
            if (!sessionRemoved)
            {
                ShowExitFailure("EXIT FAILED - RETRY");
                return;
            }
        }

        if (this == null) return;
        OnlineSessionManager.ClearMatchContext(matchSession);
        StartCoroutine(ShutdownAndReturnToMenu());
    }

    private IEnumerator ShutdownAndReturnToMenu()
    {
        // Session leave/delete may already have shut down NGO. If not, finish
        // shutdown explicitly before recreating the lobby's NetworkManager.
        if (manager != null && manager.IsListening && !manager.ShutdownInProgress)
            manager.Shutdown();

        double deadline = Time.realtimeSinceStartupAsDouble + 10d;
        while (manager != null && (manager.IsListening || manager.ShutdownInProgress))
        {
            if (Time.realtimeSinceStartupAsDouble >= deadline)
            {
                ShowExitFailure("NETWORK SHUTDOWN TIMEOUT - RETRY");
                yield break;
            }
            yield return null;
        }

        // The NetworkManager from OnlineLobby persisted into OnlineGame.
        // Destroy that stopped instance, then wait a frame before loading a fresh one.
        if (manager != null)
        {
            manager.OnClientDisconnectCallback -= OnMatchDisconnected;
            Destroy(manager.gameObject);
            yield return null;
        }

        Debug.Log("ONLINE EXIT COMPLETE | RETURN TO ONLINE LOBBY MENU");
        SceneManager.LoadScene(LobbyScene, LoadSceneMode.Single);
    }

    private static GameObject CreatePanel(Transform parent, string name,
        Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size, Color color)
    {
        var obj = new GameObject(name, typeof(RectTransform), typeof(Image));
        obj.transform.SetParent(parent, false);
        var image = obj.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        var rt = (RectTransform)obj.transform;
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = position;
        rt.sizeDelta = size;
        return obj;
    }

    private static TextMeshProUGUI CreateHudLabel(Transform parent, TMP_FontAsset font, string name,
        Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size, float fontSize,
        TextAlignmentOptions alignment)
    {
        var obj = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        obj.transform.SetParent(parent, false);
        var label = obj.GetComponent<TextMeshProUGUI>();
        label.font = font;
        label.fontSize = fontSize;
        label.fontStyle = FontStyles.Bold;
        label.alignment = alignment;
        label.color = Color.white;
        label.outlineColor = new Color32(15, 35, 50, 255);
        label.outlineWidth = 0.16f;
        label.raycastTarget = false;
        label.richText = false;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.enableAutoSizing = true;
        label.fontSizeMin = fontSize * 0.65f;
        label.fontSizeMax = fontSize;
        SkyDashLanguage.AttachFallback(label);
        var rt = label.rectTransform;
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = position;
        rt.sizeDelta = size;
        return label;
    }

    private void SetCountdownText(string value)
    {
        string localized = SkyDashLanguage.Text(value);
        if (countdownLabel.text != localized)
        {
            countdownLabel.text = localized;
            if (value == "3" || value == "2" || value == "1" || value == "GO!")
                OnlineGameplayAudio.PlayCountdown();
        }
    }

    private void OnSceneEvent(SceneEvent sceneEvent)
    {
        if (spawnRequested ||
            sceneEvent.SceneEventType != SceneEventType.LoadEventCompleted ||
            sceneEvent.SceneName != GameScene ||
            gameObject.scene.name != GameScene)
            return;

        spawnRequested = true;
        networkScenes.OnSceneEvent -= OnSceneEvent;

        if (sceneEvent.ClientsThatCompleted == null ||
            (sceneEvent.ClientsThatTimedOut?.Count ?? 0) != 0)
        {
            Debug.LogError("ONLINE SPAWN CANCELLED | Scene load did not complete for every player.", this);
            return;
        }

        // Copy the roster; the event's lists may be reused by Netcode.
        var clients = new List<ulong>(sceneEvent.ClientsThatCompleted);
        StartCoroutine(SpawnPlayersNextFrame(clients));
    }

    private IEnumerator SpawnPlayersNextFrame(List<ulong> clients)
    {
        // Do not spawn during the scene event's internal processing.
        yield return null;

        if (manager == null || !manager.IsListening || !manager.IsServer)
            yield break;

        if (playerPrefab == null || !playerPrefab.gameObject.activeSelf ||
            playerPrefab.gameObject.scene.IsValid() ||
            !playerPrefab.TryGetComponent<OnlineBirdController>(out _))
        {
            Debug.LogError("ONLINE SPAWN FAILED | Assign an active network prefab asset with OnlineBirdController.", this);
            yield break;
        }

        clients.Sort();
        var completed = new HashSet<ulong>(clients);
        if (clients.Count < 2 || clients.Count > Capacity ||
            completed.Count != clients.Count ||
            manager.ConnectedClientsIds.Count != clients.Count)
        {
            Debug.LogError("ONLINE SPAWN CANCELLED | Invalid or changed player roster.", this);
            yield break;
        }

        foreach (ulong clientId in manager.ConnectedClientsIds)
        {
            if (!completed.Contains(clientId) ||
                !manager.ConnectedClients.TryGetValue(clientId, out var client) ||
                client.PlayerObject != null)
            {
                Debug.LogError($"ONLINE SPAWN CANCELLED | Client {clientId} not ready or already has a PlayerObject.", this);
                yield break;
            }
        }

        var created = new List<NetworkObject>(clients.Count);

        try
        {
            for (int index = 0; index < clients.Count; index++)
            {
                ulong clientId = clients[index];

                // Same position and initial conditions for every competitor.
                // Ghost rendering and collision exclusion distinguish the birds.
                Vector3 position = transform.position;

                NetworkObject player = Instantiate(
                    playerPrefab, position, playerPrefab.transform.rotation);
                created.Add(player);

                if (player.gameObject.scene != gameObject.scene)
                    SceneManager.MoveGameObjectToScene(player.gameObject, gameObject.scene);

                // Scene transition/replays must not leave old birds behind.
                player.SpawnAsPlayerObject(clientId, destroyWithScene: true);

                if (!player.IsSpawned || player.OwnerClientId != clientId || !player.IsPlayerObject)
                    throw new InvalidOperationException($"Player spawn failed for client {clientId}.");

                Debug.Log($"ONLINE PLAYER SPAWNED | CLIENT: {clientId} | OBJECT: {player.NetworkObjectId}");
            }

            if (manager.ConnectedClientsIds.Count != clients.Count)
                throw new InvalidOperationException("Player roster changed while spawning.");

            // Give replication a short head start, then run the three-second countdown.
            double startsAt = manager.ServerTime.Time + ScheduleLeadSeconds + CountdownSeconds;
            foreach (NetworkObject player in created)
            {
                if (player == null || !player.IsSpawned ||
                    !player.TryGetComponent<OnlineBirdController>(out var bird))
                    throw new InvalidOperationException("A player is unavailable for the countdown.");

                bird.ScheduleRoundStart(startsAt);
            }

            ServerRoundStartsAt = startsAt;
            Debug.Log($"ONLINE PLAYERS SPAWNED | {created.Count}/{clients.Count}");
            Debug.Log($"ONLINE COUNTDOWN SCHEDULED | PLAYERS: {created.Count} | START: {startsAt:F3}");
        }
        catch (Exception ex)
        {
            // Avoid leaving the match with only a subset of its birds.
            foreach (NetworkObject player in created)
            {
                if (player == null) continue;
                if (player.IsSpawned) player.Despawn(true);
                else Destroy(player.gameObject);
            }
            Debug.LogError("ONLINE SPAWN FAILED | Spawned birds rolled back.", this);
            Debug.LogException(ex, this);
        }
    }
}
