using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using VIDE_Data;

namespace LocalizationFramework;

/// <summary>
/// The game keeps its English texts all the time. Only while a text is being drawn (or measured) it is swapped for the
/// translation, and right afterwards the English one is back. So the game's own code, which reads some of its texts back, and
/// other mods, which look for English names, never notice.
/// There are two exceptions: the dialogue box types a line letter by letter, so it gets the translated line from the start, and the
/// signs in the levels keep their translation (see Signs). Conversations in people's own maps aren't translated (see MapTalks).
/// </summary>
internal static class Patches
{
    private static Harmony _harmony;

    /// <summary>
    /// Text parts to leave alone (address and number of the object, because an address is used again later): the ones the dialogue
    /// box types into, which hold half a translated line most of the time, the ones the player types into, like a save's name,
    /// the names of the languages next to their flags, and conversations in people's own maps.
    /// </summary>
    private static readonly Dictionary<IntPtr, int> LeftAlone = new();
    /// <summary>Translated lines the dialogue box has got: a click to skip sends the same line through again.</summary>
    private static readonly HashSet<string> Given = new();
    /// <summary>
    /// Text parts that hold their translation at this moment, and which. Can be several: while one is measured, the font may need
    /// room for a new letter, and then the game draws all texts in that font again, this one too.
    /// </summary>
    private static readonly Dictionary<IntPtr, string> Swapped = new();
    private static bool _chatter;

    public static void Apply()
    {
        _harmony = new Harmony(Plugin.Guid);
        var pre = Method(nameof(TextPre));
        var post = Method(nameof(TextPost));
        int text = 0;
        if (TryPatch(AccessTools.Method(typeof(Text), nameof(Text.OnPopulateMesh), new[] { typeof(VertexHelper) }), Method(nameof(DrawPre)), Method(nameof(DrawPost)))) text++;
        if (TryPatch(AccessTools.PropertyGetter(typeof(Text), nameof(Text.preferredWidth)), pre, post)) text++;
        if (TryPatch(AccessTools.PropertyGetter(typeof(Text), nameof(Text.preferredHeight)), pre, post)) text++;
        bool mesh = TryPatch(AccessTools.Method(typeof(TMP_Text), nameof(TMP_Text.ParseInputText)), Method(nameof(MeshPre)), Method(nameof(MeshPost)));
        bool size = TryPatch(AccessTools.Method(typeof(TMP_Text), nameof(TMP_Text.GetPreferredValues), new[] { typeof(string), typeof(float), typeof(float) }), Method(nameof(SizePre)), null);
        bool typing = TryPatch(AccessTools.Method(typeof(TextAnimation), nameof(TextAnimation.setText)), Method(nameof(TypingPre)), Method(nameof(TypingPost)));
        bool chatter = TryPatch(AccessTools.Method(typeof(videmarkov), nameof(videmarkov.invokechangetext)), Method(nameof(ChatterPre)), Method(nameof(ChatterPost)));
        TryPatch(AccessTools.Method(typeof(TextAnimation), nameof(TextAnimation.OnStart)), null, Method(nameof(TypingPost)));
        bool entry = TryPatch(AccessTools.Method(typeof(InputField), nameof(InputField.UpdateLabel)), Method(nameof(EntryPre)), null);
        bool flag = TryPatch(AccessTools.Method(typeof(MainMenu), nameof(MainMenu.Update)), null, Method(nameof(MenuPost)));
        bool notes = TryPatch(AccessTools.Method(typeof(newspaper), nameof(newspaper.readobject)), null, Method(nameof(NotePost)));
        bool signs = TryPatch(AccessTools.PropertySetter(typeof(TextMesh), nameof(TextMesh.text)), Method(nameof(SignPre)), null);
        bool level = TryPatch(AccessTools.Method(typeof(SceneManager), nameof(SceneManager.Internal_SceneLoaded)), null, Method(nameof(LevelPost)));
        bool talks = TryPatch(AccessTools.Method(typeof(UIConversationPanel), nameof(UIConversationPanel.displayConversation)), Method(nameof(TalkPre)), null);
        bool diary = TryPatch(AccessTools.Method(typeof(QuestLog), nameof(QuestLog.clickDialogItem)), Method(nameof(DiaryPre)), Method(nameof(DiaryPost)))
            && TryPatch(AccessTools.Method(typeof(VD), nameof(VD.GetNodeData), new[] { typeof(string), typeof(int), typeof(bool) }), Method(nameof(DiaryLinePre)), null);
        Plugin.L.LogInfo($"Hooks: text={text}/3 menu text={mesh} text size={size} dialogue={typing} chatter={chatter} text entry={entry} flag={flag} notes={notes} signs={signs} level={level} map talks={talks} in the diary={diary}");
    }

    /// <summary>This text part is never translated.</summary>
    public static void LeaveAlone(Graphic text)
    {
        if (text is not null) LeftAlone[text.Pointer] = text.GetInstanceID();
    }

