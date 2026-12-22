using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>Options: the settings of the options page that the game itself asks for, kept in PlayerPrefs.</summary>
internal static class GameOptions
{
    // Options.whichOption's switches by our own names; the value after a name is Options.setToDefaults'.
    internal const string AutoRun = "AutoRun", ToolHitAlways = "ToolHitAlways", ToolHitStill = "ToolHitStill", LegacySlingshot = "LegacySlingshot",
        DialogueTyping = "DialogueTyping", MuteAnimals = "MuteAnimals", ScreenFlash = "ScreenFlash", MenuBackgrounds = "MenuBackgrounds";

    private const string Prefix = "GameMenu.";
    private static readonly Dictionary<string, bool> flags = new();
    private static float? uiScale, snow;
    private static int? biteChime;

    internal static bool Is(string name)
    {
        if (!flags.TryGetValue(name, out bool on))
            flags[name] = on = PlayerPrefs.GetInt(Prefix + name, name is AutoRun or ToolHitStill or DialogueTyping or ScreenFlash ? 1 : 0) != 0;
        return on;
    }

    internal static void Set(string name, bool on)
    {
        flags[name] = on;
        PlayerPrefs.SetInt(Prefix + name, on ? 1 : 0);
        PlayerPrefs.Save();
    }

    /// <summary>desiredUIScale, 0.75 to 1.5.</summary>
    internal static float UiScale
    {
        get => uiScale ??= Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "UiScale", 1f), 0.75f, 1.5f);
        set => PlayerPrefs.SetFloat(Prefix + "UiScale", (uiScale = value).Value);
    }

    internal static float SnowTransparency
    {
        get => snow ??= Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Snow", 1f));
        set => PlayerPrefs.SetFloat(Prefix + "Snow", (snow = value).Value);
    }

    /// <summary>Farmer.biteChime: -1 the default, else 0 to 3.</summary>
    internal static int BiteChime
    {
        get => biteChime ??= PlayerPrefs.GetInt(Prefix + "BiteChime", -1);
        set => PlayerPrefs.SetInt(Prefix + "BiteChime", (biteChime = value).Value);
    }

    /// <summary>Farmer.PlayFishBiteChime.</summary>
    internal static void PlayBiteChime() => GameAudio.Play(BiteChime <= 0 ? "fishBite" : "fishBite_alternate_" + (BiteChime - 1));
}

/// <summary>Game1.takeMapScreenshot: the whole map at a scale, as a picture in the game's own folder.</summary>
internal static class MapScreenshot
{
    private const int Tile = 64;
    private static bool busy;

    internal static string Folder => Path.Combine(Application.persistentDataPath, "Screenshots");

    internal static void Take(MonoBehaviour host, float scale)
    {
        if (!busy && Camera.main != null) host.StartCoroutine(Photograph(scale));
    }

    private static IEnumerator Photograph(float scale)
    {
        Camera main = Camera.main;
        var follow = main.GetComponent<CameraFollow>();
        if (follow == null || follow.ShownMap is not { } map) yield break;
        busy = true;
        yield return new WaitForEndOfFrame();
        Texture2D picture = null;
        string name = null;
        var host = new GameObject("Map screenshot camera");
        try
        {
            // A picture too big for the card is made smaller, a quarter at a time.
            while (scale > 0.25f && Mathf.Max(map.size.x, map.size.y) * Tile * scale > SystemInfo.maxTextureSize) scale -= 0.25f;
            int width = Mathf.RoundToInt(map.size.x * Tile * scale), height = Mathf.RoundToInt(map.size.y * Tile * scale);
            var target = RenderTexture.GetTemporary(width, height, 24);
            var camera = host.AddComponent<Camera>();
            camera.CopyFrom(main);
            camera.enabled = false;
            camera.targetTexture = target;
            camera.orthographicSize = map.size.y / 2f;
            camera.aspect = width / (float)height;
            camera.transform.position = new Vector3(map.center.x, map.center.y, main.transform.position.z);
            camera.Render();
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = target;
            picture = new Texture2D(width, height, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            picture.Apply();
            RenderTexture.active = before;
            camera.targetTexture = null;
            RenderTexture.ReleaseTemporary(target);

            string farmer = string.Concat((StartupSession.Farmer?.name ?? "farmer").Split(Path.GetInvalidFileNameChars()));
            DateTime now = DateTime.Now;
            name = $"{farmer}_{now.Month}-{now.Day}-{now.Year}_{(int)now.TimeOfDay.TotalMilliseconds}.png";
            Directory.CreateDirectory(Folder);
            File.WriteAllBytes(Path.Combine(Folder, name), picture.EncodeToPNG());
        }
        catch (Exception error)
        {
            Debug.LogWarning("Map screenshot: " + error.Message);
            name = null;
        }
        finally
        {
            UnityEngine.Object.Destroy(host);
            if (picture != null) UnityEngine.Object.Destroy(picture);
            busy = false;
        }
        if (name != null) HudToast.Show(name);
    }

    internal static void OpenFolder()
    {
        Directory.CreateDirectory(Folder);
        Application.OpenURL("file:///" + Folder.Replace('\\', '/'));
    }
}
