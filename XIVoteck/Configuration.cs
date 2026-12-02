using Dalamud.Configuration;

namespace XIVoteck;

public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 3;

    /// <summary>
    /// Offset in screen pixels of the starter window's top-left corner from the vote dialog's
    /// top-right corner (addon bounds). Negative X pulls it left, positive Y moves it down.
    /// Updated automatically when the user drags the window.
    /// </summary>
    public int DockOffsetX { get; set; } = -2;

    public int DockOffsetY { get; set; } = 0;

    public bool ShowStarterWindow { get; set; } = true;

    /// <summary>Also print the starter's name as a line in the chat log.</summary>
    public bool ShowInChat { get; set; } = true;

    /// <summary>
    /// Enables the probe: packet/event history, automatic vote reports, debug chat notices and the
    /// report controls. Off by default; only needed when decoding a new vote type (e.g. vote kick).
    /// </summary>
    public bool DeveloperMode { get; set; } = false;

    /// <summary>
    /// v2 stored Y relative to the dialog's bottom edge and the window's own height. Kept here until
    /// the window is first drawn, when both heights are known and it can be converted exactly.
    /// </summary>
    public int? LegacyBottomOffsetY { get; set; }
}