    private static bool IsLeftAlone(Graphic text) => LeftAlone.TryGetValue(text.Pointer, out int id) && id == text.GetInstanceID();

    private static void MenuPost(MainMenu __instance) => FlagMenu.Tick(__instance);

    private static void NotePost(newspaper __instance)
    {
        try { NoteFont.Choose(__instance); }
        catch (Exception e) { Util.Warn("note font", e); }
    }

    private static HarmonyMethod Method(string name) => new(typeof(Patches), name);

    private static bool TryPatch(MethodBase method, HarmonyMethod prefix, HarmonyMethod postfix)
    {
        if (method == null) return false;
        try
        {
            _harmony.Patch(method, prefix, postfix);
            return true;
        }
        catch (Exception e)
        {
            Plugin.L.LogError($"Hook {method.DeclaringType?.Name}.{method.Name} failed: {e.Message}");
            return false;
        }
    }

    // ------------------------------------------------------------------ prompts, HUD, dialogues

    private static void TextPre(Text __instance, out (string English, float? Lines) __state)
    {
        __state = default;
        var words = Language.Words;
        if (words == null || IsSwapped(__instance)) return;
        long start = Stopwatch.GetTimestamp();
        try
        {
            bool asian = words.Asian;
            if (asian) AsianText.Prefer(__instance.m_FontData?.m_Font, words);
            if (IsLeftAlone(__instance) || MapTalks.Shows(__instance)) return;
            var english = __instance.m_Text;
            var other = words.Of(english);
            if (other == null) return;
            if (other.IndexOf(Words.FixedSpace) >= 0 && __instance.m_FontData?.m_Font?.name == Words.WhiteRabbit) other = Words.Straight(other);
            __instance.m_Text = other;
            Swapped[__instance.Pointer] = other;
            __state.English = english;
            if (asian) __state.Lines = AsianText.Spread(__instance.m_FontData);
            Shown.Count("HUD", english, other);
        }
        catch (Exception e) { Util.Warn("text", e); }
        finally { Shown.Spent(start); }
    }

    private static void TextPost(Text __instance, (string English, float? Lines) __state)
    {
        if (__state.English == null) return;
        __instance.m_Text = __state.English;
        if (__state.Lines is { } lines) __instance.m_FontData.m_LineSpacing = lines;
        Swapped.Remove(__instance.Pointer);
    }

    private static bool IsSwapped(Text text) => Swapped.TryGetValue(text.Pointer, out var other) && other == text.m_Text;

    /// <summary>Drawing: as above, and a translation that is too long for its box gets smaller letters instead of losing its last lines.</summary>
    private static void DrawPre(Text __instance, out ((string English, float? Lines) Before, int Smallest, int Largest, bool Fitted) __state)
    {
        __state = default;
        TextPre(__instance, out __state.Before);
        if (__state.Before.English == null && !IsSwapped(__instance)) return;
        try
        {
            var look = __instance.m_FontData;
            if (look == null || look.m_BestFit || look.m_VerticalOverflow != VerticalWrapMode.Truncate || look.m_HorizontalOverflow != HorizontalWrapMode.Wrap) return;
            __state = (__state.Before, look.m_MinSize, look.m_MaxSize, true);
            look.m_MinSize = Math.Max(1, look.m_FontSize / 2);
            look.m_MaxSize = look.m_FontSize;
            look.m_BestFit = true;
        }
        catch (Exception e) { Util.Warn("text size", e); }
    }

    private static void DrawPost(Text __instance, ((string English, float? Lines) Before, int Smallest, int Largest, bool Fitted) __state)
    {
        TextPost(__instance, __state.Before);
        if (!__state.Fitted) return;
        var look = __instance.m_FontData;
        look.m_BestFit = false;
        look.m_MinSize = __state.Smallest;
        look.m_MaxSize = __state.Largest;
    }

    // ------------------------------------------------------------------ menus (TextMesh Pro)

    private static void MeshPre(TMP_Text __instance, out string __state)
    {
        __state = null;
        var words = Language.Words;
        if (words == null) return;
        long start = Stopwatch.GetTimestamp();
        try
        {
            if (MapTalks.InDiary || IsLeftAlone(__instance)) return;
            var english = __instance.m_text;
            var other = words.Of(english);
            if (other == null) return;
            if (words.Korean) AsianText.EndLinesAtSpaces();
            __instance.m_text = Letters.Fit(__instance.m_fontAsset, other, words);
            __state = english;
            Shown.Count("menu", english, other);
        }
        catch (Exception e) { Util.Warn("menu text", e); }
        finally { Shown.Spent(start); }
    }

    private static void MeshPost(TMP_Text __instance, string __state)
    {
        if (__state != null) __instance.m_text = __state;
    }

    /// <summary>"How large would this text be?" The diary asks that with the English text to make room for an entry.</summary>
    private static void SizePre(TMP_Text __instance, ref string __0)
    {
        var words = Language.Words;
        if (words == null || MapTalks.InDiary) return;
        try
        {
            var other = words.Of(__0);
            if (other != null) __0 = Letters.Fit(__instance.m_fontAsset, other, words);
        }
        catch (Exception e) { Util.Warn("text size", e); }
    }

