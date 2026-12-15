using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// A local UI-only audio service. It carries no network state and adds no
// per-frame input handling, scene scans, or gameplay simulation.
public sealed class SkyDashMenuAudio : MonoBehaviour
{
    private static SkyDashMenuAudio instance;
    private AudioSource musicSource;
    private AudioSource uiSource;
    private AudioClip hoverClip;
    private AudioClip clickClip;
    private AudioClip gameplayPreviewClip;
    private const float MusicBaseGain = 0.42f;
    private double lastHoverAt = -100d;
    private bool loggedHover;
    private bool loggedClick;
    private const string AudioFolder = "SkyDashAudio/";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        if (instance != null) return;
        new GameObject("SkyDash Menu Audio").AddComponent<SkyDashMenuAudio>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        DontDestroyOnLoad(gameObject);

        musicSource = gameObject.AddComponent<AudioSource>();
        musicSource.playOnAwake = false;
        musicSource.loop = true;
        musicSource.spatialBlend = 0f;
        // Explicit category and master mix. Do not apply the listener master twice.
        musicSource.ignoreListenerVolume = true;
        musicSource.volume = 0f;

        uiSource = gameObject.AddComponent<AudioSource>();
        uiSource.playOnAwake = false;
        uiSource.loop = false;
        uiSource.spatialBlend = 0f;
        uiSource.priority = 16;
        uiSource.volume = 1f;
        uiSource.mute = false;
        uiSource.ignoreListenerVolume = true;
        uiSource.ignoreListenerPause = true;
        hoverClip = Resources.Load<AudioClip>(AudioFolder + "SkyDash_Hover");
        clickClip = Resources.Load<AudioClip>(AudioFolder + "SkyDash_Click");
        gameplayPreviewClip = Resources.Load<AudioClip>(AudioFolder + "SkyDash_GameplayPreview");
        ApplyVolumes();

        if (hoverClip == null || clickClip == null)
            Debug.LogWarning("SkyDash UI audio: button sound clip is missing.");
        else
            Debug.Log($"UI AUDIO READY | HOVER: {hoverClip.length:F3}s | CLICK: {clickClip.length:F3}s");

        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    public static void ApplyVolumes()
    {
        if (instance == null || instance.musicSource == null || instance.uiSource == null) return;
        float master = SkyDashSettings.MasterVolume;
        float musicGain = MusicBaseGain * master * SkyDashSettings.MusicVolume;
        instance.musicSource.volume = musicGain;
        instance.musicSource.mute = musicGain <= 0f;
        instance.uiSource.volume = master;
        instance.uiSource.mute = master <= 0f;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ApplyVolumes();
        // MainMenu, Settings and OnlineLobby are one continuous music loop.
        // The music stops only when entering a non-menu scene.
        loggedHover = false;
        loggedClick = false;
        if (scene.name == "MainMenu" || scene.name == "OnlineLobby")
        {
            if (musicSource.clip == null)
                musicSource.clip = Resources.Load<AudioClip>(AudioFolder + "SkyDash_DaybreakSoda");
            if (musicSource.clip != null && !musicSource.isPlaying)
                musicSource.Play();
            else if (musicSource.clip == null)
                Debug.LogWarning("SkyDash menu music clip is missing.");
        }
        else if (mode == LoadSceneMode.Single)
        {
            musicSource.Stop();
        }

        // Bind scene buttons now, and once again after Start has run so that
        // buttons built by scene controllers in Start also receive sounds.
        BindSceneButtons(scene);
        StartCoroutine(BindAfterStart(scene));
    }

    private IEnumerator BindAfterStart(Scene scene)
    {
        yield return null;
        if (!scene.IsValid() || !scene.isLoaded) yield break;
        if (scene.name == "OnlineLobby")
        {
            EnsureLobbyListener(scene);
            AudioListener.volume = SkyDashSettings.MasterVolume;
        }

        Debug.Log($"UI AUDIO BOUND | SCENE: {scene.name} | BUTTONS: {BindSceneButtons(scene)} | " +
            $"MUSIC: {(musicSource.isPlaying ? "PLAYING" : "STOPPED")} | GAIN: {musicSource.volume:F3}");
    }

