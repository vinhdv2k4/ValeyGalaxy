using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Options.actionButton and the rest: what the farmer can put on another key.</summary>
internal enum GameKey
{
    Interact, UseTool, Menu, Journal, Map, Up, Left, Down, Right, Run, ToolbarSwap,
    Slot1, Slot2, Slot3, Slot4, Slot5, Slot6, Slot7, Slot8, Slot9, Slot10, Slot11, Slot12,
    Emote
}

/// <summary>
/// The key of each action, kept in PlayerPrefs; everything that reads one asks here. The arrow keys, Enter, Esc, Delete
/// and the F keys are fixed.
/// </summary>
internal static class GameKeys
{
    private const string Prefix = "GameKeys.";

    private static readonly Key[] defaults =
    {
        Key.E, Key.Space, Key.I, Key.J, Key.M, Key.W, Key.A, Key.S, Key.D, Key.LeftShift, Key.Tab,
        Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9, Key.Digit0, Key.Minus, Key.Equals,
        Key.Y
    };

    private static Key[] keys;
    private static int listenedFrame = -1;

    /// <summary>GameMenu.forcePreventClose: a new key is being asked for, so no key does its own work, not even in the frame it is given.</summary>
    internal static bool Listening => listenedFrame >= Time.frameCount - 1;
    internal static void KeepListening() => listenedFrame = Time.frameCount;

    internal static bool Pressed(GameKey key) => !Listening && Keyboard.current is { } keyboard && keyboard[Of(key)].wasPressedThisFrame;
    internal static bool Held(GameKey key) => !Listening && Keyboard.current is { } keyboard && keyboard[Of(key)].isPressed;

    internal static Key Of(GameKey key) => (keys ??= Read())[(int)key];

    private static Key[] Read()
    {
        var read = (Key[])defaults.Clone();
        for (int i = 0; i < read.Length; i++)
        {
            var saved = (Key)PlayerPrefs.GetInt(Prefix + (GameKey)i, (int)read[i]);
            if (CanBeSet(saved)) read[i] = saved;
        }
        return read;
    }

    /// <summary>Options.isKeyInUse, the fixed ones too.</summary>
    internal static bool IsInUse(Key key, GameKey asking)
    {
        if (!CanBeSet(key)) return true;
        int at = Array.IndexOf(keys ??= Read(), key);
        return at >= 0 && at != (int)asking;
    }

    private static bool CanBeSet(Key key) => Enum.IsDefined(typeof(Key), key) && key is not (Key.None or Key.Escape or Key.Enter or Key.NumpadEnter or Key.Delete or
        Key.LeftArrow or Key.RightArrow or Key.UpArrow or Key.DownArrow or Key.IMESelected) && key is < Key.F1 or > Key.F12;

    internal static void Set(GameKey action, Key key)
    {
        (keys ??= Read())[(int)action] = key;
        PlayerPrefs.SetInt(Prefix + action, (int)key);
        PlayerPrefs.Save();
    }

    /// <summary>Options.setControlsToDefault.</summary>
    internal static void Reset()
    {
        foreach (GameKey action in Enum.GetValues(typeof(GameKey))) PlayerPrefs.DeleteKey(Prefix + action);
        PlayerPrefs.Save();
        keys = null;
    }

    internal static string NameOf(GameKey action)
    {
        Key key = Of(action);
        string name = key switch
        {
            Key.Space => "Phím cách",
            Key.LeftShift => "Shift trái",
            Key.RightShift => "Shift phải",
            Key.LeftCtrl => "Ctrl trái",
            Key.RightCtrl => "Ctrl phải",
            Key.LeftAlt => "Alt trái",
            Key.RightAlt => "Alt phải",
            >= Key.Digit1 and <= Key.Digit9 => ((int)key - (int)Key.Digit1 + 1).ToString(),
            Key.Digit0 => "0",
            _ => Keyboard.current?[key].displayName ?? key.ToString()
        };
        return action switch { GameKey.UseTool => "Chuột trái, " + name, GameKey.Interact => "Chuột phải, " + name, _ => name };
    }
}
