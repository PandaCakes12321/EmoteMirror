using System;
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel.Sheets;
using GameCharacter = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;

namespace EmoteMirror;

// "Stop when they stop": after we reply with a looping emote (dances, cheers, /sit, ...), watch the player we mirrored
// and cancel our own loop once theirs ends or they leave. One-shot emotes (pet, dote, hug) are never touched.
// Whether an emote loops comes from the game data (Emote.HasCancelEmote / EmoteMode / ActionTimeline.IsLoop).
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
    private bool followSeenMine;      // we have seen ourselves in this emote at least once
    private DateTime followStarted, followNextCheck, followNextLog;

    private static bool EmoteLoops(Emote e, out bool mode)
    {
        mode = e.EmoteMode.RowId > 0;
        if (mode || e.HasCancelEmote) return true;
        foreach (var tl in e.ActionTimeline)
            if (tl.RowId != 0 && tl.ValueNullable?.IsLoop == true) return true;
        return false;
    }

    private void StartFollow(nint srcAddr, ushort srcIndex, ushort emoteId)
    {
        if (!cfg.StopWhenTheyStop || srcAddr == 0) return;
        var row = Data.GetExcelSheet<Emote>().GetRowOrDefault(emoteId);
        if (row == null || !EmoteLoops(row.Value, out var mode))
        {
            Dbg($"{EmoteLabel(emoteId)} is a one-shot emote, not watching for stop");
            return;
        }
        followAddr = srcAddr;
        followIndex = srcIndex;
        followEmote = emoteId;
        followMode = mode;
        followSeenTheirs = followSeenMine = false;
        followStarted = DateTime.UtcNow;
        followNextCheck = DateTime.UtcNow.AddMilliseconds(300);
        followNextLog = DateTime.MinValue;
        Dbg($"watching for them to stop {EmoteLabel(emoteId)} ({(mode ? "mode" : "loop")})");
    }

    private void StopFollow() => followAddr = 0;

    private readonly record struct EmoteState(ushort Id, bool Emoting, bool Loop)
    {
        public bool In(ushort emote) => Id == emote && (Emoting || Loop);
        public override string ToString() => $"id={Id} emoting={Emoting} loop={Loop}";
    }

    private static EmoteState StateOf(nint charAddr)
    {
        if (charAddr == 0) return default;
        var ec = &((GameCharacter*)charAddr)->EmoteController;
        return new EmoteState(ec->EmoteId, ec->IsEmoting(), ec->IsInEmoteLoop());
    }

    private void UpdateFollow(nint myAddr)
    {
        if (followAddr == 0 || DateTime.UtcNow < followNextCheck) return;
        followNextCheck = DateTime.UtcNow.AddMilliseconds(100);
        var since = DateTime.UtcNow - followStarted;

        var src = Objects[followIndex];
        var srcHere = src != null && src.Address == followAddr;
        var me = StateOf(myAddr);
        var them = srcHere ? StateOf(followAddr) : default;
        var mine = me.In(followEmote);
        var theirs = srcHere && them.In(followEmote);
        if (mine) followSeenMine = true;
        if (theirs) followSeenTheirs = true;

        if (cfg.Debug && DateTime.UtcNow >= followNextLog)
        {
            followNextLog = DateTime.UtcNow.AddSeconds(1);
            Dbg($"watch {EmoteLabel(followEmote)}: me[{me}] them[{(srcHere ? them.ToString() : "gone")}]");
        }

        if (!mine)
        {
            if (followSeenMine) { Dbg("I already stopped, no longer watching"); StopFollow(); }
            else if (since > TimeSpan.FromSeconds(4)) { Dbg("never saw myself in the emote, giving up"); StopFollow(); }
            return;
        }
        if (theirs) return;

        // only cancel once we have actually seen them in the emote (or they left), so we never cut ourselves off early
        if (!followSeenTheirs && srcHere)
        {
            if (since > TimeSpan.FromSeconds(6)) { Dbg("never saw them in the emote, giving up"); StopFollow(); }
            return;
        }

        var ok = GameMain.ExecuteCommand(followMode ? CmdEmoteModeCancel : CmdEmoteCancel, 0, 0, 0, 0);
        Dbg($"they stopped {EmoteLabel(followEmote)}{(srcHere ? "" : " (left)")}, cancelling mine: {ok}");
        StopFollow();
    }
}
