using UnityEngine;
using TMPro;
public sealed class RoundCountdown : MonoBehaviour
{
    [SerializeField] private BirdController player;
    [SerializeField] private TMP_Text countdownText;
    [SerializeField] private float countdownSeconds = 3f;
    private float remaining;
    private bool begun; private AudioSource tickSource; private AudioClip tickClip; private void Awake() { tickSource = gameObject.AddComponent<AudioSource>(); tickSource.playOnAwake = false; tickSource.spatialBlend = 0f; int rate = 44100; float[] data = new float[7056]; for (int i = 0; i < data.Length; i++) { float t = (float)i / data.Length; data[i] = Mathf.Sin(2f * Mathf.PI * 600f * i / rate) * Mathf.Sin(Mathf.PI * t); } tickClip = AudioClip.Create("CountdownTick", data.Length, 1, rate, false); tickClip.SetData(data, 0); } private void PlayTick() { tickSource.PlayOneShot(tickClip, 0.15f * SkyDashSettings.SfxVolume); } private void OnDestroy() { if (tickClip != null) Destroy(tickClip); }
    private void Start() { if (player == null || countdownText == null) { Debug.LogError("RoundCountdown references missing"); enabled = false; return; } remaining = countdownSeconds; countdownText.gameObject.SetActive(true); countdownText.text = SkyDashLanguage.Offline(Mathf.CeilToInt(remaining).ToString()); PlayTick(); }
    private void Update()
    {
        // Offline pause must freeze both the countdown and the GO! display.
        if (Time.timeScale <= 0f || Time.deltaTime <= 0f) return;
        remaining -= Time.unscaledDeltaTime;
        if (!begun)
        {
            if (remaining > 0f) { string value = Mathf.CeilToInt(remaining).ToString(); if (countdownText.text != value) { countdownText.text = SkyDashLanguage.Offline(value); PlayTick(); } return; }
            begun = true;
            player.BeginFlight();
            countdownText.text = SkyDashLanguage.Offline("GO!"); tickSource.pitch = 1.45f; PlayTick(); tickSource.pitch = 1.45f; PlayTick();
            remaining = 0.6f;
        }
        else if (remaining <= 0f) { countdownText.gameObject.SetActive(false); enabled = false; }
    }
}
