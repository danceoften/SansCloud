<p align="center">
  <img src="SansCloud.svg" alt="SansCloud — Your files. Your machine." width="640" />
</p>

# SansCloud — Android File Synchronizer

C# console application that synchronizes files from an Android device (connected via MTP) to a local folder on a Windows PC. It downloads only new files since the last run, preserves the folder structure and original metadata (EXIF/GPS/camera), and sets filesystem timestamps from EXIF/QuickTime capture dates (falling back to the date in the filename).

## Key Features

*   **Per-Folder Incremental Sync:** Each folder tracks its own UTC timestamp in `LastSyncByFolder` inside `sync_state.json`. Newly added folders automatically start from scratch (`DateTime.MinValue`).
*   **External Configuration & Interactive Wizard:** All settings live in `config.json`. If the file does not exist on first launch, an interactive console wizard (`ConfigWizard`) starts automatically.
*   **Folder Structure Preservation:** Mirrors the device folder tree inside the local destination directory.
*   **Smart Metadata Handling & Preservation:** Copies files bit-for-bit with no re-encoding, keeping all original metadata intact (GPS, camera model, orientation, etc.). Sets `CreationTime` and `LastWriteTime` from the EXIF/QuickTime capture date (falling back to the date parsed from the filename, e.g., `IMG_20231027_123000.jpg`).
*   **Colored Console Logging:** Distinct colors per action (`[DOWNLOAD]` green, `[OVERWRITE]` yellow). Silently skipped files produce no output.
*   **Async Write Pipeline:** MTP reads happen sequentially (a protocol constraint), while disk writes run in parallel through `System.Threading.Channels.Channel` (capacity 16). Large files (`>= 50 MB`) stream directly to disk to avoid saturating RAM.
*   **Atomic Writes & USB Reliability:** Each file is written to a `.tmp` file first and then finalized with `File.Move(..., overwrite: true)`. On USB disconnection, queued in-memory items are still flushed (`finally`) before exiting.
*   **Modular Architecture:** Cleanly split across single-responsibility classes.

## How It Works

### General Flow

1.  **Load Configuration & State:** Reads `config.json` and the per-folder last-sync timestamps from `sync_state.json`. Timestamps are always stored in UTC (`Z`) for timezone-safe comparisons.
2.  **Local Index & Device Scan:** For each folder, builds an in-memory local index (`Dictionary<string, long>`) of existing files and sizes at the destination, then queries the device via recursive `EnumerateFiles` (paths only, zero MTP metadata overhead). Two local filters run before any additional MTP calls.
3.  **Preliminary Local Filters (zero MTP cost):**
    1.  **Filter 1 — Date in filename:** Extracts the date (and optional time) using `[GeneratedRegex]`. When a time is present, compares the full timestamp (`< lastSyncTime`); when only a date is present (e.g., `IMG-YYYYMMDD-WAxxxx.jpg`), compares `.Date` only (`< lastSyncTime.Date`) so files created later the same day are not missed. Older files are silently skipped.
    2.  **Filter 2 — Local existence (files without a date in the name):** If already present in the local index → silently skipped, no MTP call.
4.  **4-Rule Decision Loop (candidate files only):** Calls `GetFileInfo` here to inspect `LastWriteTime` and `Length`:
    1.  **Rule 1 fallback — `LastWriteTime`:** Only for files without a date in the name. If `LastWriteTime` is older than the last sync → silently skipped. If `LastWriteTime` is null (known WhatsApp/Telegram behavior over MTP) → downloaded cautiously (subsequent runs skip it via Filter 2).
    2.  **Rule 2 — Exists + Same size:** Destination file exists with the exact same byte length → skip (counter incremented, no output).
    3.  **Rule 3 — Overwrite:** Destination file exists with a different size → `[OVERWRITE]`.
    4.  **Rule 4 — Download:** File does not exist locally → `[DOWNLOAD]`.
5.  **Async Atomic Writes & Large-File Streaming:**
    *   Files `< 50 MB`: read into a pre-sized `MemoryStream` (guaranteed `Dispose()` on error) and queued onto a `Channel<WriteWorkItem>` processed in parallel by the writer task.
    *   Files `>= 50 MB`: streamed directly to a `.tmp` file on disk (128 KB buffer), avoiding RAM/LOH pressure.
    *   All files are finalized atomically (`File.Move` with overwrite), and `SyncResult` counters/logs are updated thread-safely only after a successful write.
    *   On completion or USB disconnect, the `finally` block completes the channel and awaits a full flush of already-downloaded files.
