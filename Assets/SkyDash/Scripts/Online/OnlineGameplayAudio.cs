using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

// Local-only feedback. No NetworkBehaviour, RPCs, synchronized state,
// new input handlers, physics changes, or per-frame searches.
public sealed class OnlineGameplayAudio : MonoBehaviour
{
    private static OnlineGameplayAudio instance;
    private AudioSource flapSource;
    private AudioSource effectSource;
    private AudioClip flap;
    private AudioClip score;
    private AudioClip hit;
    private AudioClip tick;
    private bool hitPlayed;
    private const string Folder = "SkyDashAudio/";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetState()
    {
        instance = null;
        SceneManager.sceneLoaded -= SceneLoaded;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        SceneManager.sceneLoaded -= SceneLoaded;
        SceneManager.sceneLoaded += SceneLoaded;
    }

    private static void SceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "OnlineGame" || !scene.isLoaded) return;
        if (instance != null && instance.gameObject.scene == scene) return;
        GameObject root = new GameObject("SkyDash Online Gameplay Audio");
        SceneManager.MoveGameObjectToScene(root, scene);
        root.AddComponent<OnlineGameplayAudio>();
    }

    private void Awake()
    {
        instance = this;
        flapSource = CreateSource();
        effectSource = CreateSource();
        flap = Resources.Load<AudioClip>(Folder + "SkyDash_OnlineFlap");
        score = Resources.Load<AudioClip>(Folder + "SkyDash_GameplayPreview");
        hit = Resources.Load<AudioClip>(Folder + "SkyDash_OnlineHit");
        tick = Resources.Load<AudioClip>(Folder + "SkyDash_OnlineTick");
        if (flap == null || score == null || hit == null || tick == null)
            Debug.LogWarning("ONLINE GAME AUDIO: one or more local clips missing.");
        else
            Debug.Log("ONLINE GAME AUDIO READY | FLAP, SCORE, HIT, COUNTDOWN");
    }

    private AudioSource CreateSource()
    {
        AudioSource source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = 0f;
        source.volume = 1f;
        // Explicit gain uses the same Master and Game Sounds sliders as
        // the offline game, without applying global master twice.
        source.ignoreListenerVolume = true;
        return source;
    }

    private IEnumerator Start()
    {
        // Verify the scene has an active listener after scene controllers start.
        yield return null;
        int count = 0;
        foreach (AudioListener listener in Resources.FindObjectsOfTypeAll<AudioListener>())
        {
            if (listener == null || !listener.isActiveAndEnabled) continue;
            Scene owner = listener.gameObject.scene;
            if (owner.IsValid() && owner.isLoaded) count++;
        }
        if (count == 0)
        {
            gameObject.AddComponent<AudioListener>();
            Debug.Log("ONLINE GAME AUDIO | SCENE-LOCAL LISTENER CREATED");
        }
    }

    private static void Play(AudioSource source, AudioClip clip, float baseGain)
    {
        if (source == null || clip == null) return;
        float gain = baseGain * SkyDashSettings.MasterVolume * SkyDashSettings.SfxVolume;
        if (gain > 0f) source.PlayOneShot(clip, gain);
    }

    public static void PlayFlap()
    {
        if (instance != null) Play(instance.flapSource, instance.flap, 0.3f);
    }

    public static void PlayScore()
    {
        if (instance != null) Play(instance.effectSource, instance.score, 0.5f);
    }

    public static void PlayHit()
    {
        if (instance == null || instance.hitPlayed) return;
        instance.hitPlayed = true;
        Play(instance.effectSource, instance.hit, 0.6f);
    }

    public static void PlayCountdown()
    {
        if (instance != null) Play(instance.effectSource, instance.tick, 0.15f);
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }
}
