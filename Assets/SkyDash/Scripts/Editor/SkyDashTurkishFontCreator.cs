#if UNITY_EDITOR
using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

// Create a separate static TMP fallback once in the primary editor.
// Never write to Jersey10's original SDF, materials, scenes or TMP settings.
public static class SkyDashTurkishFontCreator
{
    private const string Folder = "Assets/SkyDash/Resources/SkyDashLocalization";
    private const string FontPath = Folder + "/Jersey10TurkishFallback.asset";
    private const string Characters = "\u00C7\u00D6\u00DC\u011E\u0130\u015E\u00E7\u00F6\u00FC\u011F\u0131\u015F";

    [MenuItem("SkyDash/Create Turkish Font")]
    public static void Create()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("Stop Play Mode before creating the Turkish font.");
            return;
        }
        if (Environment.GetCommandLineArgs().Any(arg => arg == "-scenarioClone"))
        {
            Debug.LogWarning("Create the font in the primary Editor, not Player 2.");
            return;
        }
        TMP_FontAsset previous = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (previous != null)
        {
            if (!Characters.All(c => previous.HasCharacter(c)))
                Debug.LogError("SKYDASH TURKISH FONT: existing fallback is missing required glyphs.");
            else
                Debug.Log("SKYDASH TURKISH FONT READY | " + FontPath);
            return;
        }

        if (AssetDatabase.LoadMainAssetAtPath(FontPath) != null)
        {
            Debug.LogError("SKYDASH TURKISH FONT: target path is already occupied.");
            return;
        }

        Font source = AssetDatabase.FindAssets("Jersey10 t:Font")
            .Select(AssetDatabase.GUIDToAssetPath)
            .Select(AssetDatabase.LoadAssetAtPath<Font>)
            .FirstOrDefault(font => font != null &&
                font.name.Replace(" ", "").StartsWith("Jersey10", StringComparison.OrdinalIgnoreCase));
        if (source == null)
        {
            Debug.LogError("SKYDASH TURKISH FONT: Jersey10 source Font (.ttf) not found.");
            return;
        }

        TMP_FontAsset asset = TMP_FontAsset.CreateFontAsset(source, 90, 9, GlyphRenderMode.SDFAA,
            1024, 1024);
        if (asset == null)
        {
            Debug.LogError("SKYDASH TURKISH FONT: TMP could not create the asset.");
            return;
        }
        asset.name = "Jersey10 Turkish Fallback";
        if (!asset.TryAddCharacters(Characters, out string missing))
        {
            Debug.LogError("SKYDASH TURKISH FONT: source font is missing characters: " + missing);
            UnityEngine.Object.DestroyImmediate(asset);
            return;
        }
        // Static is enum value zero; use type inference across TMP versions.
        asset.atlasPopulationMode = default;
        if (!AssetDatabase.IsValidFolder("Assets/SkyDash/Resources"))
            AssetDatabase.CreateFolder("Assets/SkyDash", "Resources");
        if (!AssetDatabase.IsValidFolder(Folder))
            AssetDatabase.CreateFolder("Assets/SkyDash/Resources", "SkyDashLocalization");

        AssetDatabase.CreateAsset(asset, FontPath);
        asset.material.name = "Jersey10 Turkish Fallback Material";
        asset.material.hideFlags = HideFlags.None;
        AssetDatabase.AddObjectToAsset(asset.material, asset);
        for (int i = 0; i < asset.atlasTextures.Length; i++)
        {
            Texture2D texture = asset.atlasTextures[i];
            if (texture == null) continue;
            texture.name = "Jersey10 Turkish Atlas " + i;
            texture.hideFlags = HideFlags.None;
            AssetDatabase.AddObjectToAsset(texture, asset);
        }
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssets();
        AssetDatabase.ImportAsset(FontPath);
        TMP_FontAsset saved = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (saved == null || !Characters.All(c => saved.HasCharacter(c)))
        {
            Debug.LogError("SKYDASH TURKISH FONT: saved glyph verification failed.");
            return;
        }
        Debug.Log("SKYDASH TURKISH FONT READY | " + FontPath);
    }
}
#endif
