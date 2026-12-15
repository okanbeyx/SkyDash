using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
public sealed class MainMenuController : MonoBehaviour
{
    [SerializeField] private Button multiplayerButton;
    private bool loading;

    private void Start()
    {
        if (gameObject.scene.name == "MainMenu")
        {
            var settingsMenu = GetComponent<SkyDashSettingsMenu>();
            if (settingsMenu == null) settingsMenu = gameObject.AddComponent<SkyDashSettingsMenu>();
            settingsMenu.Initialize();
        }

        if (multiplayerButton == null)
        {
            // Find the existing named button in this scene only, including inactive
            // menu panels. If ambiguous, use an explicit Inspector assignment.
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            foreach (Button candidate in root.GetComponentsInChildren<Button>(true))
            {
                if (candidate.gameObject.name != "MultiplayerButton") continue;
                if (multiplayerButton != null)
                {
                    multiplayerButton = null;
                    Debug.LogWarning("SkyDash: assign the exact MULTIPLAYER button to MainMenuController.");
                    return;
                }
                multiplayerButton = candidate;
            }
        }

        if (multiplayerButton != null)
            multiplayerButton.onClick.AddListener(Multiplayer);
        else
            Debug.LogWarning("SkyDash: assign the MULTIPLAYER button to MainMenuController.");
    }

    private void OnDestroy()
    {
        if (multiplayerButton != null)
            multiplayerButton.onClick.RemoveListener(Multiplayer);
    }

    public void Multiplayer()
    {
        if (loading) return;
        if (!Application.CanStreamedLevelBeLoaded("OnlineLobby"))
        {
            Debug.LogError("Add OnlineLobby scene to Build Profiles.");
            return;
        }
        loading = true;
        Time.timeScale = 1f;
        SceneManager.LoadSceneAsync("OnlineLobby");
    }

    public void SinglePlayer()
    {
        if (loading) return;
        loading = true;
        Time.timeScale = 1f;
        SceneManager.LoadSceneAsync("Game");
    }
    public void ExitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
