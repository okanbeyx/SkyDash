using UnityEngine;
[RequireComponent(typeof(AudioSource))]
public sealed class GameplayAudio : MonoBehaviour
{
    [SerializeField] private BirdController player;
    [SerializeField] private ObstaclePool obstaclePool;
    [SerializeField] private AudioClip flapSound;
    [SerializeField] private AudioClip scoreSound;
    [SerializeField] private AudioClip hitSound;
    private AudioSource source;
    private AudioSource flapSource;
    
    private void Awake()
    {
        source = GetComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        flapSource = gameObject.AddComponent<AudioSource>();
        flapSource.playOnAwake = false;
        flapSource.spatialBlend = 0f;
        flapSource.clip = flapSound;
        flapSource.volume = 0.3f;
        flapSource.priority = 0;
        if (flapSound != null) flapSound.LoadAudioData();
    }
    private void OnEnable() { if (player != null) { player.Flapped += OnFlap; player.Hit += OnHit; } if (obstaclePool != null) obstaclePool.PointScored += OnScore; }
    private void OnDisable() { if (player != null) { player.Flapped -= OnFlap; player.Hit -= OnHit; } if (obstaclePool != null) obstaclePool.PointScored -= OnScore; }
    private void OnFlap()
    {
        if (flapSound == null) return;
        
        flapSource.PlayOneShot(flapSound, SkyDashSettings.SfxVolume);
    }
    private void OnScore() { if (scoreSound != null) source.PlayOneShot(scoreSound, 0.5f * SkyDashSettings.SfxVolume); }
    private void OnHit() { if (hitSound != null) source.PlayOneShot(hitSound, 0.6f * SkyDashSettings.SfxVolume); }
}


