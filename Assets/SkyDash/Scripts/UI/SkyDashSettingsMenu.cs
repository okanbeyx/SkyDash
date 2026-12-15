using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Audio settings are shared by all scenes, and persisted independently of scores
// and the session-only multiplayer username.
public static class SkyDashSettings
{
    private const string MasterKey = "SkyDash.Settings.MasterVolume";
    private const string MusicKey = "SkyDash.Settings.MusicVolume";
    private const string ButtonKey = "SkyDash.Settings.ButtonVolume";
    private const string SfxKey = "SkyDash.Settings.SfxVolume";
    private const string FullscreenKey = "SkyDash.Settings.Fullscreen";
    private const string WidthKey = "SkyDash.Settings.Width";
    private const string HeightKey = "SkyDash.Settings.Height";

    public static float MasterVolume { get; private set; } = 1f;
    public static float MusicVolume { get; private set; } = 1f;
    public static float ButtonVolume { get; private set; } = 1f;
    // Existing offline/online gameplay effects continue to use SfxVolume.
    public static float SfxVolume { get; private set; } = 1f;

    public static bool Fullscreen => PlayerPrefs.GetInt(FullscreenKey, Screen.fullScreen ? 1 : 0) != 0;
    public static Vector2Int PreferredResolution => new Vector2Int(
        PlayerPrefs.GetInt(WidthKey, Screen.width),
        PlayerPrefs.GetInt(HeightKey, Screen.height));

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void LoadAtStartup()
    {
        float savedSfx = PlayerPrefs.GetFloat(SfxKey, 1f);
        PreviewAudio(PlayerPrefs.GetFloat(MasterKey, 1f),
            PlayerPrefs.GetFloat(MusicKey, 1f),
            PlayerPrefs.GetFloat(ButtonKey, savedSfx), savedSfx);
        if (PlayerPrefs.HasKey(WidthKey) && PlayerPrefs.HasKey(HeightKey) &&
            PlayerPrefs.HasKey(FullscreenKey))
        {
            ApplyDisplay(Fullscreen, PreferredResolution);
        }
    }

    public static List<Vector2Int> GetResolutions()
    {
        List<Vector2Int> sizes = new List<Vector2Int>();
        Resolution desktop = Screen.currentResolution;
        int maxWidth = Mathf.Max(640, desktop.width);
        int maxHeight = Mathf.Max(360, desktop.height);

        void Add(int width, int height)
        {
            if (width < 640 || height < 360 || width > maxWidth || height > maxHeight) return;
            Vector2Int size = new Vector2Int(width, height);
            if (!sizes.Contains(size)) sizes.Add(size);
        }

        // Common render/window sizes and modes reported by the active display.
        Add(960, 540);
        Add(1024, 576);
        Add(1280, 720);
        Add(1366, 768);
        Add(1600, 900);
        Add(1920, 1080);
        Add(2560, 1440);
        Add(3840, 2160);
        foreach (Resolution mode in Screen.resolutions)
            Add(mode.width, mode.height);

        Add(maxWidth, maxHeight);
        sizes.Sort((a, b) =>
        {
            int byArea = ((long)a.x * a.y).CompareTo((long)b.x * b.y);
            return byArea != 0 ? byArea : a.x.CompareTo(b.x);
        });
        return sizes;
    }

    public static int ClosestResolutionIndex(List<Vector2Int> choices, Vector2Int desired)
    {
        int best = 0;
        long bestDistance = long.MaxValue;
        for (int i = 0; i < choices.Count; i++)
        {
            long distance = Math.Abs((long)choices[i].x - desired.x) +
                Math.Abs((long)choices[i].y - desired.y);
            if (distance < bestDistance) { bestDistance = distance; best = i; }
        }
        return best;
    }

    // Preview is runtime-only. Only Save writes PlayerPrefs.
    public static void PreviewAudio(float master, float music, float buttons, float sfx)
    {
        MasterVolume = Mathf.Clamp01(master);
        MusicVolume = Mathf.Clamp01(music);
        ButtonVolume = Mathf.Clamp01(buttons);
        SfxVolume = Mathf.Clamp01(sfx);
        // Gameplay sources still use the global listener master.
        AudioListener.volume = MasterVolume;
        // Menu sources use explicit master * category gain, so the change
        // reaches the actual playing music source immediately.
        SkyDashMenuAudio.ApplyVolumes();
    }

