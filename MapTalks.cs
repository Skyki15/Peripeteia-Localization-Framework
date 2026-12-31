using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VIDE_Data;

namespace LocalizationFramework;

/// <summary>
/// Conversations in people's own maps (the mod Map Importer) stay the way the maker of the map wrote them. The language files
/// know some of the sentences by chance ("Who are you?"), and then half a conversation would be translated and half of it not.
/// That mod isn't needed for this: all conversations of a map have one name in the game's dialogue system, and only that is asked.
/// </summary>
internal static class MapTalks
{
    private const string Dialogue = "Map Importer";

    // The parts of the dialogue box while it shows such a conversation, and until the next one starts: it fades out after the end.
    private static IntPtr _box, _name, _answers;
    private static bool _diary, _told;

    /// <summary>The diary is writing down such a conversation at this moment.</summary>
    public static bool InDiary { get; private set; }

    private static bool Ours(string dialogue) => dialogue == Dialogue;

    /// <summary>The dialogue box is about to show the next line or the answers.</summary>
    public static void Next(UIConversationPanel panel)
    {
        Forget();
        if (VD.assigned is not { } talk || !Ours(talk.assignedDialogue)) return;
        _box = Address(panel.textanim);
        _name = Address(panel.characterName);
        _answers = Address(panel.replyBox);
        if (_told) return;
        _told = true;
        Plugin.L.LogInfo("A conversation in someone's own map: stays as it was written.");
    }

    public static void Forget() => _box = _name = _answers = IntPtr.Zero;

    /// <summary>The box that types the lines, not the one for remarks in passing, which are the game's own.</summary>
    public static bool Types(TextAnimation box) => _box != IntPtr.Zero && box.Pointer == _box;

    /// <summary>The name of the one who speaks, or an answer.</summary>
    public static bool Shows(Text text) => _box != IntPtr.Zero && (text.Pointer == _name || _answers != IntPtr.Zero && Address(text.transform.parent) == _answers);

    // The diary shows old conversations again: line by line, each fetched from the dialogue system by the name of its conversation.

    public static void DiaryStarts()
    {
        _diary = true;
        InDiary = false;
    }

    public static void DiaryFetches(string dialogue)
    {
        if (_diary) InDiary = Ours(dialogue);
    }

    public static void DiaryEnds(QuestLog diary)
    {
        bool ours = InDiary;
        _diary = InDiary = false;
        if (!ours || diary.convoList is not { } lines) return;
        for (int i = 0; i < lines.Count; i++) // they are drawn later on
            if (lines[i]?.GetComponentInChildren<TextMeshProUGUI>(true) is { } line) Patches.LeaveAlone(line);
    }

    private static IntPtr Address(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase o) => o is null ? IntPtr.Zero : o.Pointer;
}
