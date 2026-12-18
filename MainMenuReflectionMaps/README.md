# Main-menu reflection maps

These are the Beat Saber main-menu HDR room and floor reflection captures used by ChromaGLS's main-menu fidget toys to achieve super fast, high quality 3d reflections. The standard tier contains 512px room faces, the 'high' reflection quality maps are 1024px room faces, and the 'ultra' maps are 2048px room faces. All tiers share one tightly cropped 512px floor-feet texture.

The packed reflection bundle is roughly 295 MiB with the 2048px Ultra faces included, and these captures rarely change. They therefore live in this minimal Unity project outside `Ferrofluid.Unity` and are published independently as `reflections-v<version>` GitHub releases. Those releases use `makeLatest: false` so the plugin's `/releases/latest` URL continues to mean the latest ChromaGLS plugin release.

At runtime, ChromaGLS downloads and loads the pack through Unity's `AssetBundle` loader (`FerrofluidReflectionPackService` / `FerrofluidRoomReflections`) only when players enable the fidget toys and accept the download. The large optional maps are not bundled with every ChromaGLS plugin release.

## Updating and publishing

1. Replace textures or `capture-metadata.json` files under `SourceTextures/RoomReflections/` and `SourceTextures/RoomReflectionsHigh/`.
2. Bump `ReflectionPackVersion.txt` using `MAJOR.MINOR.PATCH` versioning.
3. Optionally test locally with `pwsh ./MainMenuReflectionMaps/BuildReflectionMapsBundle.ps1` from the repository root.
4. Push the change.
5. Run **GitHub Actions** -> **Publish reflection maps** -> **Run workflow**.

## Local game deployment

- `pwsh ./MainMenuReflectionMaps/BuildReflectionMapsBundle.ps1 -DeployToGame` builds or verifies the local pack, then installs it into every Beat Saber directory exposed through `BEATSABER_*` environment variables. Use `-GameVersion 1.44.1` to deploy only that version. ChromaGLS uses the local pack immediately, while still offering the matching GitHub release as an update. Declining that prompt keeps the local pack active.
