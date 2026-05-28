# Sift

Sift is a Windows desktop tool for Path of Exile 2 price checking, stash item scanning, crafting planning, live XP and loot tracking, leveling checklists, chat command hotkeys, and currency market views.

## Download

Install the latest release from:

https://github.com/Isayi9999/sift-public/releases/latest

Sift installs with Velopack and updates itself automatically.

## Documentation

Full user documentation is published at:

https://isayi9999.github.io/sift-public/

The docs source lives in [`docs-site`](docs-site/) and is built with VitePress.

## Memory Reading Notice

Sift can run without reading Path of Exile 2 process memory for price checking, stash scanning, crafting, market views, chat commands, and manual checklists.

Live tracking has an optional memory-reading mode for quality-of-life XP, zone, map, and loot tracking. It is disabled by default and requires an in-app acknowledgement. Read-only process access may still be against GGG's Terms of Service or anti-cheat policy, so use it at your own discretion.

## Main Features

- In-game price check overlay using hovered item clipboard text and GGG trade data.
- Stash Scanner for queueing, de-duplicating, and pricing hovered stash items.
- Crafting Advisor with mod selection, base theorycrafting, optional pools, recovery planning, and Monte Carlo budget ranges.
- Live Tracking for XP, deaths, zones, map runs, map modifiers, and inventory currency deltas.
- XP and Loot Analytics for stored session history.
- Leveling checklist for permanent campaign rewards.
- Currency Trends, Pulse, and Arbitrage tools backed by poe.ninja data.
- Chat command hotkeys with `@last` whisper substitution.

## Development

Build and test the app:

```powershell
dotnet test Sift.sln -c Release
```

Build the documentation site:

```powershell
cd docs-site
npm run build
```

## Data

Sift stores settings, encrypted sessions, OAuth tokens, price cache, XP history, loot deltas, leveling progress, and chat command bindings locally under:

```text
%LOCALAPPDATA%\Sift\
```
