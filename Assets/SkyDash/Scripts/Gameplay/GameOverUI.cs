using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Handle pause before the offline flight and countdown Update methods.
[DefaultExecutionOrder(-100)]
public sealed class GameOverUI : MonoBehaviour
{
    [SerializeField] private BirdController player;
    [SerializeField] private ObstaclePool obstaclePool;
    [SerializeField] private GameObject gameOverPanel;
    [SerializeField] private TMP_Text resultText;
    [SerializeField] private Button retryButton;
    private float showAt = -1f;
    private bool shown;
    private bool loading;
    private const string BestKey = "SkyDash.BestScore";
    private GameObject pausePanel;
    private bool paused;
    private float savedTimeScale;
    private bool savedAudioPause;
    private void Start()
    {
        gameOverPanel.SetActive(false);
        retryButton.onClick.AddListener(Restart);
        // The shared game-over component must never pause an online scene.
        if (gameObject.scene.name == "Game") BuildPauseMenu();
    }
    private void Update()
    {
        if (loading) return;

        if (pausePanel != null && player != null && player.IsAlive &&
            SceneManager.GetActiveScene().name == "Game" && EscapePressed())
        {
            if (paused) ResumeGame();
            else PauseGame();
            return;
        }

        if (paused || shown || player.IsAlive) return;
        if (showAt < 0f) showAt = Time.unscaledTime + 0.7f;
        if (Time.unscaledTime < showAt) return;
        shown = true;
        int score = obstaclePool.Score;
        int best = PlayerPrefs.GetInt(BestKey, 0);
        if (score > best) { best = score; PlayerPrefs.SetInt(BestKey, best); PlayerPrefs.Save(); }
        resultText.text = SkyDashLanguage.Offline($"SCORE: {score}\nBEST: {best}");
        gameOverPanel.SetActive(true);
    }
    public void Restart()
    {
        if (loading) return;
        int index = SceneManager.GetActiveScene().buildIndex;
        if (index < 0) { Debug.LogError("Add Game scene to Build Profiles."); return; }
        loading = true;
        SceneManager.LoadSceneAsync(index);
    }

    public void ReturnToMainMenu()
    {
        if (loading) return;
        if (!Application.CanStreamedLevelBeLoaded("MainMenu"))
        {
            Debug.LogError("Add MainMenu scene to Build Profiles.");
            return;
        }

        loading = true;
        // While leaving a paused game, keep it frozen during the async load.
        // OnDisable restores time and audio as the offline scene is unloaded.
        if (!paused) Time.timeScale = 1f;
        SceneManager.LoadSceneAsync("MainMenu");
    }

    private static bool EscapePressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Escape);
