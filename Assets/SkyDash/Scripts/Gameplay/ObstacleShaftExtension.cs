using UnityEngine;
public static class ObstacleShaftExtension
{
    public static Sprite Add(Transform root, BoxCollider2D box, bool upper)
    {
        Transform tower = box.transform;
        SpriteRenderer source = tower.GetComponent<SpriteRenderer>();
        if (source == null || source.sprite == null || source.sprite.packed) { Debug.LogWarning("Tower extension skipped"); return null; }
        Sprite original = source.sprite;
        Rect rect = original.rect;
        float ppu = original.pixelsPerUnit;
        float sign = (root.InverseTransformVector(tower.TransformVector(Vector3.up)).y > 0f) == upper ? 1f : -1f;
        bool textureTop = (sign > 0f) != source.flipY;
        float strip = Mathf.Clamp(Mathf.Round(rect.height * 0.035f), 1f, 8f);
        float inset = Mathf.Round(rect.height * 0.15f);
        Rect crop = new Rect(rect.x, textureTop ? rect.yMax - inset - strip : rect.yMin + inset, rect.width, strip);
        Sprite shaft = Sprite.Create(original.texture, crop, new Vector2(0.5f, 0.5f), ppu, 0, SpriteMeshType.FullRect);
        float scale = Mathf.Max(0.01f, tower.TransformVector(Vector3.up).magnitude);
        float length = 4f / scale;
        float overlap = 0.22f / scale;
        float centerX = (rect.width * 0.5f - original.pivot.x) / ppu;
        if (source.flipX) centerX = -centerX;
        float edge = sign > 0f ? (source.flipY ? original.pivot.y : rect.height - original.pivot.y) / ppu : -(source.flipY ? rect.height - original.pivot.y : original.pivot.y) / ppu;
        GameObject extension = new GameObject("Outer Shaft");
        extension.layer = tower.gameObject.layer;
        extension.transform.SetParent(tower, false);
        extension.transform.localPosition = new Vector3(centerX, edge + sign * (length - overlap) * 0.5f, 0f);
        extension.transform.localScale = new Vector3(1f, (length + overlap) / (strip / ppu), 1f);
        SpriteRenderer sr = extension.AddComponent<SpriteRenderer>();
        sr.sprite = shaft; sr.sharedMaterial = source.sharedMaterial; sr.color = source.color; sr.sortingLayerID = source.sortingLayerID; sr.sortingOrder = source.sortingOrder + 1; sr.flipX = source.flipX; sr.flipY = source.flipY;
        box.offset += Vector2.up * sign * length * 0.5f;
        box.size += Vector2.up * length;
        return shaft;
    }
}
