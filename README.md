# RB Squad Launcher (desktop app)

A small cross-platform desktop app (Windows + Linux) that gets you into the
**RB | Royal Battalion [ENG]** Squad server with one click — and on a schedule,
so the community can pile in together and seed the server.

It is a front-end for the [RB Squad launcher bridge](../rb-squad-launcher) HTTP
service: the app asks the bridge for a fresh `steam://joinlobby` link and opens
it locally, which pulls your Squad into the server. The app never touches the
EOS/Steam internals — that all lives in the bridge.

![RB Squad Launcher](docs/screenshot.png)

## What it does

- **Join RB now** — one button. Calls the bridge and opens the join link in
  Steam (Windows: shell-executes the `steam:` URL; Linux: `xdg-open`).
- **Schedule + Arm** — pick weekdays and a time, press **Arm**, and the app
  auto-joins at that time on each selected day while it's running. Everyone
  arming for the same time (e.g. 17:00) joins together to seed.
- **Live / seeding indicator** — polls the bridge's `/server` info and shows
  **SEEDING** (a `Seed` map), **LOW POP** (below the live threshold) or **LIVE**.
  The tool is for seeding, so *Do not join if the server is live* is ticked by default: a
  scheduled auto-join fires only while the server isn't live and is skipped once it's live
  (seeding done). Untick it to fire the scheduled join regardless. (Applies to scheduled
  joins only — the Join button always joins now.)
- **Starts Squad for you** — opening the join link cold-launches Squad, and the game joins
  the party before it finishes loading and never reaches the server. So if Squad isn't
  already running, Join (and a scheduled auto-join) first launches it via Steam
  (`steam://run/393380`), waits until it reaches the main menu by tailing `SquadGame.log`
  (Windows and Linux/Proton paths; ~3 min timeout, fixed-delay fallback if the log isn't
  found), then opens the join link. If Squad is already at the menu it joins immediately.
  Toggle under *File ▸ Auto-start Squad if it isn't running* (on by default); turn it off
  to have Join warn instead when Squad isn't running.
- **Recovers from failed joins** — after opening the link, the app reads `SquadGame.log` to
  confirm the player actually reached the server. If a join it started *from the main menu*
  doesn't land (stale party, failed travel, stuck at the menu), it force-restarts Squad and
  retries once with a fresh link. It only ever engages from a menu state, so it never reboots
  an already in-game session. Toggle under *File ▸ Restart Squad and retry if a join fails*
  (on by default).
- **Start on boot** (File menu) — launch at login so an armed schedule survives
  reboots. Windows uses the per-user `Run` key; Linux uses an XDG autostart entry.
- **Close / minimize to tray** (File menu, on by default) — closing or minimizing
  the window hides it to the system tray and the app keeps running, so an armed
  schedule still fires. The tray menu has Show, Join RB now, Arm/Disarm and Exit.
- Settings (bridge URL, optional API key, live threshold) persist to
  `settings.json` in the per-user app data folder.

## Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/download) to build.
- Steam + Squad running on the machine you join from.
- The RB bridge reachable at the configured **Bridge URL** (default
  `http://127.0.0.1:3000`). If the bridge runs on another box, point the app at
  its address and set the matching API key.

## Build & run

```bash
dotnet run
```

## Publish a self-contained single-file build

No .NET install needed on the target machine; the runtime and native libraries
are bundled into one executable (~95–100 MB).

Windows → `publish/win-x64/RbSquadLauncher.exe`:

```bash
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish/win-x64
```

Linux → `publish/linux-x64/RbSquadLauncher`:

```bash
dotnet publish -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish/linux-x64
```

## Stack

- [Avalonia UI](https://avaloniaui.net/) 11.3 (cross-platform .NET),
  `net10.0`, MVVM via CommunityToolkit.Mvvm.
- Branding (near-black `#08080a`, gold `#c8a84e`, the lion crest) taken from
  [royalbattalion.xyz](https://royalbattalion.xyz/).

Not affiliated with Offworld Industries or Valve.
