using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

// Place exactly one instance in OnlineGame. No NetworkObject needed here:
// only the host creates, moves, and despawns the network obstacle prefabs.
[DisallowMultipleComponent]
public sealed class OnlineObstacleSpawner : MonoBehaviour
{
    [Header("Scene and prefab references")]
    [SerializeField] private OnlinePlayerSpawner playerSpawner;
    [SerializeField] private NetworkObject obstaclePrefab;

    [Header("Same starting values as the offline obstacle pool")]
    [SerializeField, Min(0.1f)] private float speed = 4.5f;
    [SerializeField, Min(0.1f)] private float spawnInterval = 1.8f;
    [SerializeField] private float spawnX = 10.5f;
    [SerializeField] private float despawnX = -11f;
    [SerializeField, Min(0f)] private float heightRange = 1.4f;
    [SerializeField, Range(4, 32)] private int maxActiveObstacles = 12;

    [Header("Seed (server only)")]
    [SerializeField] private bool useFixedSeed;
    [SerializeField] private int seed = 12345;

    private readonly List<OnlineObstacle> obstacles = new List<OnlineObstacle>(12);
    // Keep the server's course history even after an obstacle despawns.
    // A delayed, legitimate point report can still be validated.
    private readonly HashSet<int> passedSequences = new HashSet<int>();
    private NetworkManager manager;
    private System.Random random;
    private System.Random spacingRandom;
    private bool roundInitialized;
    private bool courseStopped;
    private bool capacityWarned;
    private float timer;
    private int spawnedCount;
    private float previousSpawnY;
    private OnlineObstacle previousSpawnedItem;
    private bool previousWasMoving;
    private float nextSpacingMultiplier = 1f;
    private int lastSpacingBand = -1;
    private int spacingBandStreak;
    private int sinceFar;
    private int maxWithoutFar = 3;

    public float CurrentSpeed { get; private set; }
    public int CourseProgress { get; private set; }
    public int RunSeed { get; private set; }
    // Server-only shared course hook; a personal score is awarded separately.
    public event Action<int> CourseObstaclePassed;

    public bool CanCreditPass(int sequence)
    {
        if (manager == null || !manager.IsServer || !manager.IsListening ||
            !roundInitialized || sequence < 1 || sequence > spawnedCount ||
            playerSpawner == null)
            return false;

        if (passedSequences.Contains(sequence)) return true;

        // The local host's bird FixedUpdate may run before this spawner's
        // FixedUpdate records this very same passage.
        float courseLineX = playerSpawner.transform.position.x - 1f;
        foreach (var obstacle in obstacles)
        {
            if (obstacle != null && obstacle.IsSpawned && obstacle.IsConfigured &&
                obstacle.Sequence == sequence && obstacle.PositionX < courseLineX)
                return true;
        }
        return false;
    }

    private void Awake()
    {
        manager = NetworkManager.Singleton;

        if (manager == null || !manager.IsServer || !manager.IsListening)
        {
            enabled = false;
            return;
        }

        if (gameObject.scene.name != "OnlineGame" ||
            playerSpawner == null || playerSpawner.gameObject.scene != gameObject.scene ||
            obstaclePrefab == null || obstaclePrefab.gameObject.scene.IsValid() ||
            !obstaclePrefab.gameObject.activeSelf ||
            !obstaclePrefab.TryGetComponent<OnlineObstacle>(out _) ||
            speed <= 0f || spawnInterval <= 0f ||
            spawnX <= playerSpawner.transform.position.x ||
            despawnX >= playerSpawner.transform.position.x - 1f)
        {
            Debug.LogError("ONLINE OBSTACLE SPAWNER | Invalid references or settings.", this);
            enabled = false;
            return;
        }

        CurrentSpeed = speed;
    }

    private void FixedUpdate()
    {
        if (courseStopped || manager == null || !manager.IsServer || !manager.IsListening ||
            playerSpawner == null)
            return;

        double startTime = playerSpawner.ServerRoundStartsAt;
        if (startTime <= 0d || manager.ServerTime.Time < startTime)
            return;

        // When all birds are eliminated, stop the course. One survivor can continue.
        if (!AnyLivingBird())
        {
            foreach (var item in obstacles)
                if (item != null) item.StopServerMotion();

            courseStopped = true;
            Debug.Log("ONLINE COURSE STOPPED | No living birds");
            return;
        }

        if (!roundInitialized)
        {
            roundInitialized = true;
            RunSeed = useFixedSeed ? seed : Guid.NewGuid().GetHashCode();
            random = new System.Random(RunSeed);
            spacingRandom = new System.Random(RunSeed ^ 0x5EED1234);
            timer = 0f;
            Debug.Log($"ONLINE COURSE STARTED | SEED: {RunSeed}");
        }

        float dt = Time.fixedDeltaTime;
        float courseLineX = playerSpawner.transform.position.x - 1f;
        // Shared course progress, not a client's personal score, determines speed.
        float targetSpeed = speed * ObstaclePool.SpeedMultiplierForProgress(CourseProgress);
        CurrentSpeed = Mathf.MoveTowards(CurrentSpeed, targetSpeed, 1.2f * dt);

        for (int i = obstacles.Count - 1; i >= 0; i--)
        {
            var item = obstacles[i];
            if (item == null || !item.IsSpawned)
            {
                obstacles.RemoveAt(i);
                continue;
            }

            if (item.TryMarkCoursePassed(courseLineX))
            {
                passedSequences.Add(item.Sequence);
                CourseProgress++;
                Debug.Log($"ONLINE COURSE PROGRESS | {CourseProgress} | SEQ: {item.Sequence} | SPEED: {CurrentSpeed:F2}");
                CourseObstaclePassed?.Invoke(item.Sequence);
            }

            Vector2 next = item.CalculateNextPosition(CurrentSpeed, dt);
            if (next.x < despawnX)
            {
                item.NetworkObject.Despawn(true);
                obstacles.RemoveAt(i);
                continue;
            }

            item.MoveServer(next);
        }

        timer -= dt * (CurrentSpeed / speed);
        if (timer <= 0f)
        {
            if (SpawnObstacle())
            {
                nextSpacingMultiplier = RandomSpacingMultiplier(CourseProgress);
                timer += spawnInterval * nextSpacingMultiplier;
                capacityWarned = false;
            }
            else
            {
                // Capacity is a safety bound; retry later rather than flood the server.
                timer = 0.15f;
            }
        }
    }