#endif
    }

    private void PauseGame()
    {
        if (paused || loading || player == null || !player.IsAlive ||
            pausePanel == null || gameObject.scene.name != "Game" ||
            SceneManager.GetActiveScene().name != "Game" || Time.timeScale <= 0f) return;

        savedTimeScale = Time.timeScale;
        savedAudioPause = AudioListener.pause;
        player.ClearPendingFlap();
        paused = true;
        Time.timeScale = 0f;
        AudioListener.pause = true;
        ClearSelection();
        pausePanel.transform.SetAsLastSibling();
        pausePanel.SetActive(true);
        Debug.Log("OFFLINE PAUSED");
    }

    private void ResumeGame()
    {
        if (!paused || loading) return;
        ClearSelection();
        pausePanel.SetActive(false);
        RestorePauseState();
        Debug.Log("OFFLINE RESUMED");
    }

    private void RestorePauseState()
    {
        if (!paused) return;
        paused = false;
        Time.timeScale = savedTimeScale;
        AudioListener.pause = savedAudioPause;
    }

    private static void ClearSelection()
    {
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(null);
    }

    private void OnDisable()
    {
        // Also runs when the player stops Play Mode or unloads the Game scene.
        RestorePauseState();
        if (pausePanel != null) pausePanel.SetActive(false);
    }

    private void OnDestroy()
    {
        RestorePauseState();
        if (retryButton != null) retryButton.onClick.RemoveListener(Restart);
        if (pausePanel != null) Destroy(pausePanel);
    }

    private void BuildPauseMenu()
    {
        if (pausePanel != null || gameOverPanel == null || retryButton == null) return;
        Canvas canvas = gameOverPanel.GetComponentInParent<Canvas>(true);
        if (canvas == null)
        {
            Debug.LogWarning("Offline pause: existing Canvas not found.");
            return;
        }
        canvas = canvas.rootCanvas;

        // Reuse the offline result screen's real UI assets. No scene edits,
        // no copied persistent button listeners, and no new font atlas.
        Image overlay = CreateImage("OfflinePauseMenu", canvas.transform,
            Vector2.zero, Vector2.one);
        pausePanel = overlay.gameObject;
        pausePanel.SetActive(false);
        overlay.color = new Color(0f, 0f, 0f, 0.26f);
        overlay.raycastTarget = true;

        Image card = CreateImage("PauseCard", overlay.transform,
            new Vector2(0.28f, 0.23f), new Vector2(0.72f, 0.77f));
        card.color = new Color(0.11f, 0.19f, 0.23f, 0.88f);
        Image panelStyle = gameOverPanel.GetComponent<Image>();
        if (panelStyle != null && panelStyle.color.a > 0.01f)
            CopyImageStyle(panelStyle, card);
        card.raycastTarget = true;

        TMP_Text buttonStyle = retryButton.GetComponentInChildren<TMP_Text>(true);
        if (buttonStyle == null) buttonStyle = resultText;
        TMP_Text titleStyle = resultText != null ? resultText : buttonStyle;
        CreateLabel("PauseTitle", card.transform, "PAUSED", titleStyle,
            new Vector2(0.08f, 0.68f), new Vector2(0.92f, 0.93f), 1.35f);

        CreatePauseButton(card.transform, "RESUME", 0.42f, 0.62f, buttonStyle, ResumeGame);
        CreatePauseButton(card.transform, "MAIN MENU", 0.15f, 0.35f, buttonStyle, ReturnToMainMenu);
        overlay.transform.SetAsLastSibling();
        Debug.Log("OFFLINE PAUSE MENU READY");
    }

    private void CreatePauseButton(Transform parent, string caption, float minY,
        float maxY, TMP_Text textStyle, UnityEngine.Events.UnityAction action)
    {
        Image image = CreateImage(caption, parent,
            new Vector2(0.12f, minY), new Vector2(0.88f, maxY));
        Image sourceImage = retryButton.targetGraphic as Image;
        if (sourceImage == null) sourceImage = retryButton.GetComponent<Image>();
        image.color = new Color(0.06f, 0.65f, 0.27f, 1f);
        if (sourceImage != null) CopyImageStyle(sourceImage, image);
        image.raycastTarget = true;

        Button button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.colors = retryButton.colors;
        button.spriteState = retryButton.spriteState;
        button.transition = retryButton.transition == Selectable.Transition.SpriteSwap
            ? Selectable.Transition.SpriteSwap : Selectable.Transition.ColorTint;
        Navigation navigation = button.navigation;
        navigation.mode = Navigation.Mode.None;
        button.navigation = navigation;
        button.onClick.AddListener(action);
        SkyDashMenuAudio.BindButton(button);

        CreateLabel("Text", image.transform, caption, textStyle,
            new Vector2(0.04f, 0.06f), new Vector2(0.96f, 0.94f), 1f);
    }

    private static void CopyImageStyle(Image source, Image target)
    {
        target.sprite = source.sprite;
        target.color = source.color;
        target.material = source.material;
        target.type = source.type;
        target.preserveAspect = source.preserveAspect;
        target.fillCenter = source.fillCenter;
        target.pixelsPerUnitMultiplier = source.pixelsPerUnitMultiplier;
    }

    private static Image CreateImage(string objectName, Transform parent,
        Vector2 anchorMin, Vector2 anchorMax)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform),
            typeof(CanvasRenderer), typeof(Image));
        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        Stretch(rect, anchorMin, anchorMax);
        return go.GetComponent<Image>();
    }

    private static void CreateLabel(string objectName, Transform parent, string caption,
        TMP_Text style, Vector2 anchorMin, Vector2 anchorMax, float sizeMultiplier)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform),
            typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        Stretch(rect, anchorMin, anchorMax);
        TextMeshProUGUI label = go.GetComponent<TextMeshProUGUI>();
        if (style != null)
        {
            label.font = style.font;
            label.fontSharedMaterial = style.fontSharedMaterial;
            label.fontStyle = style.fontStyle;
            label.color = style.color;
            label.characterSpacing = style.characterSpacing;
        }
        else label.color = Color.white;

        float size = Mathf.Max(12f, (style != null ? style.fontSize : 48f) * sizeMultiplier);
        label.fontSizeMin = 8f;
        label.fontSizeMax = size;
        label.fontSize = size;
        label.enableAutoSizing = true;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.raycastTarget = false;
        label.text = SkyDashLanguage.Offline(caption);
    }

    private static void Stretch(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax)
    {
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}
