# TODO List

Ordered by complexity (simplest to most complex).

## Group 1: External Configuration *(Low)* — Completed
- [x] Move settings into `config.json` (`DeviceName`, `BaseDestinationPath`, `DeviceRootPath`, `ImportantFolders`) so the app runs without recompiling.

## Group 2: State Persistence *(Low–Medium)* — Completed
- [x] Persist sync timestamps in `sync_state.json` via `StateManager` with explicit `DateTimeKind.Utc` normalization.

## Group 3: Functional Improvements & Diagnostics *(Low–Medium)* — Completed
- [x] Structured colored logs (`[DOWNLOAD]`, `[SKIP]`, `[OVERWRITE]`, `[ERROR]`, `[INFO]`) and summary counters.
- [x] 4-rule decision algorithm:
  1. Filename date (or `LastWriteTime` fallback) `< lastSync` → skip.
  2. File exists with same size → skip.
  3. File exists with different size → overwrite.
  4. File does not exist → download.
- [x] Handle `LastWriteTime == null` (WhatsApp/Telegram) with cautious download.

## Group 4: Performance & Reliability Optimization *(Medium–High)* — Completed
- [x] Async pipeline using `System.Threading.Channels.Channel` (capacity 16) replacing blocking `Task.WhenAll`.
- [x] Direct disk streaming (`.tmp`) for large files (`>= 50 MB`); pre-sized `MemoryStream` for files `< 50 MB`.
- [x] Atomic writes (`.tmp` → `File.Move` with overwrite) and temp-file cleanup on failure.
- [x] Guaranteed flush of queued writes on USB disconnect (`finally` block).
- [x] Guaranteed `MemoryStream` disposal on `DownloadFile` errors.
- [x] Filter 1 fix: compare `.Date` only when filename has no time component (e.g., `IMG-YYYYMMDD-WAxxxx`).
- [x] Thread-safe counters in `SyncResult` incremented only after successful write; `lock` on `WriteColored`.
- [x] `[GeneratedRegex]`, created-directory cache (`_createdDirs`), and per-folder local file/size index.

## Group 5: Code Refactoring *(High)* — Completed
- [x] Split responsibilities across `FileSynchronizer`, `ConfigurationLoader`, `StateManager`, `DeviceConnector`, `AppConfig`, `SyncState`, and `SyncResult`; keep `Program.Main` as pure orchestrator.

## Group 6: Reliability, Distribution & Usability — Completed
- [x] **Per-folder checkpoints in `sync_state.json` (`LastSyncByFolder`)**: completed folders save their UTC timestamp immediately; newly added folders start from `DateTime.MinValue`; global `LastSyncTimestamp` key removed.
- [x] **Public repo cleanup & `CHANGELOG.md`**: `config.json` and `sync_state.json` gitignored; added `config.example.json` template and `CHANGELOG.md`.
- [x] **Standalone Windows executable**: added `Properties/PublishProfiles/win-x64.pubxml` (single-file self-contained `win-x64`).
- [x] **Interactive first-run console wizard**: added `ConfigWizard.cs` to detect MTP devices and create `config.json` when missing.

## Group 7: Future Enhancements *(Medium)*
- [x] **EXIF / QuickTime capture date reading (`MediaMetadataHelper.cs`)**: integrated `MetadataExtractor` to set `CreationTime` and `LastWriteTime` from original capture dates, falling back to the filename date.
- [ ] Smart renaming: `YYYY-MM-DD_HH-MM-SS.jpg` from capture date.
- [ ] Automatic organization into year/month subfolders.
- [ ] Logging GPS location or camera device model.
