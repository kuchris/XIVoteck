<p align="center">
  <img src="XIVoteck/images/icon.png" alt="XIVoteck icon" width="128" height="128">
</p>

<h1 align="center">XIVoteck</h1>

A Dalamud plugin for FFXIV that shows **who started a vote to abandon**. The game hides the starter, but the
server still tells every client who it was.

## Why

A vote to abandon ends the duty for the whole party, with no penalty for anyone, and the player who
starts it stays anonymous.

If someone genuinely wants to quit, they can simply leave the duty. But some players use the vote to troll
instead: they start a vote to abandon, and when it fails they don't leave. They stay in the party, and some
start another vote a few minutes later. Because the starter is hidden, the rest of the party can't tell who
is doing it.

XIVoteck shows you who started the vote. Then you can tell whether it is the same person every time, and
decide what to do: talk to them, add them to your blacklist, leave, or report them to a GM.

## Features

- **Vote starter window**: appears next to the "Vote Abandon" dialog while it is open and closes with it.
  Shows the starter's name @ world and when the vote started. Only the current vote's starter is shown, never
  a name from an earlier vote.
- **Chat line**: `Vote by <name> @ <world>` on the Echo channel. The name is a player link: click it to
  target them, or right-click for the usual player menu (tell, examine…).
- **Movable**: drag the window during a vote and it remembers where it sits relative to the dialog.

## Install

XIVoteck is in the [kuchris/DalamudPlugins](https://github.com/kuchris/DalamudPlugins) custom repository.

1. In game, open `/xlsettings` → **Experimental** → **Custom Plugin Repositories** and add:
   ```text
   https://raw.githubusercontent.com/kuchris/DalamudPlugins/main/repo.json
   ```
2. Enable the repository and save.
3. Open `/xlplugins`, search for **XIVoteck** and install it. It updates like any other plugin.

You can also download the zip from [Releases](https://github.com/kuchris/XIVoteck/releases).

## Build from source (dev plugin)

1. Build:
   ```powershell
   dotnet build XIVoteck -c Release
   ```
   This makes `XIVoteck\bin\Release\XIVoteck\latest.zip` (the DLL, its manifest and the icon).
2. Unzip it somewhere permanent.
3. In game, open `/xlsettings` → **Experimental** → **Dev Plugin Locations** and add the full path to
   `XIVoteck.dll`. Click **+**, then save.
4. Open `/xlplugins` → **Dev Tools / Installed Dev Plugins** and enable **XIVoteck**.

`XIVoteck.dll` and `XIVoteck.json` must be in the same folder; `images/icon.png` is optional.

## Commands and settings

- `/xivoteck`: open settings. Turn the window and chat line on or off, and set or reset the window position.
- `/xivoteck window`: turn the vote starter window on or off.
- `/xivoteck nudge <x> [y]`: set the window position in pixels from the dialog's top-right corner
  (X negative = left, Y positive = down; default `-2 0`). `/xivoteck nudge` alone shows the current values.

## How it works

When a vote to abandon starts, the server sends a DirectorUpdate (ActorControl category `0x6D`):

```
param1 = duty director ID
param2 = 0x40000008  vote to abandon started  → param4 = starter entityId
param2 = 0x40000009  vote to abandon result   → param5 = starter entityId
```

XIVoteck hooks the client's packet handler, recognises this message by its contents (not its opcode, which
changes every patch) and looks the entityId up in the party list and nearby characters. Nothing is sent
anywhere; it only reads what your client already receives.

Only votes to abandon are supported. Votes to dismiss (kick) are not.

## Note

Vote starters are anonymous in game on purpose. Please use this responsibly. Like every third-party plugin,
using it is against the FFXIV terms of service.

## Icon

`XIVoteck/images/icon.png` is drawn by `tools/make_icon.py` (`python tools/make_icon.py`).
