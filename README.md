# Dumpster Gang Max Player Mod

Set up a 5–10 player lobby in the Steam version of Dumpster Gang. The Windows installer includes Six Players 0.2.1 and UE4SS 4.0.0 and runs offline. The default is **six players including the host**.

**[Download Dumpster-Gang-Max-Player-Mod.exe](https://github.com/Anonymous-cheese/Dumpster-Gang-Max-Player-Mod/releases/latest/download/Dumpster-Gang-Max-Player-Mod.exe)** · [Releases](https://github.com/Anonymous-cheese/Dumpster-Gang-Max-Player-Mod/releases) · [Report a bug](https://github.com/Anonymous-cheese/Dumpster-Gang-Max-Player-Mod/issues/new?template=bug_report.yml)

![Dumpster Gang Max Player Mod with the six-player default selected](docs/installer.png)

## Host a lobby

1. Close Dumpster Gang, disable other lobby-size mods, and run **Dumpster-Gang-Max-Player-Mod.exe**.
2. Check the game folder. If Steam detection misses it, click **Browse** and select `RaccoonGame.exe`. Steam's **Manage → Browse local files** opens the right folder.
3. Choose the total number of players and click **Install mod**. Wait for **Files verified**.
4. Launch through Steam and select **Play With Friends → Host** to create a new lobby. Start with just the host running the mod.

The installer is unsigned. Windows may show a publisher warning. Download it from a source you trust.

## Compatibility and limits

- 64-bit Windows 10 or 11 with .NET Framework 4.8 and the Steam version of Dumpster Gang. The mod targets game 1.0.2.1, Steam build 27465015. Other builds trigger a warning.
- Setup verifies its built-in package before installing. On a clean game folder it installs the bundled [UE4SS 4.0.0](https://github.com/UE4SS-RE/RE-UE4SS/releases/tag/v4.0.0) loader and its license. If you already use UE4SS, setup keeps your loader and settings.
- Other player counts are experimental. File verification cannot confirm that extra players can join, travel between levels or use voice chat. Client requirements remain unverified for this release.
- After hosting, press **F8** and check `RaccoonGame\Binaries\Win64\ue4ss\UE4SS.log` for the selected `CachedMaxPlayers` and `Session hooks registered=5/5`. Keep logs private because they can contain identifiers and invite codes.

## Change the player count or undo

Close the game and reopen the installer. **Apply changes** updates the limit. **Undo setup** restores the previous configuration using `SixPlayers.restore` in the game's root folder. Keep that file. A pre-existing or shared loader stays in place. If you edit the installed script by hand, setup may stop to protect your changes.

## Build and test

From the repository root in PowerShell on Windows, run

```powershell
.\Build.ps1
```

This builds `bin\Dumpster-Gang-Max-Player-Mod.exe` with the .NET Framework compiler and the package in `payload`. To run the installer checks, run

```powershell
.\Build.ps1 -Test
```

Tests use isolated game folders under `bin` and leave them there for inspection.