    // ------------------------------------------------------------------ the dialogue box

    private static void TypingPre(TextAnimation __instance, ref string __0)
    {
        var words = Language.Words;
        if (words == null || __0 == null || Given.Contains(__0)) return;
        try
        {
            if (MapTalks.Types(__instance)) return;
            // The random chatter of people in the street is put together from pieces, no two lines are the same: not for the list.
            var other = _chatter ? words.Exactly(__0) : words.Of(__0);
            if (other == null) return;
            other = Words.Straight(other); // the box has the font White Rabbit
            Shown.Count("dialogue", __0, other);
            if (Given.Count > 5000) Given.Clear();
            Given.Add(other);
            __0 = other;
        }
        catch (Exception e) { Util.Warn("dialogue", e); }
    }

    private static void TypingPost(TextAnimation __instance)
    {
        try
        {
            LeaveAlone(__instance.attachedText);
        }
        catch (Exception e) { Util.Warn("dialogue", e); }
    }

    private static void ChatterPre() => _chatter = true;
    private static void ChatterPost() => _chatter = false;

    // ------------------------------------------------------------------ conversations in people's own maps

    private static void TalkPre(UIConversationPanel __instance)
    {
        try { MapTalks.Next(__instance); }
        catch (Exception e) { Util.Warn("map talk", e); }
    }

    private static void DiaryPre() => MapTalks.DiaryStarts();
    private static void DiaryLinePre(string __0) => MapTalks.DiaryFetches(__0);

    private static void DiaryPost(QuestLog __instance)
    {
        try { MapTalks.DiaryEnds(__instance); }
        catch (Exception e) { Util.Warn("map talk in the diary", e); }
    }

    // ------------------------------------------------------------------ signs in the levels

    private static void SignPre(TextMesh __instance, ref string __0)
    {
        try { __0 = Signs.Write(__instance, __0); }
        catch (Exception e) { Util.Warn("sign", e); }
    }

    private static void LevelPost()
    {
        MapTalks.Forget();
        Signs.Look(false);
    }

    // ------------------------------------------------------------------ what the player types

    private static void EntryPre(InputField __instance)
    {
        try
        {
            LeaveAlone(__instance.m_TextComponent);
        }
        catch (Exception e) { Util.Warn("text entry", e); }
    }

    // ------------------------------------------------------------------

    /// <summary>After a change of language: everything on the screen has to be drawn again.</summary>
    public static void Redraw()
    {
        try
        {
            foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppType.Of<Text>())) o.TryCast<Text>()?.SetAllDirty();
            foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppType.Of<TMP_Text>()))
            {
                var t = o.TryCast<TMP_Text>();
                if (t is null) continue;
                t.m_havePropertiesChanged = true;
                t.SetAllDirty();
            }
        }
        catch (Exception e) { Util.Warn("redraw", e); }
        Signs.Look(true);
    }
}

/// <summary>For the log: that every way of showing text works, and what the mod costs.</summary>
internal static class Shown
{
    private const int Examples = 4;
    private static readonly Dictionary<string, HashSet<string>> Ways = new();
    private static long _ticks, _calls, _nextLook, _nextReport = Environment.TickCount64 + 60000;
    private static int _reported, _scene;

    public static void Count(string way, string english, string other)
    {
        if (!Ways.TryGetValue(way, out var texts)) Ways[way] = texts = new HashSet<string>();
        if (texts.Count >= 5000 || !texts.Add(english)) return;
        if (texts.Count <= Examples) Plugin.L.LogInfo($"First {way} texts: \"{Short(english)}\" -> \"{Short(other)}\"");
    }

    public static void Spent(long start)
    {
        _ticks += Stopwatch.GetTimestamp() - start;
        _calls++;
        long now = Environment.TickCount64;
        if (now < _nextLook) return;
        _nextLook = now + 500;
        int scene = SceneManager.GetActiveScene().handle;
        if (scene != _scene)
        {
            _scene = scene;
            Letters.Reset(); // another level may have loaded the fonts again
            Signs.Look(false); // most have been done when it was loaded
        }
        Language.Tick();
        if (now >= _nextReport) Report(now);
    }

    private static void Report(long now)
    {
        _nextReport = now + 60000;
        int all = 0;
        foreach (var texts in Ways.Values) all += texts.Count;
        if (all == _reported) return;
        _reported = all;
        var parts = new List<string>();
        foreach (var (way, texts) in Ways) parts.Add($"{way} {texts.Count}");
        Plugin.L.LogInfo($"Translated so far: {string.Join(", ", parts)} different texts; {_calls} looked at in {_ticks * 1000.0 / Stopwatch.Frequency:0.0} ms altogether{Letters.Report()}");
    }

    private static string Short(string text)
    {
        text = Words.Plain(text);
        return text.Length <= 60 ? text : text[..60] + "...";
    }
}
