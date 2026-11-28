# PiercingCrossbows

A BepInEx 5 and Harmony mod for Valheim by **delledev**. See the player documentation for features, configuration, and multiplayer limits. [Player documentation](hexium/README.md)

## Maintenance

I released this project under the MIT License and probably won't update it. Feel free to fork, modify, or redistribute it under the license terms.

## Build and package

Run these commands from the project root with PowerShell 7 on Windows. Building requires .NET SDK 8 or newer and local Valheim, BepInEx 5, and Conditional Config Sync 1.0.11 or newer assemblies. The scripts produce a .NET Framework 4.8 plugin for Valheim's Mono runtime.

```powershell
./scripts/build.ps1
./scripts/package.ps1
```

The build script looks in Steam libraries and default Gale profiles. To choose the input paths yourself, pass the Valheim installation or Managed directory and a BepInEx installation, profile, or core directory.

```powershell
./scripts/build.ps1 -ValheimPath 'D:\Games\Valheim' -BepInExPath 'D:\Profiles\Valheim'
```

The build accepts the `VALHEIM_PATH`, `BEPINEX_PATH`, and `CONDITIONAL_CONFIG_SYNC_PATH` environment variables and an optional `-DotnetPath`. To override the detected sync library, pass its DLL path with `-ConditionalConfigSyncPath`. Build outputs are written to `dist/`. When releasing a new version, update `<Version>` in the project, `hexium/manifest.json`, and `hexium/CHANGELOG.md`. The project generates the plugin version from the assembly version source.

## Publishing on Hexium

Upload the versioned ZIP from `dist/` under Valheim as **delledev** and select installation on **both client and server**. Hexium assumes BepInExPack Valheim. The manifest declares Conditional Config Sync, and Valheim Configuration Manager is optional. [Hexium packaging guide](https://hexium.gg/packaging)

## Implementation

- `Projectile.Setup` identifies crossbows from the originating weapon's item type, reload flag, and crossbow skill. On `Projectile.OnHit`, the mod deduplicates targets by network object identity and scales the direct hit before vanilla invokes damage. A continuing bolt bypasses only terminal impact work and retains its existing physics and lifetime. `ZNetView.OnDestroy` releases tracking state.
- `Player.UpdateActionQueue` adjusts the timer of an active crossbow reload from the game's skill-adjusted duration. The mod preserves progress when the multiplier changes.
- `Player.CheckRun` preserves a qualifying reload when sprinting clears the queue. `Character.UpdateWalking` bypasses the reload's movement slowdown for the same action. Other queue clears, including jumping and dodging, stay on their original paths.

- Conditional Config Sync registers the Settings entries as server-controlled by default and exposes its native ownership controls to Valheim Configuration Manager.

The Hexium package includes only the plugin and release metadata. The source is available under the [MIT License](LICENSE).
