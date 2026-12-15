using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.UI;
using Unity.Netcode;
using UnityEngine.SceneManagement;

public sealed class OnlineSessionManager : MonoBehaviour
{
    private const int RoomCapacity = 8;
    private const string OnlineGameScene = "OnlineGame";
    private static int expectedMatchPlayers;
    // Keep the username for this running game, independently of any room.
    private static string rememberedPlayerName = string.Empty;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRememberedPlayerName()
    {
        rememberedPlayerName = string.Empty;
    }
    public static ISession CurrentMatchSession { get; private set; }

    // The lobby scene unloads before the online result HUD is created.
    // Retain its actual button asset/style (not a duplicate screenshot or texture).
    private static Sprite matchButtonSprite;
    private static Image.Type matchButtonImageType;
    private static Color matchButtonColor;
    private static bool matchButtonPreserveAspect;
    private static ColorBlock matchButtonColors;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetMatchContext()
    {
        CurrentMatchSession = null;
        expectedMatchPlayers = 0;
        matchButtonSprite = null;
    }
    // Only clear the session that just finished leaving; never clear a newer room.
    public static void ClearMatchContext(ISession expectedSession)
    {
        if (ReferenceEquals(CurrentMatchSession, expectedSession))
            ResetMatchContext();
    }

    private const int NameLimit = 16;
    private const string NameKey = "displayName";
    private const string ReadyKey = "ready";
    private const double LobbyRefreshIntervalSeconds = 1.25;
    private const int LobbyRefreshMaxAttempts = 3;

    // Keep existing serialized field names so Inspector references survive the update.
    [SerializeField] private TMP_InputField joinCodeInput;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private Button createRoomButton;
    [SerializeField] private Button joinRoomButton;
    [SerializeField] private GameObject menuPanel;
    [SerializeField] private GameObject roomPanel;
    [SerializeField] private TMP_Text roomCodeText;
    [SerializeField] private Button leaveRoomButton;
    [SerializeField] private Button backButton;
    [SerializeField] private TMP_Text playersText;

    [SerializeField] private TMP_InputField playerNameInput;
    [SerializeField] private Button readyButton;
    [SerializeField] private Button startGameButton;

    private ISession activeSession;
    private ISession observedSession;
    private TMP_Text readyButtonText;
    private TMP_Text startButtonText;
    private bool busy;
    private bool readyUpdating;
    private bool readyFailed;
    private bool relayStarting;
    private bool relayStartFailed;
    private double nextLobbyRefreshAt;

    public bool IsReady { get; private set; }

    private void CacheMatchButtonStyle()
    {
        Button source = leaveRoomButton != null ? leaveRoomButton : createRoomButton;
        if (source == null) return;
        Image image = source.targetGraphic as Image;
        if (image == null) image = source.GetComponent<Image>();
        if (image == null || image.sprite == null) return;

        matchButtonSprite = image.sprite;
        matchButtonImageType = image.type;
        matchButtonColor = image.color;
        matchButtonPreserveAspect = image.preserveAspect;
        matchButtonColors = source.colors;
    }

    public static bool ApplyMatchButtonStyle(Image image, Button button)
    {
        if (matchButtonSprite == null || image == null || button == null) return false;
        image.sprite = matchButtonSprite;
        image.type = matchButtonImageType;
        image.color = matchButtonColor;
        image.preserveAspect = matchButtonPreserveAspect;
        button.colors = matchButtonColors;
        Debug.Log($"ONLINE RESULT BUTTON SKIN | {matchButtonSprite.name}");
        return true;
    }

