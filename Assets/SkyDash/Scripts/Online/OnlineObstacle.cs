using System;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

// Network-only wrapper around the existing single-player ObstaclePattern.
// Configure the duplicate OnlineObstaclePair prefab, not ObstaclePair.
[DisallowMultipleComponent]
[RequireComponent(typeof(NetworkObject), typeof(NetworkTransform), typeof(Rigidbody2D))]
[RequireComponent(typeof(NetworkRigidbody2D))]
public sealed class OnlineObstacle : NetworkBehaviour
{
    // Atomic, immutable spawn parameters. All clients reconstruct the same gap.
    public struct SpawnData : INetworkSerializable, IEquatable<SpawnData>
    {
        public int Sequence;
        public float CenterY;
        public float GapSample;
        public int MotionSeed;
        public bool AllowMovement;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Sequence);
            serializer.SerializeValue(ref CenterY);
            serializer.SerializeValue(ref GapSample);
            serializer.SerializeValue(ref MotionSeed);
            serializer.SerializeValue(ref AllowMovement);
        }

        public bool Equals(SpawnData other)
        {
            return Sequence == other.Sequence && CenterY.Equals(other.CenterY) &&
                GapSample.Equals(other.GapSample) && MotionSeed == other.MotionSeed &&
                AllowMovement == other.AllowMovement;
        }

        public override bool Equals(object obj) => obj is SpawnData other && Equals(other);
        public override int GetHashCode() => Sequence;
    }

    private readonly NetworkVariable<SpawnData> spawnData = new NetworkVariable<SpawnData>(
        default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private Rigidbody2D body;
    private ObstaclePattern pattern;
    private SpriteRenderer[] renderers;
    private bool[] rendererStates;
    private SpawnData pendingData;
    private bool prepared;
    private bool configured;
    private bool coursePassed;

    public int Sequence => spawnData.Value.Sequence;
    public float PositionX => body.position.x;
    public bool IsConfigured => configured;
    public bool IsMoving => configured && pattern.IsMoving;
    public float GapRatio => configured ? pattern.GapRatio : 0f;
    public string MovementMode => configured ? pattern.MovementMode : "Pending";

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        body.bodyType = RigidbodyType2D.Kinematic;
        body.gravityScale = 0f;
        body.simulated = false;

        // Reuses the exact offline gap and shaft-extension calculations.
        // It is created once for this obstacle, independently on every peer.
        pattern = new ObstaclePattern(body);
        renderers = GetComponentsInChildren<SpriteRenderer>(true);
        rendererStates = new bool[renderers.Length];
        for (int i = 0; i < renderers.Length; i++)
        {
            rendererStates[i] = renderers[i].enabled;
            renderers[i].enabled = false;
        }
    }

    // Called by the server spawner before NetworkObject.Spawn.
    // No network variable is written before NGO has initialized the behaviour.
    public void Prepare(SpawnData data)
    {
        if (IsSpawned || prepared || data.Sequence < 1 ||
            float.IsNaN(data.CenterY) || float.IsInfinity(data.CenterY) ||
            float.IsNaN(data.GapSample) || data.GapSample < 0f || data.GapSample > 1f)
            throw new InvalidOperationException("Invalid online obstacle spawn data.");

        pendingData = data;
        prepared = true;
    }

    public override void OnNetworkSpawn()
    {
        coursePassed = false;
        // All bodies stay disabled until their shared geometry is configured.
        // The host is the sole obstacle motion authority.
        body.bodyType = RigidbodyType2D.Kinematic;
        body.gravityScale = 0f;
        body.simulated = false;

        if (IsServer)
        {
            if (!prepared)
            {
                Debug.LogError("ONLINE OBSTACLE | Missing server spawn data.", this);
                return;
            }

            spawnData.Value = pendingData;
            ApplyConfiguration(pendingData);
        }
        else
        {
            spawnData.OnValueChanged += OnSpawnDataChanged;
            // Initial data is synchronized before OnNetworkSpawn; if a delta
            // arrives afterwards, the callback also applies it.
            ApplyConfiguration(spawnData.Value);
        }
    }

    private void OnSpawnDataChanged(SpawnData previous, SpawnData current)
    {
        ApplyConfiguration(current);
    }

    private void ApplyConfiguration(SpawnData data)
    {
        if (configured || data.Sequence < 1) return;

        pattern.Configure(data.Sequence, data.CenterY, data.GapSample,
            new System.Random(data.MotionSeed), data.AllowMovement);

        configured = true;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null) renderers[i].enabled = rendererStates[i];
        }

        // The host alone advances the obstacle. On other peers, the kinematic
        // proxy must still participate in physics so its local, dynamic owner
        // bird collides with the obstacle that is actually visible there.
        // NetworkTransform handles proxy smoothing; do not add Rigidbody
        // interpolation on top of it or let it drift between network updates.
        if (!IsServer)
        {
            body.bodyType = RigidbodyType2D.Kinematic;
            body.interpolation = RigidbodyInterpolation2D.None;
        }
        body.simulated = true;

        Debug.Log($"ONLINE OBSTACLE CONFIG | SEQ: {data.Sequence} | GAP: {GapRatio:F2} | MOTION: {MovementMode}");
    }

    // Called by OnlineObstacleSpawner, once per host physics step.
    public Vector2 CalculateNextPosition(float speed, float deltaTime)
    {
        if (!IsSpawned || !IsServer || !configured)
            return body.position;

        return pattern.Step(body.position, speed, deltaTime);
    }

    public void MoveServer(Vector2 next)
    {
        if (IsSpawned && IsServer && configured && body.simulated)
            body.MovePosition(next);
    }

    public void StopServerMotion()
    {
        if (IsSpawned && IsServer && configured && body.simulated)
            body.linearVelocity = Vector2.zero;
    }

    // The course line is common to all birds. Each obstacle advances it once.
    public bool TryMarkCoursePassed(float courseLineX)
    {
        if (!IsSpawned || !IsServer || !configured || coursePassed ||
            body.position.x >= courseLineX)
            return false;

        coursePassed = true;
        return true;
    }

    public override void OnNetworkDespawn()
    {
        spawnData.OnValueChanged -= OnSpawnDataChanged;
        if (body != null) body.simulated = false;
    }

    public override void OnDestroy()
    {
        pattern?.ReleaseSprites();
        base.OnDestroy();
    }
}
