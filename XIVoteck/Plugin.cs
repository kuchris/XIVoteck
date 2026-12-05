using System;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.Command;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace XIVoteck;

public sealed class Plugin : IDalamudPlugin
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

    // Vote to abandon, confirmed in game (2026-12-02):
    //   start:  param2=0x40000008 param3=1 param4=<starter entityId>
    //   result: param2=0x40000009 param3=1 param4=0 param5=<starter entityId>
    private const uint CmdVoteAbandonStart = 0x40000008;

    private readonly DirectorUpdateHook directorHook;
    private readonly WindowSystem windows = new("XIVoteck");
    private readonly Configuration config =
        PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
    private readonly StarterWindow starterWindow;
    private readonly ConfigWindow configWindow;

    public Plugin()
    {
        this.MigrateConfig();

        this.starterWindow = new StarterWindow(GameGui, this.config, this.SaveConfig);
        this.configWindow = new ConfigWindow(this.config, this.SaveConfig, this.SetStarterEnabled);
        this.windows.AddWindow(this.starterWindow);
        this.windows.AddWindow(this.configWindow);
        PluginInterface.UiBuilder.Draw += this.windows.Draw;
        PluginInterface.UiBuilder.OpenConfigUi += this.ToggleConfigWindow;
        PluginInterface.UiBuilder.OpenMainUi += this.ToggleConfigWindow;

        this.directorHook = new DirectorUpdateHook(Interop, Log);
        this.directorHook.DirectorUpdate += this.OnDirectorUpdate;
        AddonLifecycle.RegisterListener(AddonEvent.PostSetup, StarterWindow.VoteDialogAddon, this.OnVoteDialogSetup);

        Commands.AddHandler(Command, new CommandInfo(this.OnCommand)
        {
            HelpMessage =
                "Open settings.\n" +
                "/xivoteck window → Turn the vote starter window on or off.\n" +
                "/xivoteck nudge <x> [y] → Move it relative to the vote dialog (or drag it during a vote).",
        });
        Commands.AddHandler(LegacyCommand, new CommandInfo(this.OnCommand) { ShowInHelp = false });
    }

    public void Dispose()
    {
        Commands.RemoveHandler(Command);
        Commands.RemoveHandler(LegacyCommand);
        AddonLifecycle.UnregisterListener(AddonEvent.PostSetup, StarterWindow.VoteDialogAddon, this.OnVoteDialogSetup);
        this.directorHook.DirectorUpdate -= this.OnDirectorUpdate;
        this.directorHook.Dispose();
        PluginInterface.UiBuilder.Draw -= this.windows.Draw;
        PluginInterface.UiBuilder.OpenConfigUi -= this.ToggleConfigWindow;
        PluginInterface.UiBuilder.OpenMainUi -= this.ToggleConfigWindow;
        this.windows.RemoveAllWindows();
    }

    private void MigrateConfig()
    {
        if (this.config.Version < 2)
        {
            // v1 offsets were measured against a different anchor; start over with the new defaults.
            var fresh = new Configuration();
            this.config.DockOffsetX = fresh.DockOffsetX;
            this.config.DockOffsetY = fresh.DockOffsetY;
            this.config.Version = fresh.Version;
            this.SaveConfig();
        }
        else if (this.config.Version == 2)
        {
            // v2 measured Y from the dialog's bottom; StarterWindow converts it to top-based on first draw.
            this.config.LegacyBottomOffsetY = this.config.DockOffsetY;
            this.config.DockOffsetY = 0;
            this.config.Version = 3;
            this.SaveConfig();
        }
    }

    private void SaveConfig() => PluginInterface.SavePluginConfig(this.config);

    /// <summary>Plugin messages go to Echo; Chat.Print's default channel is often hidden in chat tabs.</summary>
    private static void Echo(SeString text) =>
        Chat.Print(new XivChatEntry { Type = XivChatType.Echo, Message = text });

    private void ToggleConfigWindow() => this.configWindow.Toggle();

    private void SetStarterEnabled(bool enabled)
    {
        this.config.ShowStarterWindow = enabled;
        this.starterWindow.IsOpen = enabled;
        this.SaveConfig();
    }

    private void OnVoteDialogSetup(AddonEvent type, AddonArgs args) =>
        this.starterWindow.DialogOpenedAt = DateTime.Now;

    private void OnDirectorUpdate(uint[] a)
    {
        if (a[1] != CmdVoteAbandonStart) return;

        Framework.RunOnFrameworkThread(() =>
        {
            // Only announce when param4 is someone we can see, to avoid false hits if this
            // command id is reused for something else in other content.
            if (ResolveMember(a[3]) is not { } starter) return;

            if (this.config.ShowInChat)
                Echo(BuildStarterLine(starter.Name, starter.World, starter.WorldId));
            this.starterWindow.Last = new VoteInfo("Vote to abandon", starter.Name, starter.World, DateTime.Now);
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

    private void OnCommand(string command, string args)
    {
        var parts = args.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var sub = parts.Length > 0 ? parts[0].ToLowerInvariant() : "";

        switch (sub)
        {
            case "nudge":
                if (parts.Length >= 2 && int.TryParse(parts[1], out var px))
                {
                    this.config.DockOffsetX = px;
                    if (parts.Length >= 3 && int.TryParse(parts[2], out var py)) this.config.DockOffsetY = py;
                    this.SaveConfig();
                }

                Echo($"[XIVoteck] Window offset: X {this.config.DockOffsetX}px, Y {this.config.DockOffsetY}px " +
                     "from the vote dialog's top-right corner (X−: left, Y+: down). Example: /xivoteck nudge -2 0");
                break;

            case "window":
                this.SetStarterEnabled(!this.config.ShowStarterWindow);
                Echo(this.config.ShowStarterWindow
                    ? "[XIVoteck] Vote starter window on."
                    : "[XIVoteck] Vote starter window off.");
                break;

            default:
                this.ToggleConfigWindow();
                break;
        }
    }
}
