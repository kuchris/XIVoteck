using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.Chat;
using Dalamud.Game.Command;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace XIVoteck;

public sealed unsafe class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static IGameInteropProvider Interop { get; private set; } = null!;
    [PluginService] internal static IAddonLifecycle AddonLifecycle { get; private set; } = null!;
    [PluginService] internal static IChatGui Chat { get; private set; } = null!;
    [PluginService] internal static IPartyList Party { get; private set; } = null!;
    [PluginService] internal static IObjectTable Objects { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static ICommandManager Commands { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;

    private const string Command = "/xivoteck";
    private const string LegacyCommand = "/voteprobe"; // old name, still works but hidden from help

    // Words that show up in vote dialogs / log lines across client languages (EN/JA/ZH/DE/FR).
    internal static readonly string[] Keywords =
        ["vote", "dismiss", "abandon", "投票", "除名", "离队", "離隊", "放弃", "放棄", "Abstimmung", "Ausschluss"];

    private static readonly string[] AddonNameHints = ["Vote", "Retire"];

    public sealed record GameEvent(DateTime Time, string Kind, string Text);

    private readonly PacketRecorder recorder;
    private readonly Queue<GameEvent> events = new();
    private readonly object eventGate = new();
    private PendingReport? pending;
    private DateTime lastReportTime = DateTime.MinValue;
    private readonly WindowSystem windows = new("XIVoteck");
    private readonly Configuration config =
        PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
    private readonly StarterWindow starterWindow;
    private readonly ConfigWindow configWindow;

    public Plugin()
    {
        this.recorder = new PacketRecorder(Interop, Log);
        this.recorder.DirectorUpdate += this.OnDirectorUpdate;
        this.recorder.KeepHistory = this.config.DeveloperMode;

        AddonLifecycle.RegisterListener(AddonEvent.PostSetup, this.OnAddon);
        AddonLifecycle.RegisterListener(AddonEvent.PostRefresh, this.OnAddon);
        Chat.LogMessage += this.OnLogMessage;
        Chat.ChatMessage += this.OnChatMessage;

        if (this.config.Version < 2)
        {
            // v1 offsets were measured against a different anchor; start over with the new defaults.
            var fresh = new Configuration();
            this.config.DockOffsetX = fresh.DockOffsetX;
            this.config.DockOffsetY = fresh.DockOffsetY;
            this.config.Version = fresh.Version;
            PluginInterface.SavePluginConfig(this.config);
        }
        else if (this.config.Version == 2)
        {
            // v2 measured Y from the dialog's bottom; StarterWindow converts it to top-based on first draw.
            this.config.LegacyBottomOffsetY = this.config.DockOffsetY;
            this.config.DockOffsetY = 0;
            this.config.Version = 3;
            PluginInterface.SavePluginConfig(this.config);
        }

        this.starterWindow = new StarterWindow(GameGui, this.config, this.SaveConfig);
        this.configWindow = new ConfigWindow(
            this.config, this.SaveConfig, this.SetStarterEnabled, this.SetDeveloperMode, OpenReportFolder,
            () => this.Trigger("manual (settings)", null, force: true));
        this.windows.AddWindow(this.starterWindow);
        this.windows.AddWindow(this.configWindow);
        PluginInterface.UiBuilder.Draw += this.windows.Draw;
        PluginInterface.UiBuilder.OpenConfigUi += this.ToggleConfigWindow;
        PluginInterface.UiBuilder.OpenMainUi += this.ToggleConfigWindow;

        Commands.AddHandler(Command, new CommandInfo(this.OnCommand)
        {
            HelpMessage =
                "Open settings.\n" +
                "/xivoteck window → Turn the vote starter window on or off.\n" +
                "/xivoteck nudge <x> [y] → Move it relative to the vote dialog (or drag it during a vote).\n" +
                "/xivoteck report → Save a probe report now (developer mode).\n" +
                "/xivoteck open → Open the report folder (developer mode).",
        });
        Commands.AddHandler(LegacyCommand, new CommandInfo(this.OnCommand) { ShowInHelp = false });
    }

    private void SaveConfig() => PluginInterface.SavePluginConfig(this.config);

    /// <summary>Plugin messages go to Echo; Chat.Print's default channel is often hidden in chat tabs.</summary>
    private static void Echo(string text) =>
        Chat.Print(new XivChatEntry { Type = XivChatType.Echo, Message = text });

    private void ToggleConfigWindow() => this.configWindow.Toggle();

    private void SetStarterEnabled(bool enabled)
    {
        this.config.ShowStarterWindow = enabled;
        this.starterWindow.IsOpen = enabled;
        this.SaveConfig();
    }

    private void SetDeveloperMode(bool enabled)
    {
        this.config.DeveloperMode = enabled;
        this.recorder.KeepHistory = enabled;
        if (!enabled)
        {
            lock (this.eventGate) this.events.Clear();
            this.pending = null;
        }

        this.SaveConfig();
    }

    private void ToggleStarterWindow()
    {
        this.SetStarterEnabled(!this.config.ShowStarterWindow);
        Echo(this.config.ShowStarterWindow
            ? "[XIVoteck] Vote starter window enabled (shows while the vote dialog is open)."
            : "[XIVoteck] Vote starter window disabled.");
    }

    private static void OpenReportFolder()
    {
        Directory.CreateDirectory(ReportDir);
        Process.Start(new ProcessStartInfo("explorer.exe", ReportDir) { UseShellExecute = true });
    }

    public static string ReportDir => Path.Combine(PluginInterface.GetPluginConfigDirectory(), "reports");

    public void Dispose()
    {
        Commands.RemoveHandler(Command);
        Commands.RemoveHandler(LegacyCommand);
        PluginInterface.UiBuilder.Draw -= this.windows.Draw;
        PluginInterface.UiBuilder.OpenConfigUi -= this.ToggleConfigWindow;
        PluginInterface.UiBuilder.OpenMainUi -= this.ToggleConfigWindow;
        this.windows.RemoveAllWindows();
        Chat.ChatMessage -= this.OnChatMessage;
        Chat.LogMessage -= this.OnLogMessage;
        AddonLifecycle.UnregisterListener(AddonEvent.PostSetup, this.OnAddon);
        AddonLifecycle.UnregisterListener(AddonEvent.PostRefresh, this.OnAddon);
        this.recorder.DirectorUpdate -= this.OnDirectorUpdate;
        this.recorder.Dispose();
    }

    // Confirmed from one vote-abandon sample (2-person party, 2026-12-02):
    //   start:  param2=0x40000008 param3=1 param4=<initiator entityId>
    //   result: param2=0x40000009 param3=1 param4=0 param5=<initiator entityId>
    private const uint CmdVoteAbandonStart = 0x40000008;
    private const uint CmdVoteAbandonResult = 0x40000009;

    private void OnDirectorUpdate(uint[] a)
    {
        var text = $"director=0x{a[0]:X8} cmd=0x{a[1]:X8} p3=0x{a[2]:X8} p4=0x{a[3]:X8} p5=0x{a[4]:X8} p6=0x{a[5]:X8}";
        Log.Debug($"DirectorUpdate {text}");

        Framework.RunOnFrameworkThread(() =>
        {
            // Annotate every 0x400000xx id that matches a party member, so vote-kick samples are easy to read.
            var names = a.Skip(2).Select(ResolveMember).Where(m => m != null).Select(m => m!.Value.Name).ToList();
            this.AddEvent("director", names.Count == 0 ? text : $"{text} members=[{string.Join(", ", names)}]");

            // Only announce when param4 is someone we can see, to avoid false hits if this
            // command id is reused for something else in other content.
            if (a[1] == CmdVoteAbandonStart && ResolveMember(a[3]) is { } initiator)
            {
                // Echo, not Chat.Print's default (Dalamud's general chat type, often Debug, which
                // many chat tabs don't show).
                if (this.config.ShowInChat)
                    Chat.Print(new XivChatEntry
                    {
                        Type = XivChatType.Echo,
                        Message = BuildStarterLine(initiator.Name, initiator.World, initiator.WorldId),
                    });
                this.starterWindow.Last = new VoteInfo("Vote to abandon", initiator.Name, initiator.World, DateTime.Now);
            }
        });
    }

    /// <summary>
    /// "Vote by Name @ World", where the name is a real player link
    /// (click / right-click works like any other name in chat: target, tell, examine...).
    /// </summary>
    private static SeString BuildStarterLine(string name, string? world, uint worldId)
    {
        var sb = new SeStringBuilder().AddText("Vote by ").AddUiForeground(500);

        // PlayerPayload already writes the link, the name text and the link terminator,
        // so no extra name text here (adding one showed the name twice).
        if (worldId != 0) sb.Add(new PlayerPayload(name, worldId));
        else sb.AddText(name);

        sb.AddUiForegroundOff();
        if (world is { Length: > 0 }) sb.AddText($" @ {world}");
        return sb.Build();
    }

    private static (string Name, string? World, uint WorldId)? ResolveMember(uint entityId)
    {
        if (entityId is 0 or 0xE0000000) return null;
        foreach (var m in Party)
            if (m.EntityId == entityId) return (m.Name.TextValue, m.World.ValueNullable?.Name.ExtractText(), m.World.RowId);
        if (Objects.SearchByEntityId(entityId) is { } obj)
        {
            if (obj is Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter pc)
                return (obj.Name.TextValue, pc.HomeWorld.ValueNullable?.Name.ExtractText(), pc.HomeWorld.RowId);
            return (obj.Name.TextValue, null, 0);
        }

        return null;
    }

    // ---------- event sources ----------

    private void OnAddon(AddonEvent type, AddonArgs args)
    {
        try
        {
            var name = args.AddonName;
            if (type == AddonEvent.PostSetup && name == StarterWindow.VoteDialogAddon)
                this.starterWindow.DialogOpenedAt = DateTime.Now;

            if (!this.config.DeveloperMode) return;
            var unit = (AtkUnitBase*)args.Addon.Address;
            var values = unit == null ? "" : DescribeAtkValues(unit);
            var text = $"{type} {name} values=[{values}]";
            this.AddEvent("addon", text);

            // VoteMvp (commendations) and VoteTreasure (loot rolls) are not party votes.
            if (name.Contains("Mvp", StringComparison.OrdinalIgnoreCase) || name.Contains("Treasure", StringComparison.OrdinalIgnoreCase))
                return;

            if (AddonNameHints.Any(h => name.Contains(h, StringComparison.OrdinalIgnoreCase)) || ContainsKeyword(values))
                this.Trigger($"addon {type} {name}", unit);
        }
        catch (Exception e)
        {
            Log.Error(e, "addon handler failed");
        }
    }

    private void OnLogMessage(ILogMessage msg)
    {
        if (!this.config.DeveloperMode) return;
        try
        {
            var src = msg.SourceEntity;
            var tgt = msg.TargetEntity;
            var parms = new List<string>();
            for (var i = 0; i < msg.ParameterCount; i++)
            {
                if (msg.TryGetIntParameter(i, out var iv)) parms.Add($"{i}:int={iv}");
                else if (msg.TryGetStringParameter(i, out var sv)) parms.Add($"{i}:str={sv.ExtractText()}");
                else parms.Add($"{i}:?");
            }

            var rowText = msg.GameData.ValueNullable?.Text.ExtractText() ?? "";
            var text =
                $"id={msg.LogMessageId} " +
                $"source=[{(src == null ? "none" : $"{src.Name.ExtractText()} world={src.HomeWorldId} objStrId={src.ObjStrId}")}] " +
                $"target=[{(tgt == null ? "none" : $"{tgt.Name.ExtractText()} world={tgt.HomeWorldId} objStrId={tgt.ObjStrId}")}] " +
                $"params=[{string.Join(", ", parms)}] row=\"{rowText}\" debug=\"{msg.FormatLogMessageForDebugging()}\"";
            this.AddEvent("log", text);

            if (ContainsKeyword(rowText))
            {
                this.Trigger($"log message {msg.LogMessageId}", null);
                if (src != null)
                    Echo($"[XIVoteck] Vote log message #{msg.LogMessageId} has SourceEntity: {src.Name.ExtractText()} (unverified)");
            }
        }
        catch (Exception e)
        {
            Log.Error(e, "log message handler failed");
        }
    }

    private void OnChatMessage(IHandleableChatMessage msg)
    {
        if (!this.config.DeveloperMode) return;
        try
        {
            var text = msg.Message.TextValue;
            this.AddEvent("chat", $"type={msg.LogKind} sender=\"{msg.Sender.TextValue}\" text=\"{text}\"");
            if ((int)msg.LogKind >= 57 && ContainsKeyword(text)) // system-ish channels only
                this.Trigger($"chat {msg.LogKind}", null);
        }
        catch (Exception e)
        {
            Log.Error(e, "chat handler failed");
        }
    }

    private void OnCommand(string command, string args)
    {
        var parts = args.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 1 && parts[0].Equals("nudge", StringComparison.OrdinalIgnoreCase))
        {
            if (parts.Length >= 2 && int.TryParse(parts[1], out var px))
            {
                this.config.DockOffsetX = px;
                if (parts.Length >= 3 && int.TryParse(parts[2], out var py)) this.config.DockOffsetY = py;
                PluginInterface.SavePluginConfig(this.config);
            }

            Echo($"[XIVoteck] Dock offset = X {this.config.DockOffsetX}px, Y {this.config.DockOffsetY}px (from the dialog's top-right; X−: left, Y+: down). Usage: /xivoteck nudge -2 0, or just drag the window during a vote.");
            return;
        }

        if (args.Trim().Equals("window", StringComparison.OrdinalIgnoreCase))
        {
            this.ToggleStarterWindow();
            return;
        }

        var sub = args.Trim().ToLowerInvariant();
        if (sub is "open" or "report" && !this.config.DeveloperMode)
        {
            Echo("[XIVoteck] Probe reports need Developer mode. Turn it on in /xivoteck settings.");
            return;
        }

        if (sub == "open")
        {
            OpenReportFolder();
            return;
        }

        if (sub == "report")
        {
            this.Trigger("manual /xivoteck report", null, force: true);
            return;
        }

        if (args.Trim().Equals("config", StringComparison.OrdinalIgnoreCase))
        {
            this.ToggleConfigWindow();
            return;
        }

        this.ToggleConfigWindow();
    }

    // ---------- reporting ----------

    private void Trigger(string reason, AtkUnitBase* addon, bool force = false)
    {
        var now = DateTime.Now;
        if (this.pending != null)
        {
            this.pending.Reasons.Add($"{now:HH:mm:ss.fff} {reason}");
            if (addon != null) this.pending.AddonValues.Add(DescribeAddon(addon));
            return;
        }

        if (!force && now - this.lastReportTime < TimeSpan.FromSeconds(30)) return;

        this.pending = new PendingReport(now);
        this.pending.Reasons.Add($"{now:HH:mm:ss.fff} {reason}");
        if (addon != null) this.pending.AddonValues.Add(DescribeAddon(addon));
        this.pending.Party = SnapshotParty();
        this.pending.AgentsAtTrigger = DumpVoteAgents();

        Echo("[XIVoteck] Vote detected, saving report in 3s...");
        Framework.RunOnTick(this.Finish, TimeSpan.FromSeconds(3));
    }

    private void Finish()
    {
        var p = this.pending;
        this.pending = null;
        if (p == null) return;
        this.lastReportTime = DateTime.Now;

        try
        {
            p.AgentsAfter = DumpVoteAgents();
            var packets = this.recorder.Snapshot(p.Time.AddSeconds(-60), DateTime.Now);
            List<GameEvent> evs;
            lock (this.eventGate) evs = this.events.Where(e => e.Time >= p.Time.AddSeconds(-60)).ToList();

            var (text, hits) = ReportBuilder.Build(p, packets, evs);
            Directory.CreateDirectory(ReportDir);
            var file = Path.Combine(ReportDir, $"vote-{p.Time:yyyyMMdd-HHmmss}.txt");
            File.WriteAllText(file, text);

            Echo($"[XIVoteck] Report saved: {file}");
            Echo($"[XIVoteck] Scan: {hits} party ID/name hits in packets within 5s of the trigger. /xivoteck open opens the folder.");
        }
        catch (Exception e)
        {
            Log.Error(e, "report failed");
            Chat.PrintError($"[XIVoteck] Failed to save report: {e.Message}");
        }
    }

    private void AddEvent(string kind, string text)
    {
        if (!this.config.DeveloperMode) return;
        var now = DateTime.Now;
        lock (this.eventGate)
        {
            this.events.Enqueue(new GameEvent(now, kind, text));
            while (this.events.Count > 3000 || (this.events.Count > 0 && now - this.events.Peek().Time > TimeSpan.FromSeconds(180)))
                this.events.Dequeue();
        }
    }

    // ---------- helpers ----------

    internal static bool ContainsKeyword(string s) =>
        !string.IsNullOrEmpty(s) && Keywords.Any(k => s.Contains(k, StringComparison.OrdinalIgnoreCase));

    private static string DescribeAddon(AtkUnitBase* unit) =>
        $"{unit->NameString}: [{DescribeAtkValues(unit)}]";

    private static string DescribeAtkValues(AtkUnitBase* unit)
    {
        var parts = new List<string>();
        var count = Math.Min((int)unit->AtkValuesCount, 200);
        for (var i = 0; i < count; i++)
        {
            var v = unit->AtkValues[i];
            string? s = (v.Type & AtkValueType.TypeMask) switch
            {
                AtkValueType.Int => $"i{v.Int}",
                AtkValueType.UInt => $"u{v.UInt}",
                AtkValueType.Int64 => $"l{v.Int64}",
                AtkValueType.UInt64 => $"ul{v.UInt64}",
                AtkValueType.Bool => $"b{v.Byte}",
                AtkValueType.String or AtkValueType.ConstString =>
                    $"\"{(v.String.HasValue ? new Lumina.Text.ReadOnly.ReadOnlySeStringSpan(v.String.Value).ExtractText() : "")}\"",
                _ => null,
            };
            if (s != null) parts.Add($"{i}={s}");
        }

        return string.Join(" ", parts);
    }

    private static List<PartyEntry> SnapshotParty()
    {
        var local = Objects.LocalPlayer;
        var list = new List<PartyEntry>();
        foreach (var m in Party)
        {
            list.Add(new PartyEntry(
                m.Name.TextValue,
                m.World.ValueNullable?.Name.ExtractText() ?? m.World.RowId.ToString(),
                (ulong)m.ContentId,
                m.EntityId,
                local != null && m.EntityId == local.EntityId));
        }

        if (list.Count == 0 && local != null)
            list.Add(new PartyEntry(local.Name.TextValue, "", 0, local.EntityId, true));
        return list;
    }

    private static List<(string Name, bool Active, byte[] Bytes)> DumpVoteAgents()
    {
        var result = new List<(string, bool, byte[])>();
        var module = AgentModule.Instance();
        if (module == null) return result;
        foreach (var id in Enum.GetValues<AgentId>().Distinct())
        {
            var name = id.ToString();
            if (!AddonNameHints.Any(h => name.Contains(h, StringComparison.OrdinalIgnoreCase))) continue;
            var agent = module->GetAgentByInternalId(id);
            if (agent == null) continue;
            result.Add(($"{name} ({(int)id})", agent->IsAgentActive(), PacketRecorder.ReadSafe((nint)agent, 0x400)));
        }

        return result;
    }
}

public sealed record PartyEntry(string Name, string World, ulong ContentId, uint EntityId, bool IsSelf);

public sealed class PendingReport(DateTime time)
{
    public DateTime Time { get; } = time;
    public List<string> Reasons { get; } = [];
    public List<string> AddonValues { get; } = [];
    public List<PartyEntry> Party { get; set; } = [];
    public List<(string Name, bool Active, byte[] Bytes)> AgentsAtTrigger { get; set; } = [];
    public List<(string Name, bool Active, byte[] Bytes)> AgentsAfter { get; set; } = [];
}
