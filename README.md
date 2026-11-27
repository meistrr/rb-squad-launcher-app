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
  By default auto-join fires at the scheduled time regardless, so you help seed;
  tick *Only auto-join once the server is live* to wait for a full match instead.
- **Start on boot** (File menu) — launch at login so an armed schedule survives
  reboots. Windows uses the per-user `Run` key; Linux uses an XDG autostart entry.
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

## Publish a self-contained build

Windows:

```bash
dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
```

Linux:

```bash
dotnet publish -c Release -r linux-x64 --self-contained -p:PublishSingleFile=true
```

## Stack

- [Avalonia UI](https://avaloniaui.net/) 11.3 (cross-platform .NET),
  `net10.0`, MVVM via CommunityToolkit.Mvvm.
- Branding (near-black `#08080a`, gold `#c8a84e`, the lion crest) taken from
  [royalbattalion.xyz](https://royalbattalion.xyz/).

Not affiliated with Offworld Industries or Valve.
