using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Interface.Windowing;

namespace EmoteMirror;

public sealed class MainWindow : Window
{
    private readonly Plugin p;

    public MainWindow(Plugin plugin) : base("Emote Mirror###EmoteMirrorMain")
    {
        p = plugin;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(380, 260), MaximumSize = new Vector2(900, 1200) };
        Size = new Vector2(420, 480);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw() => p.DrawUi();
}

public sealed partial class Plugin
{
    private readonly WindowSystem windows = new("EmoteMirror");
    private MainWindow? mainWindow;
    private string blackInput = string.Empty, whiteInput = string.Empty;

    private void InitUi()
    {
        mainWindow = new MainWindow(this);
        windows.AddWindow(mainWindow);
        Pi.UiBuilder.Draw += windows.Draw;
        Pi.UiBuilder.OpenMainUi += ToggleUi;
        Pi.UiBuilder.OpenConfigUi += ToggleUi;
    }

    private void DisposeUi()
    {
        Pi.UiBuilder.Draw -= windows.Draw;
        Pi.UiBuilder.OpenMainUi -= ToggleUi;
        Pi.UiBuilder.OpenConfigUi -= ToggleUi;
        windows.RemoveAllWindows();
    }

    private void ToggleUi() => mainWindow!.Toggle();

    internal void DrawUi()
    {
        // ---- emotes
        if (ImGui.CollapsingHeader("Emotes", ImGuiTreeNodeFlags.DefaultOpen))
        {
            bool changed = false;
            var en = cfg.Enabled;
            if (ImGui.Checkbox("Copy the emote mod of emotes used on me", ref en)) { cfg.Enabled = en; changed = true; if (!en) Clear(); }
            var rp = cfg.ReplyMyself;
            if (ImGui.Checkbox("Automatically reply with the same emote", ref rp)) { cfg.ReplyMyself = rp; changed = true; }
            var tgt = cfg.TargetBeforeReply;
            if (ImGui.Checkbox("Target the player before replying", ref tgt)) { cfg.TargetBeforeReply = tgt; changed = true; }
            var synced = cfg.OnlySynced;
            if (ImGui.Checkbox("Only for players synced with me (Loporrit / Lightless / Mare forks)", ref synced)) { cfg.OnlySynced = synced; changed = true; }
            var friends = cfg.OnlyFriends;
            if (ImGui.Checkbox("Only for players on my friend list", ref friends)) { cfg.OnlyFriends = friends; changed = true; }
            var party = cfg.OnlyParty;
            if (ImGui.Checkbox("Only for party members (including cross-world)", ref party)) { cfg.OnlyParty = party; changed = true; }
            var syncFriends = cfg.SyncFriends;
            if (ImGui.Checkbox("Cache friend list outside of duties", ref syncFriends)) { cfg.SyncFriends = syncFriends; changed = true; }
            var mute = cfg.MuteCopiedSound;
            if (ImGui.Checkbox("Copy emotes without sound", ref mute)) { cfg.MuteCopiedSound = mute; changed = true; if (appliedTo != Guid.Empty) Apply(); }
            var openWithEmotes = cfg.OpenWithEmoteWindow;
            if (ImGui.Checkbox("Open Emote Mirror together with the Emote window", ref openWithEmotes)) { cfg.OpenWithEmoteWindow = openWithEmotes; changed = true; }
            var dbg = cfg.Debug;
            if (ImGui.Checkbox("Debug output to chat", ref dbg)) { cfg.Debug = dbg; changed = true; }
            if (changed) Save();
            if (appliedTo != Guid.Empty)
            {
                var who = Objects[sourceIndex]?.Name.TextValue ?? "?";
                ImGui.TextColored(new Vector4(0.5f, 0.9f, 0.5f, 1), $"Currently mirroring: {who}, {paths.Count} files");
                ImGui.SameLine();
                if (ImGui.SmallButton("Remove")) Clear();
            }
            else ImGui.TextDisabled("Not mirroring anything right now");
        }

        // ---- white / black lists
        if (ImGui.CollapsingHeader("Whitelist", ImGuiTreeNodeFlags.DefaultOpen))
        {
            var ow = cfg.OnlyWhitelist;
            if (ImGui.Checkbox("Only copy from whitelisted players", ref ow))
            {
                cfg.OnlyWhitelist = ow; Save();
                if (ow && appliedTo != Guid.Empty && Objects[sourceIndex] is IPlayerCharacter src && src.Address == sourceAddr && !Allowed(src, out _)) Clear();
            }
            ImGui.TextDisabled("These players always pass, even if they aren't friends or in your party.");
            DrawList(White, ref whiteInput);
        }
        if (ImGui.CollapsingHeader("Blacklist", ImGuiTreeNodeFlags.DefaultOpen))
        {
            ImGui.TextDisabled("Emotes from these players are never copied.");
            DrawList(Black, ref blackInput);
        }
    }

    private void DrawList(NameList l, ref string input)
    {
        ImGui.PushID(l.Title);
        ImGui.SetNextItemWidth(-130);
        var enter = ImGui.InputTextWithHint("##name", "First Last[@World]", ref input, 64, ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.SameLine();
        if ((ImGui.Button("Add") || enter) && input.Trim().Length > 0)
        {
            if (Add(l, input, false)) input = string.Empty;
        }
        ImGui.SameLine();
        var target = Targets.Target as IPlayerCharacter;
        var noTarget = target == null || target.Address == Objects.LocalPlayer?.Address;
        if (noTarget) ImGui.BeginDisabled();
        if (ImGui.Button("Target") && target != null) Add(l, Entry(target), false);
        if (noTarget) ImGui.EndDisabled();

        var list = l.Get(cfg);
        if (list.Count == 0) ImGui.TextDisabled("Empty");
        string? remove = null;
        foreach (var e in list)
        {
            ImGui.PushID(e);
            if (ImGui.SmallButton("x")) remove = e;
            ImGui.SameLine();
            ImGui.TextUnformatted(e);
            ImGui.PopID();
        }
        if (remove != null) Remove(l, remove, false);
        ImGui.PopID();
    }
}
