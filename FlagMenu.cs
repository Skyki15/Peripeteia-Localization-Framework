using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace LocalizationFramework;

/// <summary>
/// The flag at the top right of the game's start screen: it shows the language in use. A click on it brings up the flags of the
/// other languages, and a click on one of those switches the game over. The pictures are the "flag.png" in the languages' folders.
/// </summary>
internal static class FlagMenu
{
    // Sizes in the start screen's own units: it is always 720 of them high.
    private const float Width = 66, Height = 44, Frame = 2, FromRight = 31, FromTop = 47, ToNext = 14, ToName = 12;
    private const int NameSize = 16;
    /// <summary>No more flags than this below each other: further down is the game's link to X. The rest stands in columns beside them.</summary>
    private const int MostRows = 8;

    private static readonly Dictionary<string, Texture2D> Pictures = new();
    /// <summary>What the clicks do. Kept here because Unity only holds the IL2CPP side of it.</summary>
    private static readonly List<UnityAction> Clicks = new();
    private static GameObject _all, _others;
    private static bool _open;
    private static long _nextLook;
    private static int _failed;

    /// <summary>Every frame while the game's menu exists: puts the flag up when the start screen is there and has none yet.</summary>
    public static void Tick(MainMenu menu)
    {
        long now = Environment.TickCount64;
        if (now < _nextLook || _failed >= 3) return;
        _nextLook = now + 250;
        try
        {
            if (!menu.isOnStartScreen || Util.Alive(_all)) return;
            var screen = menu.startScreenCanvas;
            if (Util.Alive(screen) && screen.activeInHierarchy) Build(screen);
        }
        catch (Exception e)
        {
            _failed++;
            Util.Warn("flag", e);
            Reset();
        }
    }

    /// <summary>After a change of language: takes the flags away, the next look puts them up again with the new one on top.</summary>
    public static void Reset()
    {
        if (Util.Alive(_all)) UnityEngine.Object.Destroy(_all);
        _all = null;
        _nextLook = 0;
    }

    private static void Build(GameObject screen)
    {
        var like = screen.GetComponentInChildren<Text>(true); // the label of one of the game's own buttons
        string current = Plugin.Chosen.Value;
        Clicks.Clear();
        _all = Part("Localization Framework", screen.transform);
        Fill(_all);
        // Above the rest of the screen: the game's HUD has parts in that corner, and an invisible one could take the clicks.
        var layer = _all.AddComponent<Canvas>();
        layer.overrideSorting = true;
        layer.sortingOrder = 50;
        _all.AddComponent<GraphicRaycaster>();

        // The other languages, on a dark sheet over the whole screen: a click anywhere else puts them away again.
        _others = Part("Other languages", _all.transform);
        Fill(_others);
        _others.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);
        OnClick(_others.AddComponent<Button>(), () => Open(false));
        var others = Language.All.Where(l => l != current).ToList();
        var flags = new List<RectTransform>();
        float widest = 0;
        foreach (var language in others)
        {
            flags.Add(Flag(language, _others.transform, like, () => Plugin.Chosen.Value = language, out float name));
            widest = Math.Max(widest, name);
        }
        for (int i = 0; i < flags.Count; i++) flags[i].anchoredPosition = Place(i, flags.Count, widest);
        Open(false);

