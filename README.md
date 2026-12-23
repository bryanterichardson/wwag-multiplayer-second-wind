# Second Wind

**Wizard with a Gun** can disconnect a guest with "Your state diverged from the host's" even when both players have the same items. Checking inventories in different orders can make them appear different.

Second Wind automatically pauses play and compares inventories in a consistent order. If the worlds still disagree, it tries to restore the host's world on the guest's PC and verifies the result before resuming.

## Install

For private, two-player co-op on Windows Steam build `14446580`. **Both players need the same mod version.** Back up your saves first. Recovery is experimental and can discard guest-only changes.

1. Close the game. Download the **Extract-Here** ZIP from this repository's Releases page. It includes BepInEx. If you already have BepInEx 5, use the **Update** ZIP.
2. In Steam, right-click the game and select **Manage > Browse local files**. Extract the ZIP beside `wizardwithagun.exe`.
3. Launch through Steam. On the main menu, look in the **upper-right corner**, above your player name, for **Second Wind v0.2.4 | Enabled**. It stays visible until gameplay starts. This confirms the plugin loaded on this PC.
4. Join your friend. A separate **Automatic recovery enabled** notice appears briefly in the **upper-left corner** when both copies pair. The guest can press **F9** to test recovery.

If the badge is missing, check the active installation's BepInEx/LogOutput.log for Second Wind and any startup errors. When using a mod manager, launch the modded profile.

To uninstall, close the game and delete `BepInEx\plugins\SecondWind.dll`.

## Report a bug

If you still disconnect, save both players' `Player.log` files before restarting. Find them in `%USERPROFILE%\AppData\LocalLow\GalvanicGames\wizardwithagun`. Remove personal paths and player IDs, then open an issue with the logs, mod version and steps to reproduce.

## Contribute

Fork the repo and run `.\test.ps1` in PowerShell to build and test. You'll need the game, the .NET Framework 4.x compiler and [BepInEx 5.4.21 x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.21). For custom paths, pass `-GameDir` and `-BepInExCore`. Open a pull request describing your change and how you tested it.

## License

[Zero-Clause BSD](LICENSE) covers the mod source. Third-party dependencies retain their own terms.
