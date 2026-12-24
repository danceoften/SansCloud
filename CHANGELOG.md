# Changelog

All notable changes to this project will be documented in this file.

## [Unreleased]

### Changed
- Renamed `todo.txt` to `TODO.md` and formatted it as GitHub Flavored Markdown with checklists.
- Translated `README.md`, `CHANGELOG.md`, and `todo.txt` to English only, added Windows-only prerequisite details, and added a note in `README.md` stating that parts of the project were vibecoded.

## [0.9.0-beta] - 2026-12-24

### Added
- **Repository banner & app icon:** added `SansCloud.svg` (embedded in `README.md`), `SansCloud-icon.svg` (simplified square icon source), and multi-resolution `SansCloud.ico` (16/32/48/256 px) wired into `SansCloud.exe` via `<ApplicationIcon>`.
- **EXIF / QuickTime metadata reading (`MediaMetadataHelper.cs`)** using `MetadataExtractor 2.10.0`: sets `CreationTime` and `LastWriteTime` from the original capture date (falling back to the date in the filename).
- **MIT License (`LICENSE`)** and GitHub Actions workflow (`.github/workflows/release.yml`) to build and publish the standalone `win-x64` executable automatically on `v*` tags.
- **Per-folder checkpoints (`LastSyncByFolder`)** in `sync_state.json`: each folder that completes with zero errors immediately persists its UTC timestamp; newly added folders in `config.json` automatically start from scratch (`DateTime.MinValue`).
- **First-run console wizard (`ConfigWizard.cs`):** when `config.json` is missing, guides the user through MTP device discovery, destination folder selection, and folders to synchronize.
- **Standalone Windows publish profile** (`Properties/PublishProfiles/win-x64.pubxml`) to build a self-contained single-file `win-x64` executable.
- `config.example.json` template without personal data.

### Changed
- Project, solution, and CI artifact renamed to `SansCloud` (`SansCloud.csproj`, `SansCloud.sln`, `SansCloud-win-x64`).
- `FileSynchronizer`: per-folder async pipeline using `System.Threading.Channels.Channel`, direct disk streaming for files `>= 50 MB`, atomic `.tmp` -> `File.Move` writes, guaranteed flush on USB disconnect, `[GeneratedRegex]`, per-folder local index, and created-directory cache.
- `SyncResult`: thread-safe counters (`Interlocked` / `Volatile.Read`) updated only after writes succeed.
- `StateManager` / `SyncState`: replaced global `LastSyncTimestamp` with `LastSyncByFolder`.
- `.gitignore`: excluded `config.json` and `sync_state.json` from version control.

### Fixed
- Conditioned `config.json` on `Condition="Exists('config.json')"` in `SansCloud.csproj` so clean CI/CD builds and publishes succeed without gitignored local files.
- Compare `.Date` only when a filename contains a `YYYYMMDD` date without a time component (e.g., `IMG-YYYYMMDD-WAxxxx.jpg`), preventing skipped files created later the same day after an earlier sync.
- Guaranteed `MemoryStream` disposal on `DownloadFile` errors.
- Added `lock` in `WriteColored` to prevent interleaved console colors.
