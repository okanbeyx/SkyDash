using System.Collections;
using System.Collections.Generic;
using TMPro;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

// Cosmetic layer only. Physics, ownership and scores remain separate.
[DisallowMultipleComponent]
[RequireComponent(typeof(OnlineBirdController))]
public sealed class OnlineBirdPresentation : NetworkBehaviour
{
    private const string NameKey = "displayName";
    private const float LabelGap = 0.44f;
    private static readonly Color32[] Palette =
    {
        new Color32(255, 255, 255, 255), // original pink
        new Color32(100, 215, 255, 255), // blue
        new Color32(105, 255, 140, 255), // green
        new Color32(255, 235,  90, 255), // yellow
        new Color32(180, 130, 255, 255), // violet
        new Color32(255, 155,  65, 255), // orange
        new Color32( 65, 255, 205, 255), // aqua
        new Color32(255,  95,  95, 255)  // red
    };

    [SerializeField, Range(0.2f, 0.9f)] private float remoteOpacity = 0.55f;
    [SerializeField] private TMP_FontAsset nameFont;
    [SerializeField, Min(0.5f)] private float nameFontSize = 3.5f;

    private readonly NetworkVariable<int> colorSlot = new NetworkVariable<int>(
        -1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<FixedString64Bytes> displayName =
        new NetworkVariable<FixedString64Bytes>(default,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private static readonly List<OnlineBirdPresentation> ActiveBirds = new List<OnlineBirdPresentation>(8);
    private static readonly List<OnlineBirdPresentation> VisibleLabels = new List<OnlineBirdPresentation>(8);
    private static int layoutFrame = -1;

    private OnlineBirdController controller;
    private SpriteRenderer[] sprites;
    private bool[] initialEnabled;
    private Color[] initialColors;
    private int[] initialOrders;
    private SortingGroup sortingGroup;
    private int initialGroupOrder;
    private TextMeshPro nameLabel;
    private Coroutine submitRoutine;

    private bool appearanceInitialized;
    private bool lastAlive;
    private bool lastVisible;
    private bool lastOwner;
    private int lastSlot;
    private FixedString64Bytes lastName;
    private Vector3 nameAnchor;
    private float layoutY;

    public string DisplayName
    {
        get
        {
            var value = displayName.Value;
            return value.Length > 0 ? value.ToString() :
                colorSlot.Value >= 0 ? $"PLAYER {colorSlot.Value + 1}" : "PLAYER";
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPresentation()
    {
        ActiveBirds.Clear();
        VisibleLabels.Clear();
        layoutFrame = -1;
    }

    private void Awake()
    {
        controller = GetComponent<OnlineBirdController>();
        sprites = GetComponentsInChildren<SpriteRenderer>(true);
        initialEnabled = new bool[sprites.Length];
        initialColors = new Color[sprites.Length];
        initialOrders = new int[sprites.Length];

        for (int i = 0; i < sprites.Length; i++)
        {
            initialEnabled[i] = sprites[i].enabled;
            initialColors[i] = sprites[i].color;
            initialOrders[i] = sprites[i].sortingOrder;
        }

        sortingGroup = GetComponent<SortingGroup>();
        if (sortingGroup != null)
            initialGroupOrder = sortingGroup.sortingOrder;
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            // The roster is already locked and fully connected before spawning.
            // Rank by client ID, rather than using ID modulo 8.
            int slot = 0;
            foreach (ulong id in NetworkManager.ConnectedClientsIds)
                if (id < OwnerClientId) slot++;

            colorSlot.Value = Mathf.Clamp(slot, 0, Palette.Length - 1);
        }

        if (!IsClient) return;

        appearanceInitialized = false;
        CreateNameLabel();
        if (!ActiveBirds.Contains(this)) ActiveBirds.Add(this);
        RefreshAppearance();

        if (IsOwner)
            submitRoutine = StartCoroutine(SubmitLocalNameNextFrame());
    }

    public override void OnNetworkDespawn()
    {
        if (submitRoutine != null)
        {
            StopCoroutine(submitRoutine);
            submitRoutine = null;
        }

        ActiveBirds.Remove(this);
        VisibleLabels.Remove(this);

        if (nameLabel != null)
        {
            Destroy(nameLabel.gameObject);
            nameLabel = null;
        }

        for (int i = 0; i < sprites.Length; i++)
        {
            if (sprites[i] == null) continue;
            sprites[i].enabled = initialEnabled[i];
            sprites[i].color = initialColors[i];
            sprites[i].sortingOrder = initialOrders[i];
        }

        if (sortingGroup != null)
            sortingGroup.sortingOrder = initialGroupOrder;

        appearanceInitialized = false;
    }

    private IEnumerator SubmitLocalNameNextFrame()
    {
        yield return null;
        submitRoutine = null;
        if (!IsSpawned || !IsOwner) yield break;

        var session = OnlineSessionManager.CurrentMatchSession;
        var player = session?.CurrentPlayer;
        if (player?.Properties == null ||
            !player.Properties.TryGetValue(NameKey, out var property))
        {
            Debug.LogWarning("ONLINE NAME | Lobby name unavailable; using player number.");
            yield break;
        }

        string value = property?.Value?.Trim();
        if (IsValidName(value))
            SubmitNameRpc(new FixedString64Bytes(value));
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void SubmitNameRpc(FixedString64Bytes proposedName, RpcParams rpcParams = default)
    {
        if (!IsServer || !IsSpawned ||
            rpcParams.Receive.SenderClientId != OwnerClientId ||
            displayName.Value.Length != 0)
            return;

        string value = proposedName.ToString().Trim();
        if (!IsValidName(value) || !IsKnownLobbyName(value)) return;

        // Names are cosmetic only. Netcode ownership identifies the actual player.
        displayName.Value = new FixedString64Bytes(value);
        Debug.Log($"ONLINE NAME ASSIGNED | CLIENT: {OwnerClientId} | NAME: {value}");
    }

    private static bool IsKnownLobbyName(string value)
    {
        var session = OnlineSessionManager.CurrentMatchSession;
        if (session == null) return false;

        foreach (var player in session.Players)
        {
            if (player?.Properties == null ||
                !player.Properties.TryGetValue(NameKey, out var property))
                continue;
            if (string.Equals(property?.Value?.Trim(), value, System.StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static bool IsValidName(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length < 2 || value.Length > 16)
            return false;

        bool hasLetterOrDigit = false;
        foreach (char c in value)
        {
            if (char.IsLetterOrDigit(c)) hasLetterOrDigit = true;
            else if (c != ' ' && c != '_' && c != '-') return false;
        }
        return hasLetterOrDigit;
    }

    private void CreateNameLabel()
    {
        TMP_FontAsset font = nameFont != null ? nameFont : TMP_Settings.defaultFontAsset;
        if (font == null)
        {
            Debug.LogWarning("ONLINE NAME | No TMP font assigned.", this);
            return;
        }

        var labelObject = new GameObject("OnlineNameplate", typeof(RectTransform), typeof(TextMeshPro));
        labelObject.transform.SetParent(transform, false);
        nameLabel = labelObject.GetComponent<TextMeshPro>();
        nameLabel.font = font;
        nameLabel.fontSize = nameFontSize;
        nameLabel.alignment = TextAlignmentOptions.Center;
        nameLabel.richText = false;
        nameLabel.enableAutoSizing = false;
        nameLabel.overflowMode = TextOverflowModes.Overflow;
        nameLabel.outlineColor = new Color32(245, 252, 255, 255);
        nameLabel.outlineWidth = 0.12f;

        // The bird root is intentionally scaled to 0.12, so compensate for its scale.
        Vector3 scale = transform.lossyScale;
        nameLabel.rectTransform.localScale = new Vector3(
            1f / Mathf.Max(Mathf.Abs(scale.x), 0.001f),
            1f / Mathf.Max(Mathf.Abs(scale.y), 0.001f),
            1f / Mathf.Max(Mathf.Abs(scale.z), 0.001f));
        nameLabel.rectTransform.sizeDelta = new Vector2(4f, 0.6f);
        nameLabel.rectTransform.localRotation = Quaternion.identity;

        if (sprites.Length > 0 && sprites[0] != null)
            nameLabel.sortingLayerID = sprites[0].sortingLayerID;
        nameLabel.sortingOrder = 200;
    }

    private void LateUpdate()
    {
        if (!IsSpawned || !IsClient || layoutFrame == Time.frameCount) return;
        layoutFrame = Time.frameCount;

        // Update all birds once per rendered frame. No per-frame allocations.
        VisibleLabels.Clear();
        foreach (var bird in ActiveBirds)
        {
            if (bird == null || !bird.IsSpawned) continue;

            bird.RefreshAppearance();
            if (bird.controller.IsAlive && bird.nameLabel != null)
            {
                bird.CalculateNameAnchor();
                VisibleLabels.Add(bird);
            }
        }

        LayoutNameLabels();
    }

    private void RefreshAppearance()
    {
        bool alive = controller.IsAlive;
        bool visible = alive || controller.IsHitAnimationVisible;
        bool owner = IsOwner;
        int slot = colorSlot.Value;
        FixedString64Bytes shownName = displayName.Value;

        if (appearanceInitialized && alive == lastAlive && visible == lastVisible && owner == lastOwner &&
            slot == lastSlot && shownName.Equals(lastName))
            return;

        appearanceInitialized = true;
        lastAlive = alive;
        lastVisible = visible;
        lastOwner = owner;
        lastSlot = slot;
        lastName = shownName;

        int index = Mathf.Clamp(slot, 0, Palette.Length - 1);
        Color tint = Palette[index];
        tint.a = owner ? 1f : remoteOpacity;
        int orderOffset = owner ? 100 : index + 1;

        if (sortingGroup != null)
            sortingGroup.sortingOrder = initialGroupOrder + orderOffset;

        for (int i = 0; i < sprites.Length; i++)
        {
            if (sprites[i] == null) continue;
            sprites[i].color = initialColors[i] * tint;
            if (sortingGroup == null)
                sprites[i].sortingOrder = initialOrders[i] + orderOffset;
            sprites[i].enabled = visible && initialEnabled[i];
        }

        if (nameLabel == null) return;

        string name = shownName.Length > 0 ? shownName.ToString()
            : slot >= 0 ? $"{SkyDashLanguage.Text("PLAYER")} {slot + 1}" : SkyDashLanguage.Text("PLAYER");

        nameLabel.text = owner ? name + " (" + SkyDashLanguage.Text("YOU") + ")" : name;
        // Keep labels fully opaque and dark against the pale sky.
        // Palette and ghost opacity apply only to the bird sprites.
        nameLabel.color = new Color32(15, 35, 50, 255);
        nameLabel.enabled = alive;
    }

    private void CalculateNameAnchor()
    {
        Vector3 point = transform.position;
        float top = point.y + 0.3f;
        bool found = false;
        Bounds bounds = default;

        foreach (SpriteRenderer sprite in sprites)
        {
            if (sprite == null || !sprite.enabled ||
                !sprite.gameObject.activeInHierarchy || sprite.sprite == null)
                continue;

            if (!found) { bounds = sprite.bounds; found = true; }
            else bounds.Encapsulate(sprite.bounds);
        }

        if (found)
        {
            point.x = bounds.center.x;
            point.z = bounds.center.z;
            top = bounds.max.y;
        }

        point.y = top + 0.25f;
        nameAnchor = point;
    }

    private static void LayoutNameLabels()
    {
        // Stack labels vertically only where their desired Y positions overlap.
        // No change is ever made to the actual bird positions or colliders.
        VisibleLabels.Sort(CompareAnchors);
        Camera camera = Camera.main;
        bool limit = camera != null && camera.orthographic;
        float top = limit ? camera.transform.position.y + camera.orthographicSize - 0.26f : float.PositiveInfinity;
        float bottom = limit ? camera.transform.position.y - camera.orthographicSize + 0.26f : float.NegativeInfinity;

        float previous = float.NegativeInfinity;
        foreach (var bird in VisibleLabels)
        {
            bird.layoutY = Mathf.Max(bottom, Mathf.Max(bird.nameAnchor.y, previous + LabelGap));
            previous = bird.layoutY;
        }

        // Move only the crowded top labels down if they reach the screen edge.
        float next = top + LabelGap;
        for (int i = VisibleLabels.Count - 1; i >= 0; i--)
        {
            var bird = VisibleLabels[i];
            bird.layoutY = Mathf.Min(bird.layoutY, next - LabelGap);
            next = bird.layoutY;
        }

        foreach (var bird in VisibleLabels)
        {
            Vector3 position = bird.nameAnchor;
            position.y = bird.layoutY;
            bird.nameLabel.rectTransform.position = position;
        }
    }

    private static int CompareAnchors(OnlineBirdPresentation a, OnlineBirdPresentation b)
    {
        int comparison = a.nameAnchor.y.CompareTo(b.nameAnchor.y);
        if (comparison != 0) return comparison;
        return a.OwnerClientId.CompareTo(b.OwnerClientId);
    }
}