    public static void PreviewDisplay(bool fullscreen, Vector2Int resolution)
    {
        ApplyDisplay(fullscreen, resolution);
    }

    public static void RestoreDisplay(FullScreenMode mode, Vector2Int resolution)
    {
#if !UNITY_EDITOR
        if (Application.platform == RuntimePlatform.WindowsPlayer)
            Screen.SetResolution(resolution.x, resolution.y, mode);
#endif
    }

    public static void Save(float master, float music, float buttons, float sfx,
        bool fullscreen, Vector2Int resolution)
    {
        PreviewAudio(master, music, buttons, sfx);
        PlayerPrefs.SetFloat(MasterKey, MasterVolume);
        PlayerPrefs.SetFloat(MusicKey, MusicVolume);
        PlayerPrefs.SetFloat(ButtonKey, ButtonVolume);
        PlayerPrefs.SetFloat(SfxKey, SfxVolume);
        PlayerPrefs.SetInt(FullscreenKey, fullscreen ? 1 : 0);
        PlayerPrefs.SetInt(WidthKey, resolution.x);
        PlayerPrefs.SetInt(HeightKey, resolution.y);
        PlayerPrefs.Save();
        ApplyDisplay(fullscreen, resolution);
        Debug.Log($"SETTINGS SAVED | MASTER: {MasterVolume:P0} | MUSIC: {MusicVolume:P0} | " +
            $"BUTTONS: {ButtonVolume:P0} | GAME: {SfxVolume:P0} | " +
            $"{(fullscreen ? "FULLSCREEN" : "WINDOWED")} | {resolution.x}x{resolution.y}");
    }

    private static void ApplyDisplay(bool fullscreen, Vector2Int desired)
    {
        // Never resize the Editor or Multiplayer Play Mode virtual players.
        // The saved display choice is applied in the actual Windows player.
#if !UNITY_EDITOR
        if (Application.platform != RuntimePlatform.WindowsPlayer) return;
        List<Vector2Int> choices = GetResolutions();
        Vector2Int size = choices[ClosestResolutionIndex(choices, desired)];
        Screen.SetResolution(size.x, size.y,
            fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
#endif
    }
}

// Added at runtime by MainMenuController. Uses the existing Settings button,
// Canvas, sprite material, button colors and TMP font. No scene or font edits.
public sealed class SkyDashSettingsMenu : MonoBehaviour
{
    private Button settingsButton;
    private Canvas canvas;
    private GameObject overlay;
    private CanvasGroup mainMenuGroup;
    private float previousAlpha;
    private bool previousInteractable;
    private bool previousBlocksRaycasts;
    private bool opened;
    private TMP_Text textStyle;
    private Slider masterSlider;
    private Slider musicSlider;
    private Slider buttonSlider;
    private Slider sfxSlider;
    private TMP_Text masterPercent;
    private TMP_Text musicPercent;
    private TMP_Text buttonPercent;
    private TMP_Text sfxPercent;
    private TMP_Text displayValue;
    private TMP_Text languageValue;
    private bool savedTurkish;
    private readonly Dictionary<TMP_Text, string> localCaptions = new Dictionary<TMP_Text, string>();
    private TMP_Text resolutionValue;
    private TMP_Text status;
    private Button previousResolution;
    private Button nextResolution;
    private List<Vector2Int> resolutions;
    private bool draftFullscreen;
    private int resolutionIndex;
    private float savedMaster;
    private float savedMusic;
    private float savedButtons;
    private float savedSfx;
    private FullScreenMode savedDisplayMode;
    private Vector2Int savedDisplayResolution;
    private bool displayPreviewed;
    private double lastSfxPreviewAt = -100d;