    private static void EnsureLobbyListener(Scene scene)
    {
        // Lobby cameras may not contain a listener. Check all loaded runtime
        // scenes (including persistent objects), not project/prefab assets.
        // Run once after Start, never every frame.
        int active = 0;
        foreach (AudioListener listener in Resources.FindObjectsOfTypeAll<AudioListener>())
        {
            if (listener == null || !listener.isActiveAndEnabled) continue;
            Scene owner = listener.gameObject.scene;
            if (owner.IsValid() && owner.isLoaded) active++;
        }

        if (active == 0)
        {
            // Scene-local fallback: disappears automatically when the lobby
            // unloads, so no extra listener follows the player into gameplay.
            GameObject fallback = new GameObject("SkyDash Lobby Audio Listener");
            SceneManager.MoveGameObjectToScene(fallback, scene);
            fallback.AddComponent<AudioListener>();
            Debug.Log("UI AUDIO LOBBY | LISTENER: CREATED SCENE-LOCAL FALLBACK");
        }
        else
        {
            Debug.Log($"UI AUDIO LOBBY | ACTIVE LISTENERS: {active}");
            if (active > 1)
                Debug.LogWarning("SkyDash lobby has multiple active AudioListeners. Keep only one enabled.");
        }
    }

    private static int BindSceneButtons(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded) return 0;
        int count = 0;
        foreach (GameObject root in scene.GetRootGameObjects())
        foreach (Button button in root.GetComponentsInChildren<Button>(true))
        {
            if (button == null) continue;
            BindButton(button);
            if (button.GetComponent<SkyDashButtonSound>() != null) count++;
        }
        return count;
    }

    public static void BindButton(Button button)
    {
        if (button == null || button.GetComponent<SkyDashButtonSound>() != null) return;
        button.gameObject.AddComponent<SkyDashButtonSound>();
    }

    public static void PlayHover()
    {
        if (instance == null || instance.hoverClip == null) return;
        if (!instance.loggedHover)
        {
            instance.loggedHover = true;
            LogLevel("HOVER", instance.hoverClip);
        }
        if (SkyDashSettings.ButtonVolume <= 0f) return;
        double now = Time.realtimeSinceStartupAsDouble;
        if (now - instance.lastHoverAt < 0.065d) return;
        instance.lastHoverAt = now;
        instance.uiSource.PlayOneShot(instance.hoverClip, 0.90f * SkyDashSettings.ButtonVolume);
    }

    public static void PlayClick()
    {
        if (instance == null || instance.clickClip == null) return;
        if (!instance.loggedClick)
        {
            instance.loggedClick = true;
            LogLevel("CLICK", instance.clickClip);
        }
        if (SkyDashSettings.ButtonVolume <= 0f) return;
        // One short confirmation per actual Button.onClick or explicit SFX preview.
        instance.uiSource.PlayOneShot(instance.clickClip, SkyDashSettings.ButtonVolume);
    }

    // The game sample is played at the game category's gain, not ButtonVolume.
    public static void PlayGameplayPreview()
    {
        if (instance == null || instance.gameplayPreviewClip == null || SkyDashSettings.SfxVolume <= 0f) return;
        instance.uiSource.PlayOneShot(instance.gameplayPreviewClip, 0.6f * SkyDashSettings.SfxVolume);
    }

    private static void LogLevel(string kind, AudioClip clip)
    {
        Debug.Log($"UI AUDIO {kind} | SCENE: {SceneManager.GetActiveScene().name} | MASTER: {AudioListener.volume:P0} | " +
            $"BUTTONS: {SkyDashSettings.ButtonVolume:P0} | CLIP: {clip.loadState} | " +
            $"LISTENER PAUSED: {AudioListener.pause}");
    }

    private void OnDestroy()
    {
        if (instance != this) return;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        instance = null;
    }
}
