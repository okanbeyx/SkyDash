using UnityEngine;
public sealed class ObstaclePattern
{
    private Transform top, bottom;
    private Sprite topShaftSprite, bottomShaftSprite;
    public float GapRatio { get; private set; }
    public string MovementMode { get; private set; }
    public bool IsMoving => amplitude != 0f;
    private Vector3 topStart, bottomStart;
    private float baseGap, minimumGap, originY, age, amplitude, horizontalAmplitude, motionPeriod;
    public ObstaclePattern(Rigidbody2D body)
    {
        Transform root = body.transform;
        BoxCollider2D upper = null, lower = null;
        float highest = float.NegativeInfinity, lowest = float.PositiveInfinity;
        foreach (var box in body.GetComponentsInChildren<BoxCollider2D>(true))
        {
            if (box.isTrigger || box.transform.parent != root) continue;
            float y = root.InverseTransformPoint(box.transform.TransformPoint(box.offset)).y;
            if (y > highest) { highest = y; upper = box; }
            if (y < lowest) { lowest = y; lower = box; }
        }
        if (upper == null || lower == null || upper == lower) { Debug.LogWarning("Obstacle gap colliders not found"); return; }
        top = upper.transform; bottom = lower.transform;
        topShaftSprite = ObstacleShaftExtension.Add(root, upper, true);
        bottomShaftSprite = ObstacleShaftExtension.Add(root, lower, false);
        topStart = top.localPosition; bottomStart = bottom.localPosition;
        baseGap = Mathf.Max(0f, EdgeY(root, upper, true) - EdgeY(root, lower, false));
        minimumGap = 1.85f / Mathf.Max(0.01f, Mathf.Abs(root.lossyScale.y));
    }
    private static float EdgeY(Transform root, BoxCollider2D box, bool minimum)
    {
        Vector2 half = box.size * 0.5f;
        float result = minimum ? float.PositiveInfinity : float.NegativeInfinity;
        for (int x = -1; x <= 1; x += 2)
        for (int y = -1; y <= 1; y += 2)
        {
            float value = root.InverseTransformPoint(box.transform.TransformPoint(box.offset + new Vector2(half.x * x, half.y * y))).y;
            result = minimum ? Mathf.Min(result, value) : Mathf.Max(result, value);
        }
        return result;
    }
    public void Configure(int sequence, float centerY, float sample, System.Random motionRandom, bool allowMovement)
    {
        originY = centerY; age = 0f; amplitude = 0f; horizontalAmplitude = 0f; motionPeriod = 3.2f; MovementMode = "Normal";
        float average = sequence < 20 ? 1f : Mathf.Lerp(0.92f, 0.68f, Mathf.Clamp01((sequence - 20) / 40f)); float spread = sequence < 20 ? 0.12f : 0.16f; float ratio = Mathf.Lerp(Mathf.Max(0.60f, average - spread), Mathf.Min(1.08f, average + spread), sample);
        float targetGap = Mathf.Max(baseGap * ratio, minimumGap); float close = baseGap - targetGap; GapRatio = baseGap > 0f ? targetGap / baseGap : 1f;
        if (top != null && bottom != null)
        {
            top.localPosition = topStart + Vector3.down * close * 0.5f;
            bottom.localPosition = bottomStart + Vector3.up * close * 0.5f;
        }
        float d = Mathf.Clamp01((sequence - 20) / 40f); float verticalChance = sequence >= 20 ? Mathf.Lerp(0.20f, 0.35f, d) : 0f; float diagonalChance = sequence >= 30 ? Mathf.Lerp(0.10f, 0.25f, d) : 0f; float roll = (float)motionRandom.NextDouble(); if (allowMovement && roll < verticalChance + diagonalChance) { amplitude = Mathf.Lerp(0.4f, 0.8f, d) * Mathf.Lerp(0.85f, 1.15f, (float)motionRandom.NextDouble()); if (motionRandom.NextDouble() < 0.5) amplitude = -amplitude; motionPeriod = Mathf.Lerp(2.8f, 3.8f, (float)motionRandom.NextDouble()); MovementMode = "Vertical"; if (roll < diagonalChance) { horizontalAmplitude = Mathf.Lerp(0.55f, 1.05f, d); if (motionRandom.NextDouble() < 0.5) horizontalAmplitude = -horizontalAmplitude; MovementMode = "Diagonal"; } }
    }
    public void ReleaseSprites() { if (topShaftSprite != null) UnityEngine.Object.Destroy(topShaftSprite); if (bottomShaftSprite != null) UnityEngine.Object.Destroy(bottomShaftSprite); }
    public Vector2 Step(Vector2 position, float speed, float deltaTime)
    {
        float oldX = horizontalAmplitude * Mathf.Sin(age * 2f * Mathf.PI / motionPeriod);
        age += deltaTime;
        float wave = Mathf.Sin(age * 2f * Mathf.PI / motionPeriod); return new Vector2(position.x - speed * deltaTime + horizontalAmplitude * wave - oldX, originY + amplitude * wave);
    }
}




