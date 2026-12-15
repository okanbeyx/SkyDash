using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

// Per-client language preference. English is the default; no network values are translated.
public static class SkyDashLanguage
{
    private const string LanguageKey = "SkyDash.Settings.Language";
    private static readonly Dictionary<string, string> translations =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        { "SCORE:", "SKOR:" },
        { "BEST:", "REKOR:" },
        { "HIGH SCORE:", "EN Y\xdcKSEK SKOR:" },
        { "GAME PAUSED", "OYUN DURAKLATILDI" },
        { "PAUSE MENU", "DURAKLATMA MEN\xdcS\xdc" },
        { "PRESS SPACE TO JUMP", "ZIPLAMAK \u0130\xc7\u0130N SPACE TU\u015eUNA BAS" },
        { "START", "BA\u015eLA" },
        { "SETTINGS", "AYARLAR" },
        { "SINGLEPLAYER", "TEK OYUNCU" },
        { "SINGLE PLAYER", "TEK OYUNCU" },
        { "MULTIPLAYER", "\u00c7OK OYUNCULU" },
        { "MULTI PLAYER", "\u00c7OK OYUNCULU" },
        { "EXIT", "\u00c7IKI\u015e" },
        { "QUIT", "\u00c7IKI\u015e" },
        { "BACK", "GER\u0130" },
        { "SAVE", "KAYDET" },
        { "SAVE & BACK", "KAYDET VE D\u00d6N" },
        { "LANGUAGE", "D\u0130L" },
        { "MASTER VOLUME", "GENEL SES" },
        { "MUSIC VOLUME", "M\u00DCZ\u0130K SES\u0130" },
        { "BUTTON SOUNDS", "TU\u015E SESLER\u0130" },
        { "GAME SOUNDS", "OYUN SESLER\u0130" },
        { "SFX VOLUME", "EFEKT SES\u0130" },
        { "DISPLAY MODE", "EKRAN MODU" },
        { "RESOLUTION", "\u00c7\u00d6Z\u00dcN\u00dcRL\u00dcK" },
        { "WINDOWED", "PENCEREL\u0130" },
        { "FULLSCREEN", "TAM EKRAN" },
        { "DISPLAY SETTINGS APPLY IN WINDOWS BUILD", "EKRAN AYARLARI WINDOWS S\u00dcR\u00dcM\u00dcNDE GE\u00c7ERL\u0130" },
        { "CHANGES PREVIEW LIVE", "DE\u011e\u0130\u015e\u0130KL\u0130KLER ANINDA UYGULANIR" },
        { "UNSAVED | DISPLAY IN WINDOWS BUILD", "KAYDED\u0130LMED\u0130 | EKRAN: WINDOWS S\u00dcR\u00dcM\u00dc" },
        { "UNSAVED CHANGES", "KAYDED\u0130LMEM\u0130\u015e DE\u011e\u0130\u015e\u0130KL\u0130KLER" },
        { "SAVED | DISPLAY IN WINDOWS BUILD", "KAYDED\u0130LD\u0130 | EKRAN: WINDOWS S\u00dcR\u00dcM\u00dc" },
        { "SETTINGS SAVED", "AYARLAR KAYDED\u0130LD\u0130" },
        { "ENTER USERNAME:", "KULLANICI ADI:" },
        { "ENTER USERNAME", "KULLANICI ADI" },
        { "ENTER CODE:", "ODA KODU:" },
        { "ENTER CODE", "ODA KODU" },
        { "CREATE ROOM", "ODA KUR" },
        { "JOIN ROOM", "ODAYA KATIL" },
        { "LEAVE ROOM", "ODADAN \u00c7IK" },
        { "CLOSE ROOM", "ODAYI KAPAT" },
        { "ROOM CODE:", "ODA KODU:" },
        { "READY TO CONNECT", "BA\u011eLANMAYA HAZIR" },
        { "CONNECTING...", "BA\u011eLANIYOR..." },
        { "CONNECTION FAILED", "BA\u011eLANTI BA\u015eARISIZ" },
        { "ENTER USERNAME (2-16)", "KULLANICI ADI G\u0130R (2-16)" },
        { "CREATING ROOM...", "ODA KURULUYOR..." },
        { "CREATE FAILED - RETRY", "ODA KURULAMADI - TEKRAR DENE" },
        { "JOINING ROOM...", "ODAYA KATILINIYOR..." },
        { "JOIN FAILED - CHECK CODE", "KATILIM BA\u015eARISIZ - KODU KONTROL ET" },
        { "LEAVING ROOM...", "ODADAN \u00c7IKILIYOR..." },
        { "LEAVE FAILED", "ODADAN \u00c7IKILAMADI" },
        { "ROOM CLOSED", "ODA KAPATILDI" },
        { "MAIN MENU SCENE NOT AVAILABLE", "ANA MEN\u00dc BULUNAMADI" },
        { "NETWORK STILL ACTIVE - RETRY", "BA\u011eLANTI A\u00c7IK - TEKRAR DENE" },
        { "RETURNING TO MAIN MENU...", "ANA MEN\u00dcYE D\u00d6N\u00dcL\u00dcYOR..." },
        { "CONNECTED", "BA\u011eLANDI" },
        { "UPDATING...", "G\u00dcNCELLEN\u0130YOR..." },
        { "RETRY", "TEKRAR DENE" },
        { "UNREADY", "HAZIR DE\u011e\u0130L\u0130M" },
        { "READY", "HAZIR" },
        { "NOT READY", "HAZIR DE\u011e\u0130L" },
        { "RETRY START", "TEKRAR BA\u015eLAT" },
        { "START GAME", "OYUNU BA\u015eLAT" },
        { "PLAYERS:", "OYUNCULAR:" },
        { "PLAYER", "OYUNCU" },
        { "YOU", "SEN" },
        { "HOST", "KURUCU" },
        { "HOST / ", "KURUCU / " },
        { "GET READY", "HAZIR OL" },
        { "GO!", "BA\u015eLA!" },
        { "GO", "BA\u015eLA" },
        { "SCORE", "SKOR" },
        { "BEST", "REKOR" },
        { "HIGH SCORE", "EN Y\u00dcKSEK SKOR" },
        { "BEST SCORE", "REKOR" },
        { "NEW BEST", "YEN\u0130 REKOR" },
        { "NEW HIGH SCORE", "YEN\u0130 REKOR" },
        { "GAME OVER", "OYUN B\u0130TT\u0130" },
        { "PLAY AGAIN", "TEKRAR OYNA" },
        { "TRY AGAIN", "TEKRAR DENE" },
        { "RESTART", "TEKRAR OYNA" },
        { "MAIN MENU", "ANA MEN\u00dc" },
        { "PAUSED", "DURAKLATILDI" },
        { "PAUSE", "DURAKLAT" },
        { "RESUME", "DEVAM ET" },
        { "CONTINUE", "DEVAM ET" },
        { "PRESS SPACE", "SPACE TU\u015eUNA BAS" },
        { "PRESS SPACE TO FLAP", "ZIPLAMAK \u0130\u00c7\u0130N SPACE TU\u015eUNA BAS" },
        { "PRESS SPACE TO START", "BA\u015eLAMAK \u0130\u00c7\u0130N SPACE TU\u015eUNA BAS" },
        { "SPACE TO FLAP", "SPACE \u0130LE ZIPLA" },
        { "LEADERBOARD", "SIRALAMA" },
        { "ALIVE", "HAYATTA" },
        { "OUT", "ELEND\u0130" },
        { "ELIMINATED - SPECTATING", "ELEND\u0130N - \u0130ZL\u0130YORSUN" },
        { "MATCH OVER", "MA\u00c7 B\u0130TT\u0130" },
        { "WINNER:", "KAZANAN:" },
        { "DRAW:", "BERABERE:" },
        { "PLAYERS", "OYUNCU" },
        { "POINTS", "PUAN" },
        { "HOST CLOSES THE ROOM FOR EVERYONE", "KURUCU ODAYI HERKES \u0130\u00c7\u0130N KAPATIR" },
        { "RETURN TO MULTIPLAYER MENU", "\u00c7OK OYUNCULU MEN\u00dcYE D\u00d6N" },
        { "RETRY EXIT", "\u00c7IKI\u015eI TEKRAR DENE" },
        { "LEAVING...", "\u00c7IKILIYOR..." },
        { "CONNECTION LOST", "BA\u011eLANTI KOPTU" },
        { "RETURN TO MENU", "MEN\u00dcYE D\u00d6N" },
        { "ONLINE LOBBY SCENE NOT AVAILABLE", "\u00c7OK OYUNCULU LOB\u0130 BULUNAMADI" },
        { "CLOSING CONNECTION...", "BA\u011eLANTI KAPATILIYOR..." },
        { "EXIT FAILED - RETRY", "\u00c7IKI\u015e BA\u015eARISIZ - TEKRAR DENE" },
        { "NETWORK SHUTDOWN TIMEOUT - RETRY", "BA\u011eLANTI KAPANMADI - TEKRAR DENE" },
    };
    private static readonly Dictionary<TMP_Text, string> sceneLabels =
        new Dictionary<TMP_Text, string>();
    private static TMP_FontAsset fallback;
    public static bool IsTurkish { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetState()
    {
        SceneManager.sceneLoaded -= SceneLoaded;
        sceneLabels.Clear();
        fallback = null;
        IsTurkish = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        IsTurkish = PlayerPrefs.GetInt(LanguageKey, 0) == 1;
        fallback = Resources.Load<TMP_FontAsset>("SkyDashLocalization/Jersey10TurkishFallback");
        if (fallback != null)
        {
            // Static glyphs only: do not regenerate or modify a live font atlas.
            var list = TMP_Settings.fallbackFontAssets;
            if (list != null && !list.Contains(fallback)) list.Add(fallback);
        }
        else
            Debug.LogWarning("SKYDASH LANGUAGE: Turkish font fallback missing. Run SkyDash > Create Turkish Font in the main Editor.");
        SceneManager.sceneLoaded += SceneLoaded;
    }

    public static string Text(string english)
    {
        if (!IsTurkish || string.IsNullOrEmpty(english)) return english;
        return translations.TryGetValue(english, out string value) ? value : english;
    }

    public static void Preview(bool turkish)
    {
        IsTurkish = turkish;
        foreach (var entry in sceneLabels)
            if (entry.Key != null) entry.Key.text = Text(entry.Value);
    }

    public static void Save()
    {
        PlayerPrefs.SetInt(LanguageKey, IsTurkish ? 1 : 0);
        PlayerPrefs.Save();
        Debug.Log("SKYDASH LANGUAGE SAVED | " + (IsTurkish ? "TR" : "EN"));
    }

    public static void AttachFallback(TMP_Text label)
    {
        if (label == null || fallback == null || label.font == null || label.font == fallback) return;
        // Usually the global fallback suffices. If the TMP settings list is
        // unavailable, attach the already baked asset to the in-memory font.
        if (TMP_Settings.fallbackFontAssets != null) return;
        var list = label.font.fallbackFontAssetTable;
        if (list == null) label.font.fallbackFontAssetTable = list = new List<TMP_FontAsset>();
        if (!list.Contains(fallback)) list.Add(fallback);
    }

    private static void SceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single) sceneLabels.Clear();
        if (!scene.isLoaded || (scene.name != "MainMenu" && scene.name != "OnlineLobby" &&
            scene.name != "Game" && scene.name != "OnlineGame")) return;
        foreach (GameObject root in scene.GetRootGameObjects())
        foreach (TMP_Text label in root.GetComponentsInChildren<TMP_Text>(true))
        {
            AttachFallback(label);
            // Never treat an input's typed value as a translation key.
            // OnlineSessionManager explicitly sets its two placeholders.
            if (label.GetComponentInParent<TMP_InputField>(true) != null) continue;
            string original = label.text;
            if (string.IsNullOrWhiteSpace(original)) continue;
            // OnlineGame dynamic text (names, standings) is translated at its
            // display source, never by this static scene-caption pass.
            if (scene.name != "OnlineGame" && translations.ContainsKey(original.Trim()))
            {
                sceneLabels[label] = original.Trim();
                label.text = Text(original.Trim());
            }
        }
    }

    public static string LobbyStatus(string value)
    {
        if (!IsTurkish || string.IsNullOrEmpty(value)) return value;
        const string prefix = "ROOM CODE: ";
        if (value.StartsWith(prefix, StringComparison.Ordinal))
            return Text("ROOM CODE:") + " " + value.Substring(prefix.Length);
        return Text(value);
    }

    // Offline text contains no player-provided strings. Preserve numeric values
    // while translating the labels of SCORE/BEST result lines.
    public static string Offline(string value)
    {
        if (!IsTurkish || string.IsNullOrEmpty(value)) return value;
        string exact = Text(value);
        if (!string.Equals(exact, value, StringComparison.Ordinal)) return exact;
        return Regex.Replace(value, @"(?im)(?<![A-Z])(HIGH SCORE|BEST SCORE|NEW HIGH SCORE|NEW BEST|SCORE|BEST)(?=\s*:|\s+\d)",
            match => Text(match.Value));
    }

    // Network snapshots remain the original English wire format.
    // Translate fixed delimiters only, preserving names/scores exactly.
    public static string ResultHeading(string heading)
    {
        if (!IsTurkish || string.IsNullOrEmpty(heading)) return heading;
        const string winner = "WINNER: ";
        if (heading.StartsWith(winner, StringComparison.Ordinal))
            return Text("WINNER:") + " " + heading.Substring(winner.Length);
        Match draw = Regex.Match(heading, @"^DRAW: (\d+) PLAYERS  \|  (\d+) POINTS$");
        if (draw.Success)
            return Text("DRAW:") + " " + draw.Groups[1].Value + " " + Text("PLAYERS") +
                "  |  " + draw.Groups[2].Value + " " + Text("POINTS");
        return Text(heading);
    }

    public static string ResultBody(string body)
    {
        if (!IsTurkish || string.IsNullOrEmpty(body)) return body;
        // Player names cannot contain parentheses or pipes under the existing
        // validator. Only translate the local-player marker before the separator.
        return body.Replace(" (YOU)   |   ", " (" + Text("YOU") + ")   |   ");
    }
}
