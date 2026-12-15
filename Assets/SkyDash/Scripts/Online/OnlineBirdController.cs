using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Private, friend-room gameplay: the owning client simulates its own bird.
// The server still schedules the round and confirms elimination; obstacles
// remain server-owned. Owner motion is trusted (not a ranked anti-cheat model).
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D), typeof(NetworkObject), typeof(NetworkRigidbody2D))]
public sealed class OnlineBirdController : NetworkBehaviour
{
    [SerializeField, Min(0.1f)] private float flapSpeed = 6f;

    // Publish death and its exact world position together, never as separate updates.
    public struct EliminationState : INetworkSerializable, System.IEquatable<EliminationState>
    {
        public bool Eliminated;
        public float X;
        public float Y;
        public float Z;
        public Vector3 Position => new Vector3(X, Y, Z);

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Eliminated);
            serializer.SerializeValue(ref X);
            serializer.SerializeValue(ref Y);
            serializer.SerializeValue(ref Z);
        }

        public bool Equals(EliminationState other)
        {
            return Eliminated == other.Eliminated && X.Equals(other.X) &&
                Y.Equals(other.Y) && Z.Equals(other.Z);
        }

        public override bool Equals(object obj) => obj is EliminationState other && Equals(other);
        public override int GetHashCode() => Eliminated.GetHashCode();
    }

    private readonly NetworkVariable<EliminationState> elimination =
        new NetworkVariable<EliminationState>(default, NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<bool> flightStarted = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<double> roundStartTime = new NetworkVariable<double>(
        0d, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private readonly NetworkVariable<int> score = new NetworkVariable<int>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<FixedString4096Bytes> finalResult =
        new NetworkVariable<FixedString4096Bytes>(default,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    public const float HitAnimationDuration = 0.55f;
    private double hitSeenAt = -1d;

    // The owner reports only once per obstacle; the host independently deduplicates.
    private readonly HashSet<int> reportedSequences = new HashSet<int>();
    private readonly HashSet<int> creditedSequences = new HashSet<int>();
    private OnlineObstacleSpawner serverCourse;

    private Rigidbody2D body;
    private OnlineBirdVisual birdVisual;
    private float gravity;
    private RigidbodyInterpolation2D originalInterpolation;
    private bool localStarted;
    private bool localHit;
    private Vector3 localImpactPosition;
    private bool flapRequested;
    private double lastFlapTime = -1d;

    // The owner reacts immediately; observers use the server-confirmed state.
    public bool IsAlive => IsConfirmedAlive && !(IsOwner && localHit);
    public bool HasStarted => IsOwner ? localStarted : flightStarted.Value;
    public double ScheduledRoundStart => roundStartTime.Value;
    public int Score => score.Value;
    public bool IsConfirmedAlive => !elimination.Value.Eliminated;
    public Vector3 ImpactPosition => IsOwner && localHit
        ? localImpactPosition : elimination.Value.Position;
    public bool HasFinalResult => finalResult.Value.Length > 0;
    public string FinalResultText => finalResult.Value.ToString();
    public float HitAnimationAge => hitSeenAt < 0d ? HitAnimationDuration :
        (float)System.Math.Max(0d, Time.unscaledTimeAsDouble - hitSeenAt);
    public bool IsHitAnimationVisible => !IsAlive && hitSeenAt >= 0d &&
        HitAnimationAge < HitAnimationDuration;

    // The server publishes an immutable, complete result for each player.
    public void PublishFinalResult(string result)
    {
        if (!IsServer || !IsSpawned || IsConfirmedAlive || HasFinalResult ||
            string.IsNullOrEmpty(result)) return;
        finalResult.Value = new FixedString4096Bytes(result);
    }

    public void ScheduleRoundStart(double startsAt)
    {
        if (!IsSpawned || !IsServer || !IsConfirmedAlive || flightStarted.Value ||
            roundStartTime.Value > 0d || double.IsNaN(startsAt) ||
            double.IsInfinity(startsAt) || startsAt <= NetworkManager.ServerTime.Time)
            throw new System.InvalidOperationException("Invalid online round start schedule.");

        roundStartTime.Value = startsAt;
    }

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        birdVisual = GetComponentInChildren<OnlineBirdVisual>(true);
        gravity = body.gravityScale;
        originalInterpolation = body.interpolation;
        body.gravityScale = 0f;
        body.simulated = false;
    }

    public override void OnNetworkSpawn()
    {
        localStarted = false;
        localHit = false;
        localImpactPosition = default;
        flapRequested = false;
        lastFlapTime = -1d;
        hitSeenAt = -1d;
        body.gravityScale = 0f;
        // Remote birds are visual ghosts, not physics obstacles on any peer.
        body.simulated = false;
        elimination.OnValueChanged += OnEliminationChanged;
        reportedSequences.Clear();
        creditedSequences.Clear();
        if (IsServer)
        {
            score.Value = 0;
            serverCourse = FindAnyObjectByType<OnlineObstacleSpawner>();
        }

        if (IsOwner)
            Debug.Log($"ONLINE LOCAL BIRD | CLIENT: {OwnerClientId} | OWNER PHYSICS");
    }

    public override void OnNetworkDespawn()
    {
        elimination.OnValueChanged -= OnEliminationChanged;
        if (birdVisual != null) birdVisual.RestoreAfterHit();
        reportedSequences.Clear();
        creditedSequences.Clear();
        serverCourse = null;
        flapRequested = false;
        if (body != null) body.simulated = false;
    }

    public override void OnDestroy()
    {
        // A detached impact visual must not outlive its original network player.
        if (birdVisual != null) birdVisual.DestroyDetachedImpactVisual();
        base.OnDestroy();
    }

    private void OnEliminationChanged(EliminationState previous, EliminationState current)
    {
        if (!current.Eliminated || previous.Eliminated) return;
        if (IsOwner && IsClient && !localHit) OnlineGameplayAudio.PlayHit();
        if (hitSeenAt < 0d) hitSeenAt = Time.unscaledTimeAsDouble;
        flapRequested = false;
        if (body != null && body.simulated)
            FreezePhysics();

        Debug.Log($"ONLINE IMPACT CONFIRMED | CLIENT: {OwnerClientId} | POSITION: {current.Position}");
    }

    private void FreezePhysics()
    {
        // Leave the normal flight interpolation unchanged while alive.
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        body.interpolation = RigidbodyInterpolation2D.None;
        body.simulated = false;
    }

    private void Update()
    {
        if (!IsSpawned || !IsOwner || !IsClient || !IsAlive || !Application.isFocused ||
            ScheduledRoundStart <= 0d || NetworkManager.ServerTime.Time < ScheduledRoundStart)
            return;

#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current == null || !Keyboard.current.spaceKey.wasPressedThisFrame)
            return;
#else
        if (!Input.GetKeyDown(KeyCode.Space))
            return;
#endif

        // Identical to offline: queue the key press for the next physics step.
        // No RPC, network round trip, or network-side flap rate limiter.
        flapRequested = true;
    }

    private void FixedUpdate()
    {
        if (!IsSpawned || !IsConfirmedAlive || ScheduledRoundStart <= 0d ||
            NetworkManager.ServerTime.Time < ScheduledRoundStart)
            return;

        // Keep a server-authoritative shared start state for remote presentation
        // and future match systems. Do not simulate other players on the host.
        if (IsServer && !flightStarted.Value)
        {
            flightStarted.Value = true;
            Debug.Log($"ONLINE FLIGHT SCHEDULE ACTIVE | CLIENT: {OwnerClientId} | START: {ScheduledRoundStart:F3}");
        }

        if (!IsOwner || !IsClient || localHit) return;

        if (!localStarted)
        {
            body.bodyType = RigidbodyType2D.Dynamic;
            body.interpolation = originalInterpolation;
            body.gravityScale = gravity;
            body.simulated = true;
            body.linearVelocity = Vector2.zero;
            localStarted = true;

            Debug.Log($"ONLINE FLIGHT STARTED | CLIENT: {OwnerClientId} | LOCAL PHYSICS | START: {ScheduledRoundStart:F3}");
        }

        // Evaluate after the preceding physics step, just like the offline
        // pool. Never compare against a host-only position on a remote screen.
        CheckPassedObstacles();

        if (!flapRequested) return;
        flapRequested = false;
        body.linearVelocity = new Vector2(0f, flapSpeed);
        lastFlapTime = Time.unscaledTimeAsDouble;
        OnlineGameplayAudio.PlayFlap();
    }

    private void CheckPassedObstacles()
    {
        if (!localStarted || !IsAlive || NetworkManager.SpawnManager == null) return;

        float passLineX = body.position.x - 1f; // same as the offline game
        foreach (var obj in NetworkManager.SpawnManager.SpawnedObjectsList)
        {
            if (obj == null || !obj.IsSpawned || obj.gameObject.scene != gameObject.scene ||
                !obj.TryGetComponent<OnlineObstacle>(out var obstacle) ||
                !obstacle.IsConfigured || obstacle.Sequence < 1)
                continue;

            // On the host use the physics position. Remote players score
            // against the displayed, interpolated obstacle geometry.
            float obstacleX = IsServer ? obstacle.PositionX : obstacle.transform.position.x;
            if (obstacleX >= passLineX || !reportedSequences.Add(obstacle.Sequence)) continue;

            ReportPointRpc(obstacle.Sequence);
        }
    }

    // Reliable, same NetworkObject as the elimination RPC. Valid point claims
    // sent before an elimination are processed first.
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner, Delivery = RpcDelivery.Reliable)]
    private void ReportPointRpc(int sequence, RpcParams rpcParams = default)
    {
        if (!IsServer || !IsSpawned || !IsConfirmedAlive || !flightStarted.Value ||
            rpcParams.Receive.SenderClientId != OwnerClientId ||
            sequence < 1 || creditedSequences.Contains(sequence))
            return;

        if (serverCourse == null)
            serverCourse = FindAnyObjectByType<OnlineObstacleSpawner>();

        if (serverCourse == null || serverCourse.gameObject.scene != gameObject.scene ||
            !serverCourse.CanCreditPass(sequence))
        {
            Debug.LogWarning($"ONLINE SCORE REJECTED | CLIENT: {OwnerClientId} | SEQ: {sequence}");
            return;
        }

        if (!creditedSequences.Add(sequence)) return;
        score.Value++;
        Debug.Log($"ONLINE SCORE | CLIENT: {OwnerClientId} | SCORE: {score.Value} | SEQ: {sequence}");
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (!IsSpawned || !IsOwner || !IsClient || !IsAlive || !localStarted ||
            collision.collider == null)
            return;

        // A remote bird should have no active colliders, but never count
        // a bird-bird contact as an elimination even if a prefab is misconfigured.
        if (collision.collider.GetComponentInParent<OnlineBirdController>() != null)
            return;

        var obstacle = collision.collider.GetComponentInParent<OnlineObstacle>();
        bool isObstacle = obstacle != null && obstacle.IsSpawned && obstacle.IsConfigured;
        bool isBoundary = collision.collider.gameObject.name == "GroundBoundary" ||
                          collision.collider.gameObject.name == "CeilingBoundary";
        if (!isObstacle && !isBoundary) return;

        Debug.Log($"ONLINE PLAYER HIT | CLIENT: {OwnerClientId} | LOCAL | HIT: {collision.collider.name} | SEQ: {(isObstacle ? obstacle.Sequence : 0)} | POSITION: {body.position} | LAST FLAP AGE: {(lastFlapTime >= 0d ? Time.unscaledTimeAsDouble - lastFlapTime : -1d):F3}s");

        // Capture the actual collision pose before disabling interpolation/simulation.
        Vector2 contactPose = body.position;
        localImpactPosition = new Vector3(contactPose.x, contactPose.y, transform.position.z);
        hitSeenAt = Time.unscaledTimeAsDouble;
        localHit = true;
        OnlineGameplayAudio.PlayHit();
        flapRequested = false;
        FreezePhysics();

        // The owner stops immediately. The server publishes this same position to every observer.
        ReportEliminationRpc(localImpactPosition.x, localImpactPosition.y, localImpactPosition.z);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner, Delivery = RpcDelivery.Reliable)]
    private void ReportEliminationRpc(float x, float y, float z, RpcParams rpcParams = default)
    {
        if (!IsServer || !IsSpawned || !IsConfirmedAlive ||
            rpcParams.Receive.SenderClientId != OwnerClientId ||
            float.IsNaN(x) || float.IsInfinity(x) ||
            float.IsNaN(y) || float.IsInfinity(y) ||
            float.IsNaN(z) || float.IsInfinity(z) ||
            ScheduledRoundStart <= 0d || NetworkManager.ServerTime.Time < ScheduledRoundStart)
            return;

        elimination.Value = new EliminationState { Eliminated = true, X = x, Y = y, Z = z };
        Debug.Log($"ONLINE ELIMINATION CONFIRMED | CLIENT: {OwnerClientId} | FINAL SCORE: {score.Value}");
    }
}
