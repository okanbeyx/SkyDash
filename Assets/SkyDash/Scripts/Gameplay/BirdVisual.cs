using UnityEngine;
[RequireComponent(typeof(SpriteRenderer))]
public sealed class BirdVisual : MonoBehaviour
{
    [SerializeField] private Sprite wingUp;
    [SerializeField] private Sprite wingDown;
    [SerializeField] private Sprite hitFrame1;
    [SerializeField] private Sprite hitFrame2;
    [SerializeField] private float animationFPS = 10f;
    private Rigidbody2D body;
    private BirdController controller;
    private SpriteRenderer spriteRenderer;
    private float angle;
    private float hitElapsed;
    private void Awake() { body = GetComponentInParent<Rigidbody2D>(); controller = GetComponentInParent<BirdController>(); spriteRenderer = GetComponent<SpriteRenderer>(); }
    private void LateUpdate()
    {
        if (!controller.IsAlive) { hitElapsed += Time.deltaTime; Sprite hit = Mathf.FloorToInt(hitElapsed * 6f) % 2 == 0 ? hitFrame1 : hitFrame2; if (hit != null && spriteRenderer.sprite != hit) spriteRenderer.sprite = hit; return; }
        Sprite nextFrame = Mathf.FloorToInt(Time.time * animationFPS) % 2 == 0 ? wingUp : wingDown;
        if (nextFrame != null && spriteRenderer.sprite != nextFrame) spriteRenderer.sprite = nextFrame;
        float targetAngle = Mathf.Clamp(body.linearVelocity.y * 6f, -65f, 25f);
        angle = Mathf.Lerp(angle, targetAngle, 1f - Mathf.Exp(-10f * Time.deltaTime));
        transform.localRotation = Quaternion.Euler(0f, 0f, angle);
    }
}