        Flag(current, _all.transform, like, () => Open(!_open), out _).anchoredPosition = new Vector2(-FromRight, -FromTop);
        var bare = Language.All.Where(l => Picture(l) == null).ToList();
        string Both(string l) => Language.NameOf(l) == l ? l : $"{l} ({Language.NameOf(l)})";
        Plugin.L.LogInfo($"Main menu: the flag shows {Both(current)}, a click offers {(others.Count == 0 ? "nothing else" : string.Join(", ", others.Select(Both)))}" +
            (bare.Count == 0 ? "" : $"; without a flag.png: {string.Join(", ", bare)}"));
    }

    /// <summary>Where the flag with this number in the list stands, from the top right corner of the screen.</summary>
    internal static Vector2 Place(int number, int count, float widestName)
    {
        int columns = (count + MostRows - 1) / MostRows, rows = (count + columns - 1) / columns; // all columns of about the same length
        return new Vector2(
            -FromRight - number / rows * (Width + ToName + widestName + 2 * ToNext),
            -FromTop - (number % rows + 1) * (Height + ToNext));
    }

    private static void Open(bool open)
    {
        _open = open;
        _others.SetActive(open);
    }

    /// <summary>One flag with the name of its language on the left, in that language. Both can be clicked.</summary>
    private static RectTransform Flag(string language, Transform parent, Text like, Action click, out float nameWidth)
    {
        string own = Language.NameOf(language);
        var flag = Part(language, parent);
        var place = flag.GetComponent<RectTransform>();
        place.anchorMin = place.anchorMax = place.pivot = Vector2.one;
        place.sizeDelta = new Vector2(Width + 2 * Frame, Height + 2 * Frame);
        var frame = flag.AddComponent<Image>();
        var button = flag.AddComponent<Button>();
        button.targetGraphic = frame;
        var colors = button.colors;
        colors.normalColor = colors.selectedColor = new Color(0.2f, 0.3f, 0.18f);
        colors.highlightedColor = colors.pressedColor = like.color;
        button.colors = colors;
        OnClick(button, click);

        var inside = Part("Flag", flag.transform);
        var picture = Picture(language);
        if (picture != null)
        {
            // The whole picture, whatever its shape is.
            float scale = Math.Min(Width / picture.width, Height / picture.height);
            inside.GetComponent<RectTransform>().sizeDelta = new Vector2(picture.width * scale, picture.height * scale);
            var image = inside.AddComponent<RawImage>();
            image.texture = picture;
            image.raycastTarget = false;
        }
        else
        {
            inside.GetComponent<RectTransform>().sizeDelta = new Vector2(Width, Height);
            inside.AddComponent<Image>().color = new Color(0.05f, 0.08f, 0.05f);
            var letters = Label(own[..Math.Min(2, own.Length)].ToUpperInvariant(), inside.transform, like, TextAnchor.MiddleCenter);
            Fill(letters.gameObject);
        }

        var name = Label(own, flag.transform, like, TextAnchor.MiddleRight);
        nameWidth = name.preferredWidth;
        var beside = name.GetComponent<RectTransform>();
        beside.anchorMin = beside.anchorMax = new Vector2(0f, 0.5f);
        beside.pivot = new Vector2(1f, 0.5f);
        beside.anchoredPosition = new Vector2(-ToName, 0f);
        beside.sizeDelta = new Vector2(nameWidth, Height);
        // The name and the gaps belong to the button too, so that no click just misses it.
        const float gap = (ToNext - 2 * Frame) / 2;
        frame.raycastPadding = new Vector4(-(ToName + nameWidth), -gap, 0f, -gap);
        return place;
    }

    private static Text Label(string text, Transform parent, Text like, TextAnchor place)
    {
        var label = Part("Text", parent).AddComponent<Text>();
        Patches.LeaveAlone(label); // the name of a language isn't one of the game's texts
        label.font = like.font;
        label.fontSize = NameSize;
        label.color = like.color;
        label.alignment = place;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        label.raycastTarget = false;
        label.text = text;
        return label;
    }

    private static GameObject Part(string name, Transform parent)
    {
        var part = new GameObject(name) { layer = parent.gameObject.layer };
        part.AddComponent<RectTransform>().SetParent(parent, false);
        return part;
    }

    /// <summary>As large as what it is in.</summary>
    private static void Fill(GameObject part)
    {
        var place = part.GetComponent<RectTransform>();
        place.anchorMin = Vector2.zero;
        place.anchorMax = Vector2.one;
        place.sizeDelta = place.anchoredPosition = Vector2.zero;
    }

    private static void OnClick(Button button, Action what)
    {
        var action = DelegateSupport.ConvertDelegate<UnityAction>(new Action(() =>
        {
            try { what(); }
            catch (Exception e) { Util.Warn("flag click", e); }
        }));
        Clicks.Add(action);
        button.onClick.AddListener(action);
    }

    /// <summary>The flag of a language, null if its folder has none (then the first letters of its name stand there).</summary>
    private static Texture2D Picture(string language)
    {
        if (Pictures.TryGetValue(language, out var known)) return known;
        Pictures[language] = null;
        var file = Path.Combine(Language.Root, language, "flag.png");
        if (!File.Exists(file)) return null;
        try
        {
            var picture = new Texture2D(2, 2, TextureFormat.RGBA32, true, false) { name = "Flag " + language, hideFlags = HideFlags.HideAndDontSave };
            ImageConversion.LoadImage(picture, File.ReadAllBytes(file), false); // its answer (worked or not) can't be relied on in this game
            if (picture.width <= 8) throw new InvalidDataException("not a picture (PNG or JPG)");
            picture.wrapMode = TextureWrapMode.Clamp;
            Pictures[language] = picture;
        }
        catch (Exception e) { Plugin.L.LogWarning($"The flag of {language} can't be shown: {e.Message}"); }
        return Pictures[language];
    }
}
