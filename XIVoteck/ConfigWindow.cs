using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace XIVoteck;

/// <summary>Settings: enable the starter window, its dock offset, and probe report shortcuts.</summary>
public sealed class ConfigWindow : Window
{
    private readonly Configuration config;
    private readonly Action save;
    private readonly Action<bool> setStarterEnabled;
    private readonly Action<bool> setDeveloperMode;
    private readonly Action openReportFolder;
    private readonly Action saveReportNow;

    public ConfigWindow(
        Configuration config, Action save, Action<bool> setStarterEnabled, Action<bool> setDeveloperMode,
        Action openReportFolder, Action saveReportNow)
        : base("XIVoteck Settings###XIVoteckConfig", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse)
    {
        this.config = config;
        this.save = save;
        this.setStarterEnabled = setStarterEnabled;
        this.setDeveloperMode = setDeveloperMode;
        this.openReportFolder = openReportFolder;
        this.saveReportNow = saveReportNow;
        this.SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(320, 0) };
    }

    public override void Draw()
    {
        ImGui.TextUnformatted("Vote starter");
        ImGui.Separator();

        var show = this.config.ShowStarterWindow;
        if (ImGui.Checkbox("Show next to the vote dialog", ref show))
            this.setStarterEnabled(show);

        ImGui.TextDisabled("Appears only while the Vote Abandon dialog is open.");

        var chat = this.config.ShowInChat;
        if (ImGui.Checkbox("Also show in chat", ref chat))
        {
            this.config.ShowInChat = chat;
            this.save();
        }

        ImGui.TextDisabled("Prints \"[XIVoteck] ...: <name> @ <world>\" when a vote starts.");
        ImGui.Spacing();

        ImGui.TextUnformatted("Position (from the dialog's top-right corner)");
        ImGui.SetNextItemWidth(120);
        var x = this.config.DockOffsetX;
        if (ImGui.InputInt("X (− = left)", ref x))
        {
            this.config.DockOffsetX = x;
            this.save();
        }

        ImGui.SetNextItemWidth(120);
        var y = this.config.DockOffsetY;
        if (ImGui.InputInt("Y (+ = down)", ref y))
        {
            this.config.DockOffsetY = y;
            this.save();
        }

        if (ImGui.Button("Reset position"))
        {
            var fresh = new Configuration();
            this.config.DockOffsetX = fresh.DockOffsetX;
            this.config.DockOffsetY = fresh.DockOffsetY;
            this.config.LegacyBottomOffsetY = null;
            this.save();
        }

        ImGui.TextDisabled("Tip: you can also drag the window during a vote.");

        ImGui.Spacing();
        ImGui.TextUnformatted("Developer");
        ImGui.Separator();

        var dev = this.config.DeveloperMode;
        if (ImGui.Checkbox("Developer mode (probe reports)", ref dev))
            this.setDeveloperMode(dev);

        if (!dev)
        {
            ImGui.TextDisabled("Turn on to record vote reports, e.g. to decode vote kick.");
            return;
        }

        ImGui.TextDisabled("Records recent packets and saves a report when a vote starts.");
        if (ImGui.Button("Save report now")) this.saveReportNow();
        ImGui.SameLine();
        if (ImGui.Button("Open report folder")) this.openReportFolder();
    }
}
