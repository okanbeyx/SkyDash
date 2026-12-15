using UnityEngine;
public sealed class ObstaclePool : MonoBehaviour
{
    [SerializeField] private Rigidbody2D obstaclePrefab;
    [SerializeField] private BirdController player;
    [SerializeField] private int poolSize = 8;
    [SerializeField] private float speed = 4.5f;
    [SerializeField] private float spawnInterval = 1.8f;
    [SerializeField] private float spawnX = 10.5f;
    [SerializeField] private float despawnX = -11f;
    [SerializeField] private float heightRange = 1.4f;
    [SerializeField] private int seed = 12345;
    private Rigidbody2D[] pool;
    private bool[] passed;
    private ObstaclePattern[] patterns;
    private int spawnedCount;
    private float previousSpawnY;
    private Rigidbody2D previousSpawnedItem;
    private bool previousWasMoving;
    private System.Random spacingRandom;
    private float nextSpacingMultiplier = 1f;
    private int lastSpacingBand = -1, spacingBandStreak, sinceFar, maxWithoutFar = 3;
    [SerializeField] private bool useFixedSeed;
    public int RunSeed { get; private set; }
    private float RandomSpacingMultiplier(int progress) { float d = Mathf.Clamp01((progress - 10) / 40f); float near = Mathf.Lerp(0.18f, 0.55f, d); float far = Mathf.Lerp(0.28f, 0.18f, d); float mid = 1f - near - far; if (sinceFar >= maxWithoutFar) { near = 0f; mid = 0f; far = 1f; } else { float repeat = spacingBandStreak >= 2 ? 0f : 0.30f; if (lastSpacingBand == 0) near *= repeat; if (lastSpacingBand == 1) mid *= repeat; if (lastSpacingBand == 2) far *= repeat; } float roll = (float)spacingRandom.NextDouble() * (near + mid + far); int band = roll < near ? 0 : roll < near + mid ? 1 : 2; spacingBandStreak = band == lastSpacingBand ? spacingBandStreak + 1 : 1; lastSpacingBand = band; if (band == 2) { sinceFar = 0; maxWithoutFar = spacingRandom.Next(3,5); } else sinceFar++; float sample = (float)spacingRandom.NextDouble(); if (band == 0) return Mathf.Lerp(Mathf.Lerp(0.75f, 0.58f, d), Mathf.Lerp(0.85f, 0.69f, d), sample); if (band == 2) return Mathf.Lerp(Mathf.Lerp(1.13f, 1.03f, d), Mathf.Lerp(1.30f, 1.18f, d), sample); return Mathf.Lerp(Mathf.Lerp(0.90f, 0.78f, d), Mathf.Lerp(1.02f, 0.90f, d), sample); }
    public static float SpacingMultiplierForProgress(int progress) => progress < 10 ? 1f : Mathf.Lerp(0.94f, 0.65f, Mathf.Clamp01((progress - 10) / 40f));
    private System.Random random;
    private float timer;
    public float CurrentSpeed { get; private set; }
    public float SpeedMultiplier => speed > 0f ? CurrentSpeed / speed : 1f;
    public static float SpeedMultiplierForProgress(int progress) => progress < 10 ? 1f : Mathf.Min(1.7f, 1.15f + (progress - 10) * 0.015f);
    public int Score { get; private set; } public event System.Action PointScored;
    private void Awake()
    {
        if (obstaclePrefab == null || player == null) { Debug.LogError("ObstaclePool references missing"); enabled = false; return; }
        CurrentSpeed = speed;
        RunSeed = useFixedSeed ? seed : System.Guid.NewGuid().GetHashCode();
        random = new System.Random(RunSeed);
        spacingRandom = new System.Random(RunSeed ^ 0x5EED1234);
        pool = new Rigidbody2D[poolSize];
        passed = new bool[poolSize];
        patterns = new ObstaclePattern[poolSize];
        for (int i = 0; i < pool.Length; i++) { pool[i] = Instantiate(obstaclePrefab, transform); patterns[i] = new ObstaclePattern(pool[i]); pool[i].gameObject.SetActive(false); }
    }
    private void FixedUpdate()
    {
        if (!player.IsAlive || !player.HasStarted) { foreach (var item in pool) if (item.gameObject.activeSelf) item.linearVelocity = Vector2.zero; return; }
        CurrentSpeed = Mathf.MoveTowards(CurrentSpeed, speed * SpeedMultiplierForProgress(Score), 1.2f * Time.fixedDeltaTime);
        for (int i = 0; i < pool.Length; i++)
        {
            var item = pool[i];
            if (!item.gameObject.activeSelf) continue;
            if (!passed[i] && item.position.x < player.transform.position.x - 1f)
            {
                passed[i] = true;
                Score++; PointScored?.Invoke();
                Debug.Log($"Score: {Score} | Target speed: {speed * SpeedMultiplierForProgress(Score):F2}");
            }
            Vector2 next = patterns[i].Step(item.position, CurrentSpeed, Time.fixedDeltaTime);
            if (next.x < despawnX) { item.gameObject.SetActive(false); continue; }
            item.MovePosition(next);
        }
        timer -= Time.fixedDeltaTime * SpeedMultiplier;
        if (timer <= 0f) { Spawn(); nextSpacingMultiplier = RandomSpacingMultiplier(Score); timer += spawnInterval * nextSpacingMultiplier; }
    }
    private void OnDestroy() { if (patterns != null) foreach (var pattern in patterns) pattern?.ReleaseSprites(); }
    private void Spawn()
    {
        for (int i = 0; i < pool.Length; i++)
        {
            var item = pool[i];
            if (item.gameObject.activeSelf) continue;
            passed[i] = false;
            float y = ((float)random.NextDouble() * 2f - 1f) * heightRange;
            float maxStep = Mathf.Lerp(heightRange * 2f, Mathf.Min(1.15f, heightRange * 2f), Mathf.Clamp01((1f - nextSpacingMultiplier) / 0.42f));
            if (spawnedCount > 0) y = Mathf.Clamp(y, previousSpawnY - maxStep, previousSpawnY + maxStep);
            previousSpawnY = y;
            patterns[i].Configure(++spawnedCount, y, (float)random.NextDouble(), random, !previousWasMoving || nextSpacingMultiplier >= 0.8f); previousWasMoving = patterns[i].IsMoving;
            item.transform.position = new Vector3(spawnX, y, 0f);
            item.gameObject.SetActive(true);
            item.position = new Vector2(spawnX, y); if (previousSpawnedItem != null && previousSpawnedItem != item && previousSpawnedItem.gameObject.activeSelf) Debug.Log($"Obstacle {spawnedCount}: X={Mathf.Abs(item.position.x - previousSpawnedItem.position.x):F2}, Gap={patterns[i].GapRatio:F2} | Motion={patterns[i].MovementMode}"); previousSpawnedItem = item;
            item.linearVelocity = Vector2.zero;
            return;
        }
    }
}











