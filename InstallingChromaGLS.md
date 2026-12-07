# Installing ChromaGLS

[Project overview](README.md) | [Using ChromaGLS](UsingChromaGLS.md)

## Installation

1. Download the ZIP for your Beat Saber version from [Releases](https://github.com/EklipZgit/BeatSaberChromaGLS/releases). Use a published game-specific package, not GitHub's source-code archive.
2. Install the dependencies below, using versions compatible with your game.
3. With Beat Saber closed, extract the package into the game installation root. Its `Plugins` folder should merge with the game's `Plugins` folder.
4. Start the game and open the **ChromaGLS** tab in the gameplay setup's mod settings.

| Dependency | Minimum declared version |
|---|---|
| BSIPA | `4.2.2` |
| BeatToTheFuture | `1.0.0` |
| CustomJSONData | `2.5.2` |
| SongCore | `3.11.1` |
| BeatSaberMarkupLanguage (BSML) | `1.5.9` |
| SiraUtil | `3.0.5` |

Build targets with working local dependencies are 1.29.1, 1.34.2, 1.37.1, 1.40.8, 1.42.1, and 1.44.1. Check the release's actual assets for available downloads. The 1.44.2 target is not ready for normal use because compatible dependencies are incomplete.

ChromaGLS works alongside Chroma and Heck; it does not require replacing their DLLs. BeatToTheFuture supplies V4-to-V3 compatibility for newer maps.

## Settings and Updates

The ChromaGLS tab has four public toggles:

| Setting | Default | Effect |
|---|---|---|
| Enable ChromaGLS | On | Enable or disable custom GLS lighting immediately, without restarting the game. |
| Enable Ferrofluid Info Button | On | Show the reactive ferrofluid map indicator around SongCore's info button for difficulties requiring or suggesting ChromaGLS. |
| Enable Ferrofluid Cube | Off | Show a ferrofluid cube fidget toy on the main-menu floor. |
| Enable Ferrofluid Sphere | Off | Show a ferrofluid sphere fidget toy on the main-menu floor. |

These preferences persist across launches. The ferrofluid visuals are optional and have separate toggles from gameplay lighting.

At startup, ChromaGLS checks GitHub's latest published stable release once. When an update passes its game-version compatibility check, the main menu shows **ChromaGLS has an update available!**, the installed and available plugin versions, and a **Find the latest here** link. Clicking the link opens the release page; it does not install anything.

There is no alert if your game is older than every version targeted by the release's ZIP assets. This check is not a promise that a ZIP exists for your exact game version: choose a matching asset on the release page. Offline or failed checks do not interrupt play and are retried on the next launch.

## Troubleshooting

If custom colors are missing in game, make sure **Enable ChromaGLS** is on, the package matches your Beat Saber version, and its dependencies loaded.

For loading errors, inspect your installation's live `Logs/_latest.log` or `Logs_latest.log`.