    private async void Start()
    {
        CacheMatchButtonStyle();
        if (backButton == null && menuPanel != null)
        {
            Transform backTransform = menuPanel.transform.Find("BackButton");
            if (backTransform != null) backButton = backTransform.GetComponent<Button>();
        }
        if (backButton != null)
            backButton.onClick.AddListener(BackToMainMenu);
        else
            Debug.LogWarning("SkyDash: assign the menu BACK button to OnlineSessionManager.");

        if (joinCodeInput != null)
        {
            if (joinCodeInput.placeholder is TMP_Text codePlaceholder)
                codePlaceholder.text = SkyDashLanguage.Text("ENTER CODE:");
            joinCodeInput.lineType = TMP_InputField.LineType.SingleLine;
            joinCodeInput.characterLimit = 6;
            joinCodeInput.onValidateInput = (text, index, value) =>
            {
                char c = char.ToUpperInvariant(value);
                return ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) ? c : '\0';
            };
            joinCodeInput.onValueChanged.AddListener(OnInputChanged);
            joinCodeInput.onSubmit.AddListener(OnCodeSubmitted);
        }

        if (playerNameInput != null)
        {
            if (playerNameInput.placeholder is TMP_Text namePlaceholder)
                namePlaceholder.text = SkyDashLanguage.Text("ENTER USERNAME:");
            playerNameInput.contentType = TMP_InputField.ContentType.Standard;
            playerNameInput.lineType = TMP_InputField.LineType.SingleLine;
            playerNameInput.characterLimit = NameLimit;
            playerNameInput.onValidateInput =
                (text, index, value) => IsNameCharacter(value) ? value : '\0';
            playerNameInput.SetTextWithoutNotify(rememberedPlayerName);
            playerNameInput.onValueChanged.AddListener(OnPlayerNameChanged);
        }
        else
        {
            Debug.LogError("SkyDash: Player Name Input is not assigned.");
        }

        if (readyButton != null)
        {
            readyButtonText = readyButton.GetComponentInChildren<TMP_Text>(true);
            readyButton.onClick.AddListener(ToggleReady);
        }

        if (startGameButton != null)
        {
            startButtonText = startGameButton.GetComponentInChildren<TMP_Text>(true);
            startGameButton.onClick.AddListener(StartGame);
        }

        if (playersText != null)
            playersText.richText = false;

        busy = true;
        SetStatus("CONNECTING...");
        RefreshControls();

        try
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
                await UnityServices.InitializeAsync();

            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();

