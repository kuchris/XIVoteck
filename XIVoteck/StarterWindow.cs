using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;

namespace XIVoteck;

public sealed record VoteInfo(string Kind, string Name, string? World, DateTime Time);

/// <summary>
/// Small window showing who started the current vote. Only drawn while the game's vote dialog
/// (VoteKickReply, titled "Vote Abandon") is on screen, and only if the starter we decoded belongs
/// to that dialog (so a stale name from an earlier vote is never shown).
/// It is docked to the dialog's top-right corner; dragging it changes the saved offset.
/// </summary>
public sealed class StarterWindow : Window
{
    public const string VoteDialogAddon = "VoteKickReply";

    private static readonly Vector4 NameColor = new(1f, 0.82f, 0.3f, 1f);
    private readonly IGameGui gameGui;
    private readonly Configuration config;
    private readonly Action saveConfig;

    // Dialog top-right corner in screen pixels, and its height, captured in DrawConditions.
    private Vector2 anchor;
    private float dialogHeight;
    private float lastHeight;
    private bool dragging;

    public StarterWindow(IGameGui gameGui, Configuration config, Action saveConfig)
        : base("Vote starter###XIVoteckStarter",
            ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse |
            ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing)
    {
        this.gameGui = gameGui;
        this.config = config;
        this.saveConfig = saveConfig;
        this.SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(180, 0) };
        this.IsOpen = config.ShowStarterWindow; // "enabled"; actual visibility is decided by DrawConditions
        this.ShowCloseButton = false; // disabling lives in the settings window, so it isn't lost by a stray click
    }

    public VoteInfo? Last { get; set; }

    /// <summary>Set when the vote dialog is set up; the starter must be decoded around that time.</summary>
    public DateTime DialogOpenedAt { get; set; } = DateTime.MinValue;

    public override bool DrawConditions()
    {
        if (this.Last is not { } v) return false;
        var dialog = this.gameGui.GetAddonByName(VoteDialogAddon);
        if (dialog.IsNull || !dialog.IsVisible) return false;
        this.anchor = ImGuiHelpers.MainViewport.Pos + dialog.Position + new Vector2(dialog.ScaledSize.X, 0);
        this.dialogHeight = dialog.ScaledSize.Y;

        // The start packet arrives ~20 ms before the dialog; allow a few seconds either way.
        return (v.Time - this.DialogOpenedAt).Duration() < TimeSpan.FromSeconds(5);
    }

    public override void PreDraw()
    {
        if (this.dragging)
        {
            this.Position = null; // let ImGui move it freely while the user drags
            return;
        }

        this.ConvertLegacyOffset();
        this.Position = this.anchor + new Vector2(this.config.DockOffsetX, this.config.DockOffsetY);
        this.PositionCondition = ImGuiCond.Always;
    }

    /// <summary>
    /// v2 top edge = dialogTop + dialogHeight + oldY - windowHeight; v3 top edge = dialogTop + newY.
    /// Needs the window's real height, so it waits for the first frame that has one.
    /// </summary>
    private void ConvertLegacyOffset()
    {
        if (this.config.LegacyBottomOffsetY is not { } oldY || this.lastHeight <= 0) return;
        this.config.DockOffsetY = (int)MathF.Round(this.dialogHeight + oldY - this.lastHeight);
        this.config.LegacyBottomOffsetY = null;
        this.saveConfig();
    }

    public override void Draw()
    {
        this.lastHeight = ImGui.GetWindowSize().Y;
        this.TrackDrag();

        if (this.Last is not { } v) return;
        ImGui.TextUnformatted(v.Kind);
        ImGui.TextColored(NameColor, v.World is { Length: > 0 } w ? $"{v.Name} @ {w}" : v.Name);
        ImGui.TextDisabled($"{v.Time:HH:mm:ss} ({(int)(DateTime.Now - v.Time).TotalSeconds}s ago)");
    }

    private void TrackDrag()
    {
        var mouseDown = ImGui.IsMouseDown(ImGuiMouseButton.Left);
        if (!this.dragging)
        {
            if (mouseDown && ImGui.IsWindowHovered() && ImGui.IsWindowFocused()) this.dragging = true;
            return;
        }

        if (mouseDown) return;

        // Released: store where the user left it, relative to the dialog corner.
        this.dragging = false;
        var off = ImGui.GetWindowPos() - this.anchor;
        var x = (int)MathF.Round(off.X);
        var y = (int)MathF.Round(off.Y);
        if (x == this.config.DockOffsetX && y == this.config.DockOffsetY) return;
        this.config.DockOffsetX = x;
        this.config.DockOffsetY = y;
        this.saveConfig();
    }
}
