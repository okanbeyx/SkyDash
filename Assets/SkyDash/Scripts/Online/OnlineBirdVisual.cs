using UnityEngine;
using UnityEngine.Rendering;

// Visual-only animation. Attach to OnlinePlayer/Visual, never the physics root.
// OnlineBirdPresentation still owns tint, transparency, nameplate and visibility.
[DefaultExecutionOrder(1000)]
[DisallowMultipleComponent]
[RequireComponent(typeof(SpriteRenderer))]
public sealed class OnlineBirdVisual : MonoBehaviour
{
    [Header("Use the same sprites as the offline BirdVisual")]
    [SerializeField] private Sprite wingUp;
    [SerializeField] private Sprite wingDown;
    [SerializeField, Range(1f, 30f)] private float animationFPS = 10f;

    [Header("Flight tilt")]
    [SerializeField, Min(0f)] private float tiltPerVelocity = 6f;
    [SerializeField, Range(0f, 90f)] private float maxUpAngle = 25f;
    [SerializeField, Range(0f, 90f)] private float maxDownAngle = 65f;
    [SerializeField, Min(0.1f)] private float tiltResponsiveness = 10f;

    [Header("Hit animation - use the offline cry / hit sprites")]
    [SerializeField] private Sprite hitFrame1;
    [SerializeField] private Sprite hitFrame2;
    [SerializeField, Range(1f, 20f)] private float hitAnimationFPS = 8f;

    private SpriteRenderer spriteRenderer;
    private OnlineBirdController bird;
    private Rigidbody2D body;
    private Quaternion baseRotation;
    private Transform baseParent;
    private Vector3 baseLocalPosition;
    private Vector3 baseLocalScale;
    private bool hasFlightVisualSample;
    private Vector3 lastFlightVisualCenter;
    private bool impactPinned;
    private Vector3 frozenVisualCenter;
    private Camera impactCamera;
    private Vector3 impactScreenPoint;
    private float maxWorldDrift;
    private float maxScreenDrift;
    private int baseSortingLayer;
    private int baseSortingOrder;

    private float previousY;
    private float filteredVelocity;
    private float visualAngle;
    private bool hasPositionSample;

    private void Awake()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();
        bird = GetComponentInParent<OnlineBirdController>();
        baseRotation = transform.localRotation;
        baseParent = transform.parent;
        baseLocalPosition = transform.localPosition;
        baseLocalScale = transform.localScale;

        if (bird == null || bird.transform == transform)
        {
            Debug.LogError("ONLINE BIRD VISUAL | Attach to a Visual child of OnlinePlayer.", this);
            enabled = false;
            return;
        }

        body = bird.GetComponent<Rigidbody2D>();
        if (body == null)
        {
            Debug.LogError("ONLINE BIRD VISUAL | Player Rigidbody2D missing.", this);
            enabled = false;
            return;
        }