    private bool AnyLivingBird()
    {
        foreach (var client in manager.ConnectedClients.Values)
        {
            NetworkObject player = client.PlayerObject;
            if (player != null && player.IsSpawned &&
                player.TryGetComponent<OnlineBirdController>(out var bird) && bird.IsAlive)
                return true;
        }
        return false;
    }

    private bool SpawnObstacle()
    {
        if (obstacles.Count >= maxActiveObstacles)
        {
            if (!capacityWarned)
            {
                capacityWarned = true;
                Debug.LogWarning("ONLINE OBSTACLES | Active capacity reached; delaying spawn.", this);
            }
            return false;
        }

        int sequence = spawnedCount + 1;
        float y = ((float)random.NextDouble() * 2f - 1f) * heightRange;
        float maxStep = Mathf.Lerp(heightRange * 2f, Mathf.Min(1.15f, heightRange * 2f),
            Mathf.Clamp01((1f - nextSpacingMultiplier) / 0.42f));

        if (spawnedCount > 0)
            y = Mathf.Clamp(y, previousSpawnY - maxStep, previousSpawnY + maxStep);

        var data = new OnlineObstacle.SpawnData
        {
            Sequence = sequence,
            CenterY = y,
            GapSample = (float)random.NextDouble(),
            MotionSeed = random.Next(),
            AllowMovement = !previousWasMoving || nextSpacingMultiplier >= 0.8f
        };

        NetworkObject instance = null;
        try
        {
            instance = Instantiate(obstaclePrefab, new Vector3(spawnX, y, 0f),
                obstaclePrefab.transform.rotation);
            if (instance.gameObject.scene != gameObject.scene)
                SceneManager.MoveGameObjectToScene(instance.gameObject, gameObject.scene);

            var item = instance.GetComponent<OnlineObstacle>();
            item.Prepare(data);
            // Automatic scene cleanup when leaving or replaying OnlineGame.
            instance.Spawn(destroyWithScene: true);

            if (!instance.IsSpawned || !item.IsConfigured)
                throw new InvalidOperationException("Network obstacle did not initialize.");

            obstacles.Add(item);
            spawnedCount = sequence;
            previousSpawnY = y;
            previousWasMoving = item.IsMoving;

            float distance = previousSpawnedItem != null && previousSpawnedItem.IsSpawned
                ? Mathf.Abs(spawnX - previousSpawnedItem.PositionX) : 0f;
            previousSpawnedItem = item;

            Debug.Log($"ONLINE OBSTACLE SPAWNED | SEQ: {sequence} | Y: {y:F2} | DISTANCE: {distance:F2} | GAP: {item.GapRatio:F2} | MOTION: {item.MovementMode}");
            return true;
        }
        catch (Exception ex)
        {
            if (instance != null)
            {
                if (instance.IsSpawned) instance.Despawn(true);
                else Destroy(instance.gameObject);
            }

            Debug.LogError("ONLINE OBSTACLE SPAWN FAILED | Check registered prefab.", this);
            Debug.LogException(ex, this);
            enabled = false;
            return false;
        }
    }

    // Same weighted near/mid/far spacing and anti-streak rules as ObstaclePool.
    // These decisions run only on the host.
    private float RandomSpacingMultiplier(int progress)
    {
        float d = Mathf.Clamp01((progress - 10) / 40f);
        float near = Mathf.Lerp(0.18f, 0.55f, d);
        float far = Mathf.Lerp(0.28f, 0.18f, d);
        float mid = 1f - near - far;

        if (sinceFar >= maxWithoutFar)
        {
            near = 0f;
            mid = 0f;
            far = 1f;
        }
        else
        {
            float repeat = spacingBandStreak >= 2 ? 0f : 0.30f;
            if (lastSpacingBand == 0) near *= repeat;
            if (lastSpacingBand == 1) mid *= repeat;
            if (lastSpacingBand == 2) far *= repeat;
        }

        float roll = (float)spacingRandom.NextDouble() * (near + mid + far);
        int band = roll < near ? 0 : roll < near + mid ? 1 : 2;
        spacingBandStreak = band == lastSpacingBand ? spacingBandStreak + 1 : 1;
        lastSpacingBand = band;
        if (band == 2)
        {
            sinceFar = 0;
            maxWithoutFar = spacingRandom.Next(3, 5);
        }
        else sinceFar++;

        float sample = (float)spacingRandom.NextDouble();
        if (band == 0)
            return Mathf.Lerp(Mathf.Lerp(0.75f, 0.58f, d), Mathf.Lerp(0.85f, 0.69f, d), sample);
        if (band == 2)
            return Mathf.Lerp(Mathf.Lerp(1.13f, 1.03f, d), Mathf.Lerp(1.30f, 1.18f, d), sample);
        return Mathf.Lerp(Mathf.Lerp(0.90f, 0.78f, d), Mathf.Lerp(1.02f, 0.90f, d), sample);
    }
}
