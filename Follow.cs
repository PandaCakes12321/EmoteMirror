using System;
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel.Sheets;
using GameCharacter = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;

namespace EmoteMirror;

// "Stop when they stop": after we reply with a looping emote (dances, /sit, ...), watch the player we mirrored and
// cancel our own loop once theirs ends or they leave. One-shot emotes (pet, dote, hug) are never touched.
public sealed unsafe partial class Plugin
{
    // client commands the game itself sends when you cancel an emote (Sapphire: EmoteCancel / PersistentEmoteCancel)
    private const int CmdEmoteCancel = 0x1F6;
    private const int CmdEmoteModeCancel = 0x1F7;

    private nint followAddr;
    private ushort followIndex;
    private ushort followEmote;
    private bool followMode;          // emote is a "mode" (sit, sleep, ...) rather than a plain loop
    private bool followSeenTheirs;    // we have seen them in this emote at least once
    private DateTime followStarted, followNextCheck;

    private void StartFollow(nint srcAddr, ushort srcIndex, ushort emoteId)
    {
        if (!cfg.StopWhenTheyStop || srcAddr == 0) return;
        followAddr = srcAddr;
        followIndex = srcIndex;
        followEmote = emoteId;
        followMode = Data.GetExcelSheet<Emote>().GetRowOrDefault(emoteId)?.EmoteMode.RowId is > 0;
        followSeenTheirs = false;
        followStarted = DateTime.UtcNow;
        followNextCheck = DateTime.UtcNow.AddMilliseconds(500);
    }

    private void StopFollow() => followAddr = 0;

    private static bool InEmote(nint charAddr, ushort emoteId, out bool looping)
    {
        looping = false;
        if (charAddr == 0) return false;
        var ec = &((GameCharacter*)charAddr)->EmoteController;
        if (ec->EmoteId != emoteId) return false;
        looping = ec->IsInEmoteLoop();
        return looping || ec->IsEmoting();
    }

    private void UpdateFollow(nint myAddr)
    {
        if (followAddr == 0 || DateTime.UtcNow < followNextCheck) return;
        followNextCheck = DateTime.UtcNow.AddMilliseconds(100);
        var sinceStart = DateTime.UtcNow - followStarted;

        var mine = InEmote(myAddr, followEmote, out var myLoop);
        if (!mine)
        {
            // we never got into it, or we already left it ourselves
            if (sinceStart > TimeSpan.FromSeconds(3)) StopFollow();
            return;
        }
        if (!myLoop && !followMode)
        {
            // a one-shot emote: let it finish on its own
            if (sinceStart > TimeSpan.FromSeconds(3)) StopFollow();
            return;
        }

        var src = Objects[followIndex];
        var srcHere = src != null && src.Address == followAddr;
        var theirs = srcHere && InEmote(followAddr, followEmote, out _);
        if (theirs) { followSeenTheirs = true; return; }

        // only cancel once we have actually seen them in the emote (or they left), so we never cut ourselves off early
        if (!followSeenTheirs && srcHere)
        {
            if (sinceStart > TimeSpan.FromSeconds(5)) StopFollow();
            return;
        }

        var ok = GameMain.ExecuteCommand(followMode ? CmdEmoteModeCancel : CmdEmoteCancel, 0, 0, 0, 0);
        Dbg($"they stopped {EmoteLabel(followEmote)}{(srcHere ? "" : " (left)")}, cancelling mine: {ok}");
        StopFollow();
    }
}