            IsReady = true;
            SetStatus("READY TO CONNECT");
            Debug.Log("SkyDash Online: Authentication successful!");
        }
        catch (Exception ex)
        {
            SetStatus("CONNECTION FAILED");
            Debug.LogException(ex);
        }
        finally
        {
            busy = false;
            if (this != null) RefreshControls();
        }
    }

    public void BackToMainMenu()
    {
        // Never leave an active room or a pending auth/create/join operation here.
        // The existing LEAVE ROOM path remains responsible for session teardown.
        if (busy || activeSession != null || CurrentMatchSession != null) return;
        if (!Application.CanStreamedLevelBeLoaded("MainMenu"))
        {
            SetStatus("MAIN MENU SCENE NOT AVAILABLE");
            return;
        }

        var manager = NetworkManager.Singleton;
        if (manager != null && (manager.IsListening || manager.ShutdownInProgress))
        {
            SetStatus("NETWORK STILL ACTIVE - RETRY");
            return;
        }

        busy = true;
        SetStatus("RETURNING TO MAIN MENU...");
        RefreshControls();
        StartCoroutine(ReturnToMainMenuRoutine(manager));
    }

    private IEnumerator ReturnToMainMenuRoutine(NetworkManager manager)
    {
        // NetworkManager may persist between scenes. Remove only the idle
        // instance so re-entering OnlineLobby starts with its own manager.
        if (manager != null)
        {
            Destroy(manager.gameObject);
            yield return null;
        }

        // Do not reset rememberedPlayerName or sign out of Unity Services.
        Debug.Log("ONLINE MENU BACK | RETURN TO MAIN MENU");
        SceneManager.LoadScene("MainMenu", LoadSceneMode.Single);
    }

    public async void CreateRoom()
    {
        if (!IsReady || busy || activeSession != null) return;
        if (!HasValidPlayerName())
        {
            SetStatus("ENTER USERNAME (2-16)");
            return;
        }

        busy = true;
        SetStatus("CREATING ROOM...");
        RefreshControls();
        var watch = System.Diagnostics.Stopwatch.StartNew();

        try
        {
            // Deliberately defer Relay until the future game-start flow.
            var options = new SessionOptions
            {
                MaxPlayers = RoomCapacity,
                IsPrivate = true,
                Name = "SkyDash Room",
                PlayerProperties = CreatePlayerProperties()
            };

            activeSession = await MultiplayerService.Instance.CreateSessionAsync(options);
            readyFailed = false;
            relayStartFailed = false;
            CurrentMatchSession = activeSession;
            SetStatus("ROOM CODE: " + activeSession.Code);
            Debug.Log($"ROOM CREATED | CODE: {activeSession.Code} | {watch.Elapsed.TotalSeconds:F1}s");
        }
        catch (Exception ex)
        {
            SetStatus("CREATE FAILED - RETRY");
            Debug.LogException(ex);
        }
        finally
        {
            busy = false;
            if (this != null) RefreshControls();
        }
    }

    public async void JoinRoom()
    {
        if (!IsReady || busy || activeSession != null || joinCodeInput == null) return;
        if (!HasValidPlayerName())
        {
            SetStatus("ENTER USERNAME (2-16)");
            return;
        }

        string code = joinCodeInput.text.Trim().ToUpperInvariant();
        if (!IsValidRoomCode(code)) return;

        busy = true;
        SetStatus("JOINING ROOM...");
        RefreshControls();

        try
        {
            var options = new JoinSessionOptions
            {
                PlayerProperties = CreatePlayerProperties()
            };

            activeSession = await MultiplayerService.Instance.JoinSessionByCodeAsync(code, options);
            readyFailed = false;
            relayStartFailed = false;
            CurrentMatchSession = activeSession;
            SetStatus("ROOM CODE: " + activeSession.Code);
            Debug.Log($"ROOM JOINED | CODE: {activeSession.Code}");
        }
        catch (Exception ex)
        {
            SetStatus("JOIN FAILED - CHECK CODE");
            Debug.LogException(ex);
        }
        finally
        {
            busy = false;
            if (this != null) RefreshControls();
        }
    }

    public async void LeaveRoom()
    {
        if (busy || activeSession == null) return;
        var session = activeSession;
        busy = true;
        SetStatus("LEAVING ROOM...");
        RefreshControls();

        try
        {
            await session.LeaveAsync();
            if (ReferenceEquals(activeSession, session)) activeSession = null;
            if (ReferenceEquals(CurrentMatchSession, session)) CurrentMatchSession = null;
            readyFailed = false;
            SetStatus("READY TO CONNECT");
        }
        catch (Exception ex)
        {
            SetStatus("LEAVE FAILED");
            Debug.LogException(ex);
        }
        finally
        {
            busy = false;
            if (this != null) RefreshControls();
        }
    }

    public async void ToggleReady()
    {
        if (busy || activeSession == null || activeSession.CurrentPlayer == null ||
            activeSession.IsLocked || NetworkIsStartingOrStarted(activeSession)) return;
        var session = activeSession;
        bool previous = ReadReady(session.CurrentPlayer);
        bool next = !previous;

        busy = true;
        readyUpdating = true;
        readyFailed = false;
        RefreshControls();

        try
        {
            session.CurrentPlayer.SetProperty(ReadyKey, CreateReadyProperty(next));
            await session.SaveCurrentPlayerDataAsync();
            Debug.Log($"READY CHANGED | {next}");
        }
        catch (Exception ex)
        {
            readyFailed = true;
            Debug.LogException(ex);
            // Restore the previous local value and refresh the server's authoritative state.
            if (ReferenceEquals(activeSession, session))
            {
                try
                {
                    session.CurrentPlayer.SetProperty(ReadyKey, CreateReadyProperty(previous));
                    await RefreshSessionWithRateLimitAsync(session);
                }
                catch (Exception refreshError)
                {
                    Debug.LogException(refreshError);
                }
            }
        }
        finally
        {
            readyUpdating = false;
            busy = false;
            if (this != null) RefreshControls();
        }
    }

    private static bool NetworkIsStartingOrStarted(ISession session)
    {
        if (session == null) return false;
        var state = session.Network.State;
        return state == NetworkState.Starting || state == NetworkState.Started;
    }

    private static bool AllPlayersReady(ISession session)
    {
        if (session == null || session.PlayerCount < 2 ||
            session.PlayerCount > RoomCapacity || session.Players.Count != session.PlayerCount)
            return false;

        foreach (var player in session.Players)
        {
            IReadOnlyPlayer current = player.Id == AuthenticationService.Instance.PlayerId
                ? session.CurrentPlayer : player;
            if (!ReadReady(current)) return false;
        }

        return true;
    }

    private bool CanStartGame()
    {
        return !busy && activeSession != null && activeSession.IsHost &&
            !activeSession.IsLocked && !NetworkIsStartingOrStarted(activeSession) &&
            AllPlayersReady(activeSession);
    }

    // Stage 6.3.2: host starts Relay, waits for every client and loads OnlineGame.
    // The offline Game scene is never loaded by this flow.
    public async void StartGame()
    {
        if (!CanStartGame()) return;

        var session = activeSession;
        bool lockAttempted = false;
        bool startSucceeded = false;
        busy = true;
        relayStarting = true;
        relayStartFailed = false;
        RefreshControls();

        try
        {
            await RefreshSessionWithRateLimitAsync(session);
            if (!ReferenceEquals(activeSession, session) || !session.IsHost ||
                session.IsLocked || !AllPlayersReady(session))
            {
                Debug.LogWarning("START CANCELLED | Player readiness or session changed.");
                return;
            }

            var host = session.AsHost();
            lockAttempted = true;
            host.IsLocked = true;
            await host.SavePropertiesAsync();

            // Re-check after locking so a newly joined or unready player can cancel start.
            await RefreshSessionWithRateLimitAsync(session);
            if (!ReferenceEquals(activeSession, session) || !session.IsHost ||
                !session.IsLocked || !AllPlayersReady(session))
                throw new InvalidOperationException("Players or room lock changed while starting the match.");

            var manager = NetworkManager.Singleton;
            if (manager == null || manager.IsListening || !manager.NetworkConfig.EnableSceneManagement)
                throw new InvalidOperationException("Netcode NetworkManager is unavailable or not configured for scene management.");

            if (!Application.CanStreamedLevelBeLoaded(OnlineGameScene))
                throw new InvalidOperationException("OnlineGame is not enabled in the Build Profiles scene list.");

            // Capture the exact lobby roster after locking the room.
            var expectedPlayerIds = new HashSet<string>();
            foreach (var player in session.Players) expectedPlayerIds.Add(player.Id);
            int expectedCount = expectedPlayerIds.Count;

            // OnClientConnectedCallback is raised when NGO's initial scene sync completes.
            // Subscribe before starting Relay so fast clients cannot be missed.
            var synchronizedClients = new HashSet<ulong>();
            void OnConnected(ulong clientId)
            {
                synchronizedClients.Add(clientId);
                Debug.Log($"NGO CLIENT SYNCHRONIZED | ID: {clientId}");
            }
            void OnDisconnected(ulong clientId)
            {
                synchronizedClients.Remove(clientId);
                Debug.LogWarning($"NGO CLIENT DISCONNECTED | ID: {clientId}");
            }

            manager.OnClientConnectedCallback += OnConnected;
            manager.OnClientDisconnectCallback += OnDisconnected;
            try
            {
                Debug.Log("RELAY START REQUESTED");
                await host.Network.StartRelayNetworkAsync(
                    new RelayNetworkOptions(RelayProtocol.Default, null, true));
                Debug.Log("RELAY START REQUEST COMPLETED");

                await WaitForSynchronizedClientsAsync(manager, session, expectedPlayerIds, synchronizedClients);
                expectedMatchPlayers = expectedCount;
                Debug.Log($"ALL NGO CLIENTS CONNECTED | {expectedCount}/{expectedCount}");

                var networkScenes = manager.SceneManager;
                if (networkScenes == null)
                    throw new InvalidOperationException("Netcode scene manager did not initialize.");

                // Static handler survives destruction of OnlineSessionManager when the lobby unloads.
                networkScenes.OnSceneEvent -= OnOnlineSceneEvent;
                networkScenes.OnSceneEvent += OnOnlineSceneEvent;
                try
                {
                    var loadStatus = networkScenes.LoadScene(OnlineGameScene, LoadSceneMode.Single);
                    if (loadStatus != SceneEventProgressStatus.Started)
                        throw new InvalidOperationException($"OnlineGame load failed to start: {loadStatus}");

                    startSucceeded = true;
                    Debug.Log($"ONLINE GAME LOAD REQUESTED | {loadStatus}");
                }
                catch
                {
                    networkScenes.OnSceneEvent -= OnOnlineSceneEvent;
                    throw;
                }
            }
            finally
            {
                if (manager != null)
                {
                    manager.OnClientConnectedCallback -= OnConnected;
                    manager.OnClientDisconnectCallback -= OnDisconnected;
                }
            }
        }
        catch (Exception ex)
        {
            relayStartFailed = true;
            Debug.LogException(ex);
        }
        finally
        {
            // On a failed attempt, stop a partially started network and reopen the room.
            if (lockAttempted && !startSucceeded &&
                ReferenceEquals(activeSession, session) && session.IsHost)
            {
                try
                {
                    var host = session.AsHost();
                    if (NetworkIsStartingOrStarted(session))
                        await host.Network.StopNetworkAsync();
                    host.IsLocked = false;
                    await host.SavePropertiesAsync();
                    Debug.Log("ROOM UNLOCKED AFTER CANCELLED START");
                }
                catch (Exception recoveryError)
                {
                    Debug.LogException(recoveryError);
                }
            }

            relayStarting = false;
            busy = false;
            if (this != null) RefreshControls();
        }
    }

    // MPS allows one Get Session request per second per authenticated player.
    // Keep both readiness checks, but space out every explicit refresh.
    private async Task RefreshSessionWithRateLimitAsync(ISession session)
    {
        for (int attempt = 1; ; attempt++)
        {
            if (this == null || !ReferenceEquals(activeSession, session))
                throw new InvalidOperationException("The room changed during refresh.");

            double remainingSeconds = nextLobbyRefreshAt - Time.realtimeSinceStartupAsDouble;
            if (remainingSeconds > 0)
                await Task.Delay((int)Math.Ceiling(remainingSeconds * 1000));

            if (this == null || !ReferenceEquals(activeSession, session))
                throw new InvalidOperationException("The room changed during refresh.");

            try
            {
                await session.RefreshAsync();
                return;
            }
            catch (SessionException ex) when (
                attempt < LobbyRefreshMaxAttempts &&
                (ex.Error == SessionError.RateLimitExceeded ||
                 ex.Message.IndexOf("request_rate_limited", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                int backoffMs = attempt == 1 ? 1500 : 2500;
                nextLobbyRefreshAt = Time.realtimeSinceStartupAsDouble + backoffMs / 1000d;
                Debug.LogWarning($"LOBBY RATE LIMIT | REFRESH RETRY {attempt}/{LobbyRefreshMaxAttempts - 1} | WAIT {backoffMs}ms");
            }
            finally
            {
                // Respect the interval from completion, even after a failed request.
                nextLobbyRefreshAt = Math.Max(nextLobbyRefreshAt,
                    Time.realtimeSinceStartupAsDouble + LobbyRefreshIntervalSeconds);
            }
        }
    }

    private async Task WaitForSynchronizedClientsAsync(
        NetworkManager manager,
        ISession session,
        HashSet<string> expectedPlayerIds,
        HashSet<ulong> synchronizedClients)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        int expectedCount = expectedPlayerIds.Count;

        while (watch.Elapsed.TotalSeconds < 20)
        {
            if (this == null || !ReferenceEquals(activeSession, session) || !session.IsHost ||
                manager == null || session.PlayerCount != expectedCount)
                throw new InvalidOperationException("The lobby roster changed during network startup.");

            foreach (var player in session.Players)
                if (!expectedPlayerIds.Contains(player.Id))
                    throw new InvalidOperationException("A different player entered during network startup.");

            if (manager.IsHost && manager.IsListening && manager.IsConnectedClient &&
                manager.ConnectedClientsIds.Count == expectedCount)
            {
                bool allSynchronized = true;
                foreach (ulong clientId in manager.ConnectedClientsIds)
                {
                    if (clientId != manager.LocalClientId && !synchronizedClients.Contains(clientId))
                    {
                        allSynchronized = false;
                        break;
                    }
                }

                if (allSynchronized) return;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"Not all {expectedCount} Netcode clients synchronized within 20 seconds.");
    }

    private static void OnOnlineSceneEvent(SceneEvent sceneEvent)
    {
        if (sceneEvent.SceneName != OnlineGameScene ||
            sceneEvent.SceneEventType != SceneEventType.LoadEventCompleted) return;

        var manager = NetworkManager.Singleton;
        if (manager != null && manager.SceneManager != null)
            manager.SceneManager.OnSceneEvent -= OnOnlineSceneEvent;

        int completed = sceneEvent.ClientsThatCompleted?.Count ?? 0;
        int timedOut = sceneEvent.ClientsThatTimedOut?.Count ?? 0;
        string result = $"ONLINE GAME LOAD COMPLETE | {completed}/{expectedMatchPlayers} | TIMEOUT: {timedOut}";
        if (completed == expectedMatchPlayers && timedOut == 0)
            Debug.Log(result);
        else
            Debug.LogError(result);
    }

    private void OnNetworkStateChanged(NetworkState state)
    {
        if (activeSession == null) return;
        Debug.Log($"NETWORK STATE | {(activeSession.IsHost ? "HOST" : "CLIENT")} | {state}");
        RefreshLobby();
    }

    private void OnNetworkStartFailed(SessionError error)
    {
        Debug.LogError($"RELAY NETWORK ERROR | {error}");
        RefreshLobby();
    }

    private Dictionary<string, PlayerProperty> CreatePlayerProperties()
    {
        return new Dictionary<string, PlayerProperty>
        {
            [NameKey] = new PlayerProperty(playerNameInput.text.Trim(), VisibilityPropertyOptions.Member),
            [ReadyKey] = CreateReadyProperty(false)
        };
    }

    private static PlayerProperty CreateReadyProperty(bool ready)
    {
        return new PlayerProperty(ready ? "true" : "false", VisibilityPropertyOptions.Member);
    }

    private static string ReadProperty(IReadOnlyPlayer player, string key)
    {
        if (player == null || player.Properties == null) return null;
        return player.Properties.TryGetValue(key, out var property) ? property?.Value : null;
    }

    private static bool ReadReady(IReadOnlyPlayer player)
    {
        return ReadProperty(player, ReadyKey) == "true";
    }

    private static bool IsNameCharacter(char c)
    {
        return char.IsLetterOrDigit(c) || c == ' ' || c == '_' || c == '-';
    }

    private static bool IsValidPlayerName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        name = name.Trim();
        if (name.Length < 2 || name.Length > NameLimit) return false;
        bool hasLetterOrDigit = false;
        foreach (char c in name)
        {
            if (!IsNameCharacter(c)) return false;
            if (char.IsLetterOrDigit(c)) hasLetterOrDigit = true;
        }
        return hasLetterOrDigit;
    }

    private bool HasValidPlayerName()
    {
        return playerNameInput != null && IsValidPlayerName(playerNameInput.text);
    }

    private static bool IsValidRoomCode(string code)
    {
        if (code == null || code.Length != 6) return false;
        foreach (char c in code)
            if (!((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))) return false;
        return true;
    }

    private void OnPlayerNameChanged(string value)
    {
        rememberedPlayerName = value ?? string.Empty;
        OnInputChanged(value);
    }

    private void OnInputChanged(string value)
    {
        RefreshControls();
    }

    private void OnCodeSubmitted(string value)
    {
        JoinRoom();
    }

    private void SyncSessionEvents()
    {
        if (ReferenceEquals(observedSession, activeSession)) return;
        UnsubscribeSessionEvents();
        observedSession = activeSession;
        if (observedSession == null) return;

        observedSession.PlayerJoined += OnSessionMemberChanged;
        observedSession.PlayerHasLeft += OnSessionMemberChanged;
        observedSession.SessionHostChanged += OnSessionMemberChanged;
        observedSession.PlayerPropertiesChanged += RefreshLobby;
        observedSession.Deleted += OnSessionRemoved;
        observedSession.RemovedFromSession += OnSessionRemoved;
        observedSession.Changed += RefreshLobby;
        observedSession.Network.StateChanged += OnNetworkStateChanged;
        observedSession.Network.StartFailed += OnNetworkStartFailed;
    }

    private void UnsubscribeSessionEvents()
    {
        if (observedSession == null) return;
        observedSession.PlayerJoined -= OnSessionMemberChanged;
        observedSession.PlayerHasLeft -= OnSessionMemberChanged;
        observedSession.SessionHostChanged -= OnSessionMemberChanged;
        observedSession.PlayerPropertiesChanged -= RefreshLobby;
        observedSession.Deleted -= OnSessionRemoved;
        observedSession.RemovedFromSession -= OnSessionRemoved;
        observedSession.Changed -= RefreshLobby;
        observedSession.Network.StateChanged -= OnNetworkStateChanged;
        observedSession.Network.StartFailed -= OnNetworkStartFailed;
        observedSession = null;
    }

    private void OnSessionMemberChanged(string playerId)
    {
        RefreshLobby();
    }

    private void OnSessionRemoved()
    {
        if (activeSession == null) return;
        if (ReferenceEquals(CurrentMatchSession, activeSession)) CurrentMatchSession = null;
        activeSession = null;
        readyFailed = false;
        SetStatus("ROOM CLOSED");
        RefreshControls();
    }

    private void OnDestroy()
    {
        UnsubscribeSessionEvents();
        if (backButton != null)
            backButton.onClick.RemoveListener(BackToMainMenu);
        if (joinCodeInput != null)
        {
            joinCodeInput.onValueChanged.RemoveListener(OnInputChanged);
            joinCodeInput.onSubmit.RemoveListener(OnCodeSubmitted);
        }
        if (playerNameInput != null)
            playerNameInput.onValueChanged.RemoveListener(OnPlayerNameChanged);
        if (readyButton != null)
            readyButton.onClick.RemoveListener(ToggleReady);
        if (startGameButton != null)
            startGameButton.onClick.RemoveListener(StartGame);
    }

    private void SetStatus(string message)
    {
        if (statusText != null) statusText.text = SkyDashLanguage.LobbyStatus(message);
    }

    private void RefreshControls()
    {
        SyncSessionEvents();
        bool inRoom = activeSession != null;

        if (menuPanel != null && roomPanel != null)
        {
            menuPanel.SetActive(!inRoom);
            roomPanel.SetActive(inRoom);
        }

        bool available = IsReady && !busy && !inRoom;
        if (backButton != null) backButton.interactable = !busy && !inRoom;
        bool nameOk = HasValidPlayerName();
        if (playerNameInput != null) playerNameInput.interactable = available;
        if (joinCodeInput != null) joinCodeInput.interactable = available;
        if (createRoomButton != null) createRoomButton.interactable = available && nameOk;
        if (joinRoomButton != null)
            joinRoomButton.interactable = available && nameOk && joinCodeInput != null
                && IsValidRoomCode(joinCodeInput.text.Trim().ToUpperInvariant());

        RefreshLobby();
    }

    private void RefreshLobby()
    {
        bool inRoom = activeSession != null;
        if (roomCodeText != null)
            roomCodeText.text = SkyDashLanguage.Text("ROOM CODE:") + " " + (inRoom ? activeSession.Code : "------");

        bool networkStarted = inRoom && activeSession.Network.State == NetworkState.Started;
        bool networkStarting = inRoom && (relayStarting || activeSession.IsLocked ||
            activeSession.Network.State == NetworkState.Starting);

        if (leaveRoomButton != null) leaveRoomButton.interactable = inRoom && !busy;
        if (readyButton != null)
            readyButton.interactable = inRoom && !busy && !networkStarting && !networkStarted
                && activeSession.CurrentPlayer != null;

        if (readyButtonText != null)
        {
            bool isReady = inRoom && ReadReady(activeSession.CurrentPlayer);
            readyButtonText.text = SkyDashLanguage.Text(networkStarted ? "CONNECTED" :
                (networkStarting ? "CONNECTING..." : (readyUpdating ? "UPDATING..." :
                    (readyFailed ? "RETRY" : (isReady ? "UNREADY" : "READY")))));
        }

        if (startGameButton != null)
        {
            startGameButton.gameObject.SetActive(inRoom && activeSession.IsHost);
            startGameButton.interactable = CanStartGame();
        }

        if (startButtonText != null)
        {
            startButtonText.text = SkyDashLanguage.Text(networkStarted ? "CONNECTED" :
                (networkStarting ? "CONNECTING..." : (relayStartFailed ? "RETRY START" : "START GAME")));
        }

        RefreshPlayersText();
    }

    private void RefreshPlayersText()
    {
        if (playersText == null) return;
        if (activeSession == null)
        {
            playersText.text = $"{SkyDashLanguage.Text("PLAYERS:")} 0/{RoomCapacity}";
            return;
        }

        var lines = new List<string>
        {
            $"{SkyDashLanguage.Text("PLAYERS:")} {activeSession.PlayerCount}/{activeSession.MaxPlayers}",
            ""
        };
        string localId = AuthenticationService.Instance.PlayerId;
        int i = 1;

        foreach (var player in activeSession.Players)
        {
            bool isMe = player.Id == localId;
            IReadOnlyPlayer shownPlayer = isMe && activeSession.CurrentPlayer != null
                ? activeSession.CurrentPlayer : player;
            string name = ReadProperty(shownPlayer, NameKey);
            if (!IsValidPlayerName(name)) name = $"{SkyDashLanguage.Text("PLAYER")} {i}";
            else name = name.Trim();

            string you = isMe ? " (" + SkyDashLanguage.Text("YOU") + ")" : "";
            string host = player.Id == activeSession.Host ? SkyDashLanguage.Text("HOST") + " / " : "";
            string state = SkyDashLanguage.Text(ReadReady(shownPlayer) ? "READY" : "NOT READY");
            lines.Add($"{name}{you} - {host}{state}");
            i++;
        }

        playersText.text = string.Join("\n", lines);
    }
}