    public void Initialize()
    {
        if (gameObject.scene.name != "MainMenu" || settingsButton != null) return;

        List<Button> named = new List<Button>();
        List<Button> labeled = new List<Button>();
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
        foreach (Button candidate in root.GetComponentsInChildren<Button>(true))
        {
            if (candidate.gameObject.name == "SettingsButton") named.Add(candidate);
            TMP_Text label = candidate.GetComponentInChildren<TMP_Text>(true);
            if (label != null && (string.Equals(label.text.Trim(), "SETTINGS", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(label.text.Trim(), SkyDashLanguage.Text("SETTINGS"), StringComparison.OrdinalIgnoreCase)))
                labeled.Add(candidate);
        }

        settingsButton = named.Count == 1 ? named[0] : labeled.Count == 1 ? labeled[0] : null;
        if (settingsButton == null)
        {
            Debug.LogWarning("SkyDash: unique SettingsButton or SETTINGS label not found.");
            return;
        }
        canvas = settingsButton.GetComponentInParent<Canvas>(true);
        if (canvas == null) return;
        canvas = canvas.rootCanvas;
        textStyle = settingsButton.GetComponentInChildren<TMP_Text>(true);
        settingsButton.onClick.AddListener(Open);
        settingsButton.interactable = true;
        Debug.Log("SETTINGS MENU READY");
    }

    private void Open()
    {
        if (opened || canvas == null) return;
        if (overlay == null) Build();
        if (overlay == null) return;

        // Capture the committed runtime state before any preview. SAVE replaces
        // this baseline; BACK and ESC restore it without writing preferences.
        savedMaster = SkyDashSettings.MasterVolume;
        savedMusic = SkyDashSettings.MusicVolume;
        savedButtons = SkyDashSettings.ButtonVolume;
        savedSfx = SkyDashSettings.SfxVolume;
        savedTurkish = SkyDashLanguage.IsTurkish;
        savedDisplayMode = Screen.fullScreenMode;
        savedDisplayResolution = new Vector2Int(Screen.width, Screen.height);
        displayPreviewed = false;
        lastSfxPreviewAt = -100d;
        resolutions = SkyDashSettings.GetResolutions();
        resolutionIndex = SkyDashSettings.ClosestResolutionIndex(resolutions,
            SkyDashSettings.PreferredResolution);
        draftFullscreen = SkyDashSettings.Fullscreen;
        masterSlider.SetValueWithoutNotify(Mathf.RoundToInt(SkyDashSettings.MasterVolume * 100f));
        musicSlider.SetValueWithoutNotify(Mathf.RoundToInt(SkyDashSettings.MusicVolume * 100f));
        buttonSlider.SetValueWithoutNotify(Mathf.RoundToInt(SkyDashSettings.ButtonVolume * 100f));
        sfxSlider.SetValueWithoutNotify(Mathf.RoundToInt(SkyDashSettings.SfxVolume * 100f));
        RefreshCaptions();
        RefreshLabels();
#if UNITY_EDITOR
        status.text = SkyDashLanguage.Text("DISPLAY SETTINGS APPLY IN WINDOWS BUILD");
#else
        status.text = SkyDashLanguage.Text("CHANGES PREVIEW LIVE");
#endif

        ClearSelection();
        // Hide only the existing menu container, not the Canvas or controller.
        Transform menuContainer = FindMenuContainer();
        if (menuContainer != null)
        {
            mainMenuGroup = menuContainer.GetComponent<CanvasGroup>();
            if (mainMenuGroup == null) mainMenuGroup = menuContainer.gameObject.AddComponent<CanvasGroup>();
            previousAlpha = mainMenuGroup.alpha;
            previousInteractable = mainMenuGroup.interactable;
            previousBlocksRaycasts = mainMenuGroup.blocksRaycasts;
            mainMenuGroup.alpha = 0f;
            mainMenuGroup.interactable = false;
            mainMenuGroup.blocksRaycasts = false;
        }

        opened = true;
        overlay.transform.SetAsLastSibling();
        overlay.SetActive(true);
    }

    private Transform FindMenuContainer()
    {
        for (Transform node = settingsButton.transform.parent;
             node != null && node != canvas.transform; node = node.parent)
        {
            if (node.GetComponentsInChildren<Button>(true).Length >= 3)
                return node;
        }
        return null;
    }

    private void Update()
    {
        if (!opened) return;
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Close();
#else
        if (Input.GetKeyDown(KeyCode.Escape)) Close();
#endif
    }

    private void RefreshCaptions()
    {
        foreach (var entry in localCaptions)
            if (entry.Key != null) entry.Key.text = SkyDashLanguage.Text(entry.Value);
    }

    private void ChangeLanguage()
    {
        if (!opened) return;
        SkyDashLanguage.Preview(!SkyDashLanguage.IsTurkish);
        RefreshCaptions();
        RefreshLabels();
        ShowUnsaved();
    }

    private void ShowUnsaved()
    {
#if UNITY_EDITOR
        status.text = SkyDashLanguage.Text("UNSAVED | DISPLAY IN WINDOWS BUILD");
#else
        status.text = SkyDashLanguage.Text("UNSAVED CHANGES");
#endif
    }

    private enum AudioPreview { None, Buttons, Gameplay }

    private void PreviewAudio(AudioPreview sample)
    {
        if (!opened) return;
        SkyDashSettings.PreviewAudio(masterSlider.value / 100f, musicSlider.value / 100f,
            buttonSlider.value / 100f, sfxSlider.value / 100f);
        RefreshLabels();
        ShowUnsaved();
        if (sample == AudioPreview.None) return;
        // Each category auditions its own sound, with a short throttle.
        double now = Time.realtimeSinceStartupAsDouble;
        if (now - lastSfxPreviewAt >= 0.22d)
        {
            lastSfxPreviewAt = now;
            if (sample == AudioPreview.Buttons) SkyDashMenuAudio.PlayClick();
            else SkyDashMenuAudio.PlayGameplayPreview();
        }
    }

    private void PreviewDisplay()
    {
        if (!opened) return;
        displayPreviewed = true;
        SkyDashSettings.PreviewDisplay(draftFullscreen, resolutions[resolutionIndex]);
        RefreshLabels();
        ShowUnsaved();
    }

    private void Save()
    {
        if (!opened) return;
        Vector2Int resolution = resolutions[resolutionIndex];
        SkyDashSettings.Save(masterSlider.value / 100f, musicSlider.value / 100f,
            buttonSlider.value / 100f, sfxSlider.value / 100f, draftFullscreen, resolution);
        SkyDashLanguage.Save();
        savedTurkish = SkyDashLanguage.IsTurkish;

        // SetResolution is deferred until frame end, so record the requested
        // committed values rather than reading the possibly old Screen size.
        savedMaster = SkyDashSettings.MasterVolume;
        savedMusic = SkyDashSettings.MusicVolume;
        savedButtons = SkyDashSettings.ButtonVolume;
        savedSfx = SkyDashSettings.SfxVolume;
        savedDisplayMode = draftFullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
        savedDisplayResolution = resolution;
        displayPreviewed = false;
#if UNITY_EDITOR
        status.text = SkyDashLanguage.Text("SAVED | DISPLAY IN WINDOWS BUILD");
#else
        status.text = SkyDashLanguage.Text("SETTINGS SAVED");
#endif
    }

    private void SaveAndBack()
    {
        if (!opened) return;
        Save();
        Close();
    }

    private void Close()
    {
        if (!opened) return;
        opened = false;
        SkyDashSettings.PreviewAudio(savedMaster, savedMusic, savedButtons, savedSfx);
        SkyDashLanguage.Preview(savedTurkish);
        if (displayPreviewed)
        {
            SkyDashSettings.RestoreDisplay(savedDisplayMode, savedDisplayResolution);
            displayPreviewed = false;
        }
        ClearSelection();
        if (overlay != null) overlay.SetActive(false);
        if (mainMenuGroup != null)
        {
            mainMenuGroup.alpha = previousAlpha;
            mainMenuGroup.interactable = previousInteractable;
            mainMenuGroup.blocksRaycasts = previousBlocksRaycasts;
            mainMenuGroup = null;
        }
    }

    private void OnDisable() { Close(); }

    private void OnDestroy()
    {
        if (settingsButton != null) settingsButton.onClick.RemoveListener(Open);
        Close();
        if (overlay != null) Destroy(overlay);
    }

    private void RefreshLabels()
    {
        masterPercent.text = $"{masterSlider.value:0}%";
        musicPercent.text = $"{musicSlider.value:0}%";
        buttonPercent.text = $"{buttonSlider.value:0}%";
        sfxPercent.text = $"{sfxSlider.value:0}%";
        displayValue.text = SkyDashLanguage.Text(draftFullscreen ? "FULLSCREEN" : "WINDOWED");
        languageValue.text = SkyDashLanguage.IsTurkish ? "T\u00DCRK\u00C7E" : "ENGLISH";
        Vector2Int size = resolutions[resolutionIndex];
        resolutionValue.text = $"{size.x} x {size.y}";
        previousResolution.interactable = resolutionIndex > 0;
        nextResolution.interactable = resolutionIndex < resolutions.Count - 1;
    }

    private void ChangeResolution(int delta)
    {
        int next = Mathf.Clamp(resolutionIndex + delta, 0, resolutions.Count - 1);
        if (next == resolutionIndex) return;
        resolutionIndex = next;
        PreviewDisplay();
    }

    private void Build()
    {
        Image cover = ImageAt("SkyDashSettingsPanel", canvas.transform,
            Vector2.zero, Vector2.one, new Color(0.02f, 0.09f, 0.13f, 0.48f));
        cover.raycastTarget = true;
        overlay = cover.gameObject;
        overlay.SetActive(false);

        Image card = ImageAt("SettingsCard", cover.transform,
            new Vector2(0.22f, 0.025f), new Vector2(0.78f, 0.975f),
            new Color(0.14f, 0.26f, 0.30f, 0.96f));
        Transform panel = card.transform;
        LabelAt(panel, "SETTINGS", 0.08f, 0.88f, 0.92f, 0.98f, 1.45f);

        masterSlider = AudioRow(panel, "MasterVolume", "MASTER VOLUME", 0.80f, 0.87f, out masterPercent);
        musicSlider = AudioRow(panel, "MusicVolume", "MUSIC VOLUME", 0.71f, 0.78f, out musicPercent);
        buttonSlider = AudioRow(panel, "ButtonVolume", "BUTTON SOUNDS", 0.62f, 0.69f, out buttonPercent);
        sfxSlider = AudioRow(panel, "SfxVolume", "GAME SOUNDS", 0.53f, 0.60f, out sfxPercent);
        masterSlider.onValueChanged.AddListener(_ => PreviewAudio(AudioPreview.None));
        musicSlider.onValueChanged.AddListener(_ => PreviewAudio(AudioPreview.None));
        buttonSlider.onValueChanged.AddListener(_ => PreviewAudio(AudioPreview.Buttons));
        sfxSlider.onValueChanged.AddListener(_ => PreviewAudio(AudioPreview.Gameplay));

        LabelAt(panel, "LANGUAGE", 0.08f, 0.42f, 0.45f, 0.50f, 0.78f, TextAlignmentOptions.Left);
        ButtonAt(panel, "Language", "ENGLISH", 0.48f, 0.42f, 0.92f, 0.50f,
            out languageValue, ChangeLanguage);

        LabelAt(panel, "DISPLAY MODE", 0.08f, 0.32f, 0.45f, 0.40f, 0.78f, TextAlignmentOptions.Left);
        ButtonAt(panel, "DisplayMode", "WINDOWED", 0.48f, 0.32f, 0.92f, 0.40f,
            out displayValue, () => { draftFullscreen = !draftFullscreen; PreviewDisplay(); });

        LabelAt(panel, "RESOLUTION", 0.08f, 0.22f, 0.45f, 0.30f, 0.78f, TextAlignmentOptions.Left);
        previousResolution = ButtonAt(panel, "PreviousResolution", "<", 0.48f, 0.22f, 0.57f, 0.30f,
            out _, () => ChangeResolution(-1));
        resolutionValue = LabelAt(panel, "1920 x 1080", 0.57f, 0.22f, 0.83f, 0.30f, 0.78f);
        nextResolution = ButtonAt(panel, "NextResolution", ">", 0.83f, 0.22f, 0.92f, 0.30f,
            out _, () => ChangeResolution(1));

        status = LabelAt(panel, "CHANGES PREVIEW LIVE", 0.08f, 0.16f, 0.92f, 0.21f, 0.57f);
        ButtonAt(panel, "CancelSettings", "BACK", 0.08f, 0.04f, 0.31f, 0.13f, out _, Close);
        ButtonAt(panel, "SaveSettings", "SAVE", 0.34f, 0.04f, 0.57f, 0.13f, out _, Save);
        ButtonAt(panel, "SaveAndBackSettings", "SAVE & BACK", 0.60f, 0.04f, 0.92f, 0.13f,
            out _, SaveAndBack);
    }

    private Slider AudioRow(Transform parent, string name, string caption,
        float minY, float maxY, out TMP_Text percent)
    {
        LabelAt(parent, caption, 0.08f, minY, 0.40f, maxY, 0.76f, TextAlignmentOptions.Left);
        percent = LabelAt(parent, "100%", 0.82f, minY, 0.92f, maxY, 0.76f);
        return SliderAt(parent, name, 0.43f, 0.80f, minY + 0.009f, maxY - 0.009f);
    }

    private Slider SliderAt(Transform parent, string name, float minX, float maxX, float minY, float maxY)
    {
        RectTransform root = RectAt(name, parent, new Vector2(minX, minY), new Vector2(maxX, maxY));
        Slider slider = root.gameObject.AddComponent<Slider>();

        Image track = ImageAt("Track", root, new Vector2(0f, 0.28f),
            new Vector2(1f, 0.72f), new Color(0.06f, 0.13f, 0.16f, 1f));
        track.raycastTarget = true;

        RectTransform fillArea = RectAt("FillArea", root, new Vector2(0f, 0.28f), new Vector2(1f, 0.72f));
        Image fill = ImageAt("Fill", fillArea, Vector2.zero, Vector2.one, new Color(0.06f, 0.67f, 0.30f, 1f));
        fill.raycastTarget = false;
        RectTransform slideArea = RectAt("HandleArea", root, Vector2.zero, Vector2.one);
        float handleWidth = Mathf.Clamp((textStyle != null ? textStyle.fontSize : 48f) * 0.42f, 14f, 40f);
        slideArea.offsetMin = new Vector2(handleWidth * 0.5f, 0f);
        slideArea.offsetMax = new Vector2(-handleWidth * 0.5f, 0f);

        Image handle = ImageAt("Handle", slideArea, new Vector2(0f, 0f),
            new Vector2(0f, 1f), Color.white);
        handle.rectTransform.sizeDelta = new Vector2(handleWidth, 0f);
        handle.raycastTarget = true;

        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = 0f;
        slider.maxValue = 100f;
        slider.wholeNumbers = true;
        slider.SetValueWithoutNotify(100f);
        Navigation nav = slider.navigation;
        nav.mode = Navigation.Mode.None;
        slider.navigation = nav;
        return slider;
    }

    private Button ButtonAt(Transform parent, string name, string caption,
        float minX, float minY, float maxX, float maxY, out TMP_Text label,
        UnityEngine.Events.UnityAction action)
    {
        Image image = ImageAt(name, parent, new Vector2(minX, minY),
            new Vector2(maxX, maxY), new Color(0.06f, 0.65f, 0.27f, 1f));
        Image source = settingsButton.targetGraphic as Image;
        if (source == null) source = settingsButton.GetComponent<Image>();
        if (source != null)
        {
            image.sprite = source.sprite;
            image.type = source.type;
            image.color = source.color;
            image.material = source.material;
            image.preserveAspect = source.preserveAspect;
            image.fillCenter = source.fillCenter;
            image.pixelsPerUnitMultiplier = source.pixelsPerUnitMultiplier;
        }
        image.raycastTarget = true;
        Button button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.colors = settingsButton.colors;
        button.spriteState = settingsButton.spriteState;
        button.transition = settingsButton.transition == Selectable.Transition.SpriteSwap
            ? Selectable.Transition.SpriteSwap : Selectable.Transition.ColorTint;
        Navigation nav = button.navigation;
        nav.mode = Navigation.Mode.None;
        button.navigation = nav;
        button.onClick.AddListener(action);
        SkyDashMenuAudio.BindButton(button);
        label = LabelAt(image.transform, caption, 0.05f, 0.06f, 0.95f, 0.94f, 0.83f);
        return button;
    }

    private TMP_Text LabelAt(Transform parent, string caption,
        float minX, float minY, float maxX, float maxY, float sizeMultiplier,
        TextAlignmentOptions alignment = TextAlignmentOptions.Center)
    {
        RectTransform rect = RectAt("Text", parent, new Vector2(minX, minY), new Vector2(maxX, maxY));
        TextMeshProUGUI label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        if (textStyle != null)
        {
            label.font = textStyle.font;
            label.fontSharedMaterial = textStyle.fontSharedMaterial;
            label.fontStyle = textStyle.fontStyle;
            label.color = textStyle.color;
            label.characterSpacing = textStyle.characterSpacing;
        }
        else label.color = Color.white;

        float size = Mathf.Max(12f, (textStyle != null ? textStyle.fontSize : 48f) * sizeMultiplier);
        label.fontSizeMin = 8f;
        label.fontSizeMax = size;
        label.fontSize = size;
        label.enableAutoSizing = true;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.alignment = alignment;
        label.raycastTarget = false;
        label.richText = false;
        SkyDashLanguage.AttachFallback(label);
        localCaptions[label] = caption;
        label.text = SkyDashLanguage.Text(caption);
        return label;
    }

    private static RectTransform RectAt(string name, Transform parent, Vector2 min, Vector2 max)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        return rect;
    }

    private static Image ImageAt(string name, Transform parent, Vector2 min, Vector2 max, Color color)
    {
        RectTransform rect = RectAt(name, parent, min, max);
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static void ClearSelection()
    {
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(null);
    }
}