        if (wingUp == null || wingDown == null)
            Debug.LogWarning("ONLINE BIRD VISUAL | Assign both wing sprites in Inspector.", this);
    }

    private void OnEnable()
    {
        hasPositionSample = false;
        hasFlightVisualSample = false;
        filteredVelocity = 0f;
        visualAngle = 0f;

        if (impactPinned) RestoreAfterHit();
        if (spriteRenderer != null && !impactPinned)
        {
            transform.localPosition = baseLocalPosition;
            transform.localRotation = baseRotation;
        }
    }

    private void UpdateFrozenImpactVisual(Sprite hitSprite)
    {
        if (!impactPinned)
        {
            // Offline BirdVisual retains its last flight angle when hit. Keep
            // that angle here as well: resetting it would visibly snap the bird.
            // Capture the flying sprite center BEFORE changing to a cry sprite,
            // and translate it to the confirmed collision pose. This preserves
            // the visual's offset while avoiding a sprite/pivot transition jump.
            Vector3 flightCenter = spriteRenderer.bounds.center;
            frozenVisualCenter = flightCenter + (bird.ImpactPosition - bird.transform.position);
            Quaternion collisionRotation = transform.rotation;

            baseSortingLayer = spriteRenderer.sortingLayerID;
            baseSortingOrder = spriteRenderer.sortingOrder;
            var group = bird.GetComponent<SortingGroup>();
            transform.SetParent(null, true);
            if (group != null && group.isActiveAndEnabled)
            {
                spriteRenderer.sortingLayerID = group.sortingLayerID;
                spriteRenderer.sortingOrder = group.sortingOrder;
            }

            // SetParent(true) retains world pose; never straighten the bird at
            // elimination. Align even the FIRST hit frame to the pre-swap center.
            transform.rotation = collisionRotation;
            if (hitSprite != null) spriteRenderer.sprite = hitSprite;
            transform.position += frozenVisualCenter - spriteRenderer.bounds.center;

            impactCamera = Camera.main;
            impactScreenPoint = impactCamera != null
                ? impactCamera.WorldToScreenPoint(frozenVisualCenter) : Vector3.zero;
            maxWorldDrift = 0f;
            maxScreenDrift = 0f;
            impactPinned = true;
            Debug.Log($"ONLINE HIT VISUAL PIN | CLIENT: {bird.OwnerClientId} | CENTER: {frozenVisualCenter:F4} | SCREEN: {impactScreenPoint:F2}");
            Vector3 transitionError = spriteRenderer.bounds.center - frozenVisualCenter;
            if (impactCamera != null && hasFlightVisualSample)
            {
                Vector3 previousScreen = impactCamera.WorldToScreenPoint(lastFlightVisualCenter);
                Vector3 firstHitScreen = impactCamera.WorldToScreenPoint(spriteRenderer.bounds.center);
                Debug.Log($"ONLINE HIT TRANSITION | CLIENT: {bird.OwnerClientId} | LAST FLIGHT: {previousScreen:F3} | FIRST HIT: {firstHitScreen:F3} | DX: {firstHitScreen.x - previousScreen.x:F3}px | DY: {firstHitScreen.y - previousScreen.y:F3}px | ALIGN ERROR: {transitionError.magnitude:F6} | TILT: {collisionRotation.eulerAngles.z:F2}");
            }
            else
            {
                Debug.Log($"ONLINE HIT TRANSITION | CLIENT: {bird.OwnerClientId} | ALIGN ERROR: {transitionError.magnitude:F6} | TILT: {collisionRotation.eulerAngles.z:F2}");
            }
        }
        else
        {
            if (hitSprite != null && spriteRenderer.sprite != hitSprite)
                spriteRenderer.sprite = hitSprite;

            // The two cry sprites can have different pivots/extents. Keep the
            // rendered center fixed too, not merely the transform position.
            transform.position += frozenVisualCenter - spriteRenderer.bounds.center;
        }

        Vector3 center = spriteRenderer.bounds.center;
        maxWorldDrift = Mathf.Max(maxWorldDrift, (center - frozenVisualCenter).magnitude);
        if (impactCamera != null)
        {
            Vector3 screen = impactCamera.WorldToScreenPoint(center);
            float drift = new Vector2(screen.x - impactScreenPoint.x,
                screen.y - impactScreenPoint.y).magnitude;
            maxScreenDrift = Mathf.Max(maxScreenDrift, drift);
        }
    }

    public void RestoreAfterHit()
    {
        if (!impactPinned) return;
        if (bird != null)
        {
            string screenDrift = impactCamera != null ? $"{maxScreenDrift:F3}px" : "NO CAMERA";
            Debug.Log($"ONLINE HIT VISUAL DRIFT | CLIENT: {bird.OwnerClientId} | MAX WORLD: {maxWorldDrift:F6} | MAX SCREEN: {screenDrift}");
        }

        if (baseParent == null)
        {
            Destroy(gameObject);
            return;
        }

        transform.SetParent(baseParent, false);
        transform.localPosition = baseLocalPosition;
        transform.localRotation = baseRotation;
        transform.localScale = baseLocalScale;
        spriteRenderer.sortingLayerID = baseSortingLayer;
        spriteRenderer.sortingOrder = baseSortingOrder;
        impactCamera = null;
        impactPinned = false;
    }

    public void DestroyDetachedImpactVisual()
    {
        if (impactPinned) Destroy(gameObject);
    }

    private void LateUpdate()
    {
        if (bird == null)
        {
            DestroyDetachedImpactVisual();
            return;
        }

        if (!bird.IsSpawned || !bird.IsAlive)
        {
            hasPositionSample = false;
            filteredVelocity = 0f;
            visualAngle = 0f;
            if (bird.IsSpawned && bird.IsHitAnimationVisible)
            {
                int hitFrame = Mathf.FloorToInt(bird.HitAnimationAge * hitAnimationFPS);
                Sprite next = (hitFrame & 1) == 0 ? hitFrame1 : hitFrame2;
                if (next == null) next = hitFrame1 != null ? hitFrame1 : hitFrame2;
                UpdateFrozenImpactVisual(next);
            }
            else if (impactPinned)
            {
                // Explicitly hide before restoring the parent/pose, so no live
                // frame can be rendered at the network root after elimination.
                spriteRenderer.enabled = false;
                RestoreAfterHit();
            }
            else
            {
                transform.localRotation = baseRotation;
            }
            return;
        }

        if (impactPinned) RestoreAfterHit();

        // Cosmetic wing motion does not send RPCs or modify the Rigidbody2D.
        if (wingUp != null && wingDown != null)
        {
            double animationTime = bird.ScheduledRoundStart > 0d
                ? bird.NetworkManager.ServerTime.Time - bird.ScheduledRoundStart
                : Time.timeAsDouble;

            int frame = (int)System.Math.Floor(animationTime * animationFPS);
            Sprite nextSprite = (frame & 1) == 0 ? wingUp : wingDown;

            if (spriteRenderer.sprite != nextSprite)
                spriteRenderer.sprite = nextSprite;
        }

        float y = bird.transform.position.y;
        float dt = Time.deltaTime;
        float targetAngle = 0f;

        if (bird.HasStarted && dt > 0.0001f)
        {
            float measuredVelocity = 0f;

            // The local owner now has real offline-style physics. All remote
            // birds (including on the host) are visual-only network proxies.
            if (bird.IsOwner && body.simulated)
                measuredVelocity = body.linearVelocity.y;
            else if (hasPositionSample)
                measuredVelocity = (y - previousY) / dt;

            // Smooth interpolation steps and ignore excessive visual spikes.
            measuredVelocity = Mathf.Clamp(measuredVelocity, -20f, 20f);
            float velocityBlend = 1f - Mathf.Exp(-18f * dt);
            filteredVelocity = Mathf.Lerp(filteredVelocity, measuredVelocity, velocityBlend);
            targetAngle = Mathf.Clamp(filteredVelocity * tiltPerVelocity,
                -maxDownAngle, maxUpAngle);
        }
        else
        {
            filteredVelocity = 0f;
        }

        previousY = y;
        hasPositionSample = bird.HasStarted;

        // Rotate the visual only. NetworkTransform and physics remain untouched.
        float angleBlend = 1f - Mathf.Exp(-tiltResponsiveness * dt);
        visualAngle = Mathf.LerpAngle(visualAngle, targetAngle, angleBlend);
        transform.localRotation = baseRotation * Quaternion.Euler(0f, 0f, visualAngle);
        lastFlightVisualCenter = spriteRenderer.bounds.center;
        hasFlightVisualSample = true;
    }
}
