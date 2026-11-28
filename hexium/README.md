# PiercingCrossbows

By **delledev**.

PiercingCrossbows adds configurable piercing and reload options to vanilla Valheim crossbows. It uses the game's existing weapons and bolts. All settings start at vanilla behavior.

- Let one bolt pass through multiple enemies, with an optional limit on additional hits.
- Scale the direct damage of every bolt, including shots without piercing.
- Adjust how much damage a bolt retains or gains with each pierce.
- Adjust reload speed on top of the vanilla crossbow skill bonus.
- Start and continue reloading while running or sprinting.

## Source and maintenance

I released the source under the MIT License. I probably won't update the mod, so feel free to fork, modify, or redistribute it under the license terms. [Source on GitHub](https://github.com/delledev/PiercingCrossbows)

## Installation

In Gale, select your Valheim profile, install PiercingCrossbows from Hexium, and launch the game in modded mode. [Hexium mod manager guide](https://hexium.gg/mod-manager)

For a manual install, set up BepInExPack Valheim 5.4.2360 and Conditional Config Sync 1.0.11 or newer, then place `plugins/PiercingCrossbows.dll` from this archive in `BepInEx/plugins/PiercingCrossbows/`. Launch the game once to generate `BepInEx/config/com.delle.piercingcrossbows.cfg`. With a mod manager, look under the selected profile's BepInEx directory. [Conditional Config Sync on Hexium](https://valheim.hexium.gg/mods/shudnal/ConditionalConfigSync)

## Configuration

All seven options are in one Settings section in the configuration file and in the optional Valheim Configuration Manager by shudnal. The mod imports existing values from earlier preview sections when it first loads. If both locations contain a value, [Settings] takes precedence. For file edits, restart the game or reload the config with a tool that calls BepInEx's config reload. Reload options apply live to active reloads. Piercing amount and damage settings apply to newly fired bolts. The master switch also gates piercing on bolts already in flight.

| Setting | Default | Accepted values and examples |
| --- | --- | --- |
| `Enabled` | `true` | `true` or `false`. Set `false` for vanilla mechanics. |
| `ReloadWhileRunning` | `false` | `true` or `false`. Set `true` to reload while running or sprinting. |
| `ReloadSpeedMultiplier` | `1.0` | Finite numbers greater than zero. `2.0` halves the skill-adjusted duration. `0.5` doubles it. |
| `FlatDamageMultiplier` | `1.0` | Finite numbers of zero or greater. `1.5` adds 50% direct bolt damage, including on the first hit. `0.0` removes direct bolt damage. |
| `PierceAmount` | `0` | Integers from `-1` up. `0` uses vanilla behavior, `3` allows up to four enemies, and `-1` is unlimited within the bolt's normal lifetime. |
| `PierceDamageMultiplier` | `1.0` | Finite numbers of zero or greater. `0.8` gives 100%, 80%, and 64% on the first three enemies. `1.2` gives 100%, 120%, and 144%. `0.0` removes later direct damage. |
| `DebugLogging` | `false` | `true` or `false`. Enable BepInEx's Debug log level to see diagnostic messages. |

`PierceAmount` counts **additional enemies** beyond the first target. Direct bolt damage is scaled before the target's resistances. The first enemy takes vanilla damage times `FlatDamageMultiplier`. Each later enemy also gets one more factor of `PierceDamageMultiplier`. For example, with `1.5` flat and `0.8` per pierce, a 100-damage bolt deals 150, 120, then 96 damage before resistances. Direct damage to objects uses the flat multiplier. Vanilla status effect and impact rules still apply at zero direct damage. High positive multipliers are bounded to keep damage finite. The reload multiplier applies to reload **speed**. The game divides its skill-adjusted reload duration by that value. Invalid numeric settings use the listed defaults.

### Vanilla behavior

```ini
[Settings]
Enabled = true

ReloadWhileRunning = false
ReloadSpeedMultiplier = 1.0

FlatDamageMultiplier = 1.0
PierceAmount = 0
PierceDamageMultiplier = 1.0

DebugLogging = false
```

### Enhanced crossbows

```ini
[Settings]
Enabled = true

ReloadWhileRunning = true
ReloadSpeedMultiplier = 1.5

FlatDamageMultiplier = 1.25
PierceAmount = 3
PierceDamageMultiplier = 0.8

DebugLogging = false
```

### Unlimited full-damage piercing

```ini
[Settings]
Enabled = true

ReloadWhileRunning = true
ReloadSpeedMultiplier = 2.0

FlatDamageMultiplier = 1.0
PierceAmount = -1
PierceDamageMultiplier = 1.0

DebugLogging = false
```

## Multiplayer

Install the same PiercingCrossbows release and Conditional Config Sync 1.0.11 or newer on the host or dedicated server and on each joining client. Replace earlier preview builds on both sides before joining.

All seven entries are server-controlled by default. In shudnal's Valheim Configuration Manager, the host or a server administrator can click an entry's **S** to switch it to client control, or click **C** to restore server control. Server-controlled entries are read-only for ordinary clients. A client-controlled entry uses each player's own saved value. For a dedicated server, you can also edit the server's `BepInEx/config/com.delle.piercingcrossbows.cfg` and restart or reload the configuration. [Valheim Configuration Manager](https://github.com/shudnal/ConfigurationManager)


The firing peer still owns the bolt, and the target's owner still processes Valheim's damage RPC. Settings synchronization governs compatible clients. It provides no anti-cheat enforcement against modified clients. A remote target can reject a hit if its state changes before the damage RPC arrives. The new owner of a projectile does not inherit its piercing state.

## Compatibility and limits

Built and checked against Valheim **1.0.31** and BepInEx **5.4.23.6**. Harmony is provided by the required BepInEx pack. Other Valheim versions and mods that change projectile impact handling or reload queues have not been tested.

Valheim 1.0.31 uses a fixed-speed reload animation without a reload-specific speed parameter. The progress bar, loaded state and completion trigger follow the configured duration. The upper-body animation can be cut short or finish early at non-default speeds. Movement and attack animation timing remain vanilla.

Both the Valheim client and dedicated server assemblies were checked. The six vanilla bolt prefabs use the direct-hit path used by the mod. I smoke-tested the initial build in my game. Multiplayer and later Valheim versions remain unverified.

## Uninstallation

Disable or remove PiercingCrossbows from the mod manager profile, or remove its DLL from the manual installation folder with the game closed. The configuration file can also be removed. The mod adds no items, recipes, or saved progression.

## License

MIT License

Copyright (c) 2026 delledev

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
