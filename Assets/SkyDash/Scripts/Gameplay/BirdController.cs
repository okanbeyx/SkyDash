using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
[RequireComponent(typeof(Rigidbody2D))]
public sealed class BirdController : MonoBehaviour
{
    [SerializeField] private float flapSpeed = 6f;
    public event System.Action Flapped;
    public event System.Action Hit;
    private Rigidbody2D body;
    private bool flapRequested;
    private float gravity;
    public bool IsAlive { get; private set; } = true;
    public bool HasStarted { get; private set; }
    private void Awake() { body = GetComponent<Rigidbody2D>(); gravity = body.gravityScale; body.gravityScale = 0f; }
    public void BeginFlight() { if (!IsAlive || HasStarted) return; HasStarted = true; body.linearVelocity = Vector2.zero; body.gravityScale = gravity; }
    public void ClearPendingFlap() { flapRequested = false; }
    private void Update()
    {
        if (Time.timeScale <= 0f || Time.deltaTime <= 0f)
        {
            ClearPendingFlap();
            return;
        }
        if (!IsAlive || !HasStarted) return;
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame) flapRequested = true;
#else
        if (Input.GetKeyDown(KeyCode.Space)) flapRequested = true;
#endif
    }
    private void FixedUpdate() { if (!IsAlive || !HasStarted || !flapRequested) return; flapRequested = false; body.linearVelocity = new Vector2(0f, flapSpeed); Flapped?.Invoke(); }
    private void OnCollisionEnter2D(Collision2D collision) { if (!IsAlive || !HasStarted) return; IsAlive = false; flapRequested = false; body.linearVelocity = Vector2.zero; body.simulated = false; Hit?.Invoke(); Debug.Log("Game Over"); }
}
