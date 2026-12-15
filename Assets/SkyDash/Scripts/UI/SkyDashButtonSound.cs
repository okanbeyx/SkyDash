using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Attached once to an existing Button. Disabled/non-interactable buttons
// are silent; actual onClick events (not raw mouse-down) play the click sound.
[DisallowMultipleComponent]
[RequireComponent(typeof(Button))]
public sealed class SkyDashButtonSound : MonoBehaviour, IPointerEnterHandler
{
    private Button button;

    private void Awake()
    {
        button = GetComponent<Button>();
    }

    private void OnEnable()
    {
        if (button == null) button = GetComponent<Button>();
        button.onClick.AddListener(SkyDashMenuAudio.PlayClick);
    }

    private void OnDisable()
    {
        if (button != null)
            button.onClick.RemoveListener(SkyDashMenuAudio.PlayClick);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (button != null && button.isActiveAndEnabled && button.IsInteractable())
            SkyDashMenuAudio.PlayHover();
    }
}
