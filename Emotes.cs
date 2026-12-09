using System;
using System.Collections.Generic;
using System.Linq;
using Lumina.Excel.Sheets;

namespace EmoteMirror;

// Emote allowlist: which emotes aimed at us we react to. Stored as Emote sheet row ids so it works in any client language.
public sealed partial class Plugin
{
    internal sealed record EmoteInfo(uint Id, string Name, string Command);

    // basic social emotes enabled on first run; dances and the rest can be added from the window
    private static readonly string[] DefaultEmoteCommands =
        { "/pet", "/dote", "/hug", "/embrace", "/poke", "/blowkiss", "/wave", "/bow", "/comfort", "/handover" };

    private List<EmoteInfo>? allEmotes;

    internal List<EmoteInfo> AllEmotes
    {
        get
        {
            if (allEmotes != null) return allEmotes;
            var list = new List<EmoteInfo>();
            foreach (var row in Data.GetExcelSheet<Emote>())
            {
                var name = row.Name.ExtractText();
                var cmd = row.TextCommand.ValueNullable?.Command.ExtractText() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(cmd)) continue;
                list.Add(new EmoteInfo(row.RowId, name, cmd));
            }
            allEmotes = list.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
            return allEmotes;
        }
    }

    private List<uint> DefaultEmoteIds()
    {
        var ids = new List<uint>();
        foreach (var c in DefaultEmoteCommands)
        {
            var e = AllEmotes.FirstOrDefault(x => string.Equals(x.Command, c, StringComparison.OrdinalIgnoreCase));
            if (e != null && !ids.Contains(e.Id)) ids.Add(e.Id);
        }
        return ids;
    }

    private bool EmoteAllowed(uint emoteId) =>
        !cfg.OnlyListedEmotes || (cfg.AllowedEmotes?.Contains(emoteId) ?? false);

    internal string EmoteLabel(uint id)
    {
        var e = AllEmotes.FirstOrDefault(x => x.Id == id);
        return e == null ? $"#{id}" : $"{e.Name} ({e.Command})";
    }

    internal void AddEmote(uint id)
    {
        cfg.AllowedEmotes ??= new List<uint>();
        if (cfg.AllowedEmotes.Contains(id)) return;
        cfg.AllowedEmotes.Add(id);
        Save();
    }

    internal void RemoveEmote(uint id)
    {
        if (cfg.AllowedEmotes?.Remove(id) == true) Save();
    }

    // emotes recently aimed at us (this session only), newest first, one entry per emote
    internal sealed record RecentEmote(uint Id, string From, DateTime At);
    private const int MaxRecentEmotes = 15;
    internal readonly List<RecentEmote> RecentEmotes = new();

    private void NoteRecentEmote(uint id, string from)
    {
        RecentEmotes.RemoveAll(r => r.Id == id);
        RecentEmotes.Insert(0, new RecentEmote(id, from, DateTime.Now));
        if (RecentEmotes.Count > MaxRecentEmotes) RecentEmotes.RemoveRange(MaxRecentEmotes, RecentEmotes.Count - MaxRecentEmotes);
    }

    internal void ResetEmotes()
    {
        cfg.AllowedEmotes = DefaultEmoteIds();
        Save();
    }
}
