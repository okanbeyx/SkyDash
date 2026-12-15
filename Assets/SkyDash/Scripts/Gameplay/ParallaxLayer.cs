using UnityEngine;
[RequireComponent(typeof(SpriteRenderer))]
public sealed class ParallaxLayer : MonoBehaviour
{
    [SerializeField] private BirdController player;
    [SerializeField] private float scrollSpeed = 0.5f;
    [SerializeField] private ObstaclePool obstaclePool;
    private Transform[] tiles;
    private float[] offsets;
    private float width, totalWidth, phase, scaleX, baseCenter;
    private void Start()
    {
        var source = GetComponent<SpriteRenderer>();
        if (source.sprite == null || player == null) { enabled = false; return; }
        if (obstaclePool == null) obstaclePool = FindFirstObjectByType<ObstaclePool>();
        var sprite = source.sprite;
        width = sprite.rect.width / sprite.pixelsPerUnit;
        scaleX = Mathf.Abs(transform.lossyScale.x);
        if (width <= 0f || scaleX <= 0f) { enabled = false; return; }
        float center = (sprite.rect.width * 0.5f - sprite.pivot.x) / sprite.pixelsPerUnit;
        baseCenter = source.flipX ? -center : center;
        var cam = Camera.main;
        float viewWidth = cam != null ? cam.orthographicSize * 2f * Mathf.Max(cam.aspect, 3.6f) : 36f;
        int count = Mathf.Max(4, Mathf.CeilToInt(viewWidth / (width * scaleX)) + 4);
        if (count % 2 != 0) count++;
        tiles = new Transform[count];
        offsets = new float[count];
        totalWidth = count * width;
        for (int i = 0; i < count; i++)
        {
            var tile = new GameObject("Tile " + i);
            tile.transform.SetParent(transform, false);
            var sr = tile.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sharedMaterial = source.sharedMaterial;
            sr.color = source.color;
            sr.sortingLayerID = source.sortingLayerID;
            sr.sortingOrder = source.sortingOrder;
            sr.flipY = source.flipY;
            sr.flipX = source.flipX ^ (((i - count / 2) & 1) != 0);
            offsets[i] = sr.flipX ? -center : center;
            tiles[i] = tile.transform;
        }
        source.enabled = false;
        PositionTiles();
    }
    private void LateUpdate()
    {
        if (tiles == null || !player.IsAlive || !player.HasStarted) return;
        phase = Mathf.Repeat(phase + scrollSpeed * (obstaclePool != null ? obstaclePool.SpeedMultiplier : 1f) * Time.deltaTime / scaleX, totalWidth);
        PositionTiles();
    }
    private void PositionTiles()
    {
        for (int i = 0; i < tiles.Length; i++)
        {
            float x = Mathf.Repeat(i * width - phase + width * 0.5f, totalWidth) - totalWidth * 0.5f - width * 0.5f;
            tiles[i].localPosition = new Vector3(baseCenter + x - offsets[i], 0f, 0f);
        }
    }
}