6.  **Metadata Timestamps:** Because files are copied bit-for-bit without re-encoding, all original metadata (GPS, camera model, orientation, etc.) remain intact whenever present on the source file *(images received via WhatsApp/Telegram may already be stripped at source)*. After finalization, `MediaMetadataHelper` reads the capture date read-only from EXIF (`TagDateTimeOriginal` / `TagDateTimeDigitized` / `IFD0`) or QuickTime (`TagCreated`) via `MetadataExtractor`. If missing, falls back to the date parsed from the filename to set `CreationTime` and `LastWriteTime`.
7.  **Per-Folder Checkpoint:** After each folder completes with zero errors (`folderErrors == 0`), its entry in `LastSyncByFolder` is immediately persisted to `sync_state.json` using `syncStartTime` (UTC). Folders with errors retain their previous timestamp; on USB disconnection, previously completed folders remain saved.

### Filename Date Extraction

`GetTimeFromFileName` recognizes the most common naming patterns:

*   `IMG_20231027_123000.jpg` → date `2023-10-27`, time `12:30:00`
*   `IMG-20231027-WA0004.jpg` → date `2023-10-27`, no time (WhatsApp)
*   `VID-20231027-WA0004.mp4` → date `2023-10-27`, no time (WhatsApp)
*   Telegram files with numeric names → no date, uses `LastWriteTime`

The regex validates year (`20xx`), month (`01-12`), and day (`01-31`) before parsing. Time is matched as a 6-digit sequence following the date.

### Timezone Handling

All `DateTime` values are normalized to UTC:
*   Timestamps read from `sync_state.json` are forced to `DateTimeKind.Utc` after deserialization.
*   Dates extracted from filenames use `DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal`.
*   `MediaFileInfo.LastWriteTime` (always `Unspecified`) is converted with `DateTime.SpecifyKind(..., DateTimeKind.Utc)`.

## Project Structure

*   `Program.cs`: `async` entry point. Orchestrates config loading/wizard, state reading, device connection, sync execution, and summary output.
*   `FileSynchronizer.cs`: Core sync engine. Folder scanning, 4-rule decision loop, async write pipeline.
*   `MediaMetadataHelper.cs`: Reads original capture dates from EXIF/QuickTime metadata using `MetadataExtractor`.
*   `ConfigWizard.cs`: Interactive console wizard to generate `config.json` on first launch.
*   `ConfigurationLoader.cs`: Reads and deserializes `config.json`.
*   `StateManager.cs`: Reads and writes `sync_state.json` with UTC normalization.
*   `DeviceConnector.cs`: Discovers and connects to the Android device over MTP.
*   `SansCloud.svg`, `SansCloud-icon.svg`, `SansCloud.ico`: Repository banner and Windows executable icon.
*   `AppConfig.cs`, `SyncState.cs`, `SyncResult.cs`: DTOs for configuration, state, and sync counters.
*   `config.json`: Local user configuration file (gitignored).
*   `sync_state.json`: Auto-generated state file with per-folder UTC checkpoints (gitignored).

## Quick Start

### 1. Prerequisites

*   **Windows PC** *(Windows-only: targets `net10.0-windows` and uses Windows Portable Devices / WPD COM APIs via `MediaDevices`)*.
*   .NET 10 SDK (`net10.0-windows`) if building from source.
*   Android device connected via USB in "File Transfer" (MTP) mode.

### 2. Configuration

If `config.json` does not exist yet, simply run the app and follow the interactive **console wizard** to pick your MTP device, destination folder, and folders to sync.

Alternatively, copy `config.example.json` to `config.json` and fill in:

*   `DeviceName`: Exact device name as shown in File Explorer.
*   `BaseDestinationPath`: Local destination directory on your PC.
*   `DeviceRootPath`: Root path on the device (e.g., `\Internal shared storage`).
*   `ImportantFolders`: Array of absolute device paths to synchronize.

### 3. Setting a Starting Date (Optional)

To manually set the starting timestamp for a specific folder in `sync_state.json`:

```json
{
  "LastSyncByFolder": {
    "\\Internal shared storage\\DCIM\\Camera": "2024-01-01T00:00:00Z"
  }
}
```

### 4. Run from Source

```bash
dotnet run
```

### 5. Build Standalone Windows Executable (`.exe`)

```bash
dotnet publish -p:PublishProfile=win-x64
```

The self-contained single-file executable is generated in `bin\Release\net10.0-windows\win-x64\publish\`.

### 6. Operational Notes

*   If `sync_state.json` does not exist (or a folder is not yet listed in `LastSyncByFolder`), that folder starts from scratch (`DateTime.MinValue`).
*   WhatsApp/Telegram files with null `LastWriteTime` and no date in the filename are downloaded once; subsequent runs skip them via Filter 2.
*   Each folder's saved checkpoint is the sync **start** timestamp, updated **only if that folder completes without errors**.
*   Files whose filename date precedes the folder checkpoint are silently skipped with zero extra MTP calls.

## License

MIT — see [LICENSE](LICENSE).

## Note

Parts of this project were vibecoded with AI assistance.
