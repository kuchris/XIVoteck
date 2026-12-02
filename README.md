<p align="center">
  <img src="XIVoteck/images/icon.png" alt="XIVoteck icon" width="128" height="128">
</p>

<h1 align="center">XIVoteck</h1>

A Dalamud plugin for FFXIV that shows **who started a party vote**. The game hides the starter, but the server
sends it to every client.

## Install (dev plugin)

1. Build:
   ```powershell
   dotnet build XIVoteck -c Debug
   ```
2. In game, open `/xlsettings` → **Experimental** → **Dev Plugin Locations** and add the full path to
   `XIVoteck\bin\Debug\XIVoteck.dll`. Click **+**, then save.
3. Open `/xlplugins` → **Dev Tools / Installed Dev Plugins** and enable **XIVoteck**.

## Supported votes

| Vote | Status |
|---|---|
| Vote to abandon | ✅ Confirmed (2026-12-02, 2-person party) |
| Vote to dismiss (kick) | ❓ Not decoded yet. Turn on Developer mode to capture a sample |

How it is decoded: the server sends a DirectorUpdate (ActorControl category `0x6D`):

```
param1 = duty director ID
param2 = 0x40000008  vote to abandon started  → param4 = starter entityId
param2 = 0x40000009  vote to abandon result   → param5 = starter entityId
```

The plugin matches the packet by its contents, not its opcode (currently `0x034E`, which changes every patch).

## Usage

- **Vote starter window**: appears only while the game's "Vote Abandon" dialog (`VoteKickReply`) is open,
  and closes with it. Shows the vote type, the starter's name @ world, and the time. The name must come from
  this vote (decoded within 5 seconds of the dialog opening), so an old name from an earlier vote is never shown.
- **Chat line**: when a vote starts, prints `Vote by <name> @ <world>` on the Echo channel. The name is a
  player link: click or right-click it like any other name in chat (target, tell, examine…).
  Toggle with **Also show in chat** in settings (on by default).
- **Position**: while the vote dialog is open, drag the starter window where you want it. On release it
  remembers its position relative to the dialog.
- **Settings window**: the **Open** or settings button in the plugin list, or type `/xivoteck` (the old `/voteprobe` still works). Turn the
  window and chat line on/off, set or reset the position, and turn Developer mode on/off.
- `/xivoteck window`: enable/disable the starter window (on by default, saved).
- `/xivoteck nudge <x> [y]`: set the position in pixels from the dialog's **top-right corner**
  (X negative = left, Y positive = down; default `-2 0`). `/xivoteck nudge` alone shows the current values.

## Developer mode (probe reports)

Off by default. Tick **Developer mode (probe reports)** in settings to decode new vote types, such as vote kick.

When off, the plugin only detects the starter. It keeps no packet or event history, saves no reports and
prints no debug messages.

When on:
- When a vote dialog or vote-related system message appears, chat shows `Vote detected, saving report in 3s...`
  and a report is saved.
- The settings window gets **Save report now** and **Open report folder** buttons.
- `/xivoteck report`: save a report now.
- `/xivoteck open`: open the report folder.

Reports are saved to `%APPDATA%\XIVLauncher\pluginConfigs\XIVoteck\reports\vote-<date>-<time>.txt`.

### Reading a report

- **SCAN: party IDs / names found in packets**: packets within 5 seconds of the trigger that contain a party
  member's contentId, entityId or name. A packet that contains the vote target *and* another member who isn't
  you probably names the starter.
- **Opcodes seen within ±5s that did NOT appear before**: packet types that only showed up around the vote;
  the most likely vote packets.
- `[director]` lines under **Events**: every `0x400000xx` DirectorUpdate, with party members named when a
  parameter matches one. This is the main thing to check for vote kick.
- `source=` on `[log]` lines is not reliable: the vote-abandon result message names you, not the starter.

Reports contain party members' names and IDs. Remove them before sharing publicly.

### Notes

- After a report, automatic reports pause for 30 seconds (manual `/xivoteck report` is not limited).
- Votes you start yourself are recorded too (`up` packets), which helps when comparing packet formats.

## Icon

`XIVoteck/images/icon.png` is drawn by `tools/make_icon.py` (`python tools/make_icon.py`) and copied to the
build output, where Dalamud looks for a dev plugin's icon.
