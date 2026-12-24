# Changelog

Tutte le modifiche rilevanti a questo progetto saranno documentate in questo file.

## [Unreleased]

## [0.9.0-beta] - 2026-12-24

### Added
- **Banner e icona app**: aggiunti `SansCloud.svg` (banner del repository inserito nel `README.md`), `SansCloud-icon.svg` (sorgente quadrato semplificato) e `SansCloud.ico` multi-risoluzione (16/32/48/256 px) collegata a `SansCloud.exe` tramite `<ApplicationIcon>`.
- **Lettura metadati EXIF / QuickTime (`MediaMetadataHelper.cs`)** tramite `MetadataExtractor 2.10.0`: imposta `CreationTime` e `LastWriteTime` usando la data di scatto originale (con fallback alla data nel nome file).
- **Licenza MIT (`LICENSE`)** e workflow GitHub Actions (`.github/workflows/release.yml`) per la build e la pubblicazione automatica dell'eseguibile `win-x64` sui tag `v*`.
- **Checkpoint per cartella (`LastSyncByFolder`)** in `sync_state.json`: ogni cartella completata senza errori aggiorna subito il proprio timestamp UTC; le nuove cartelle aggiunte in `config.json` partono automaticamente da zero (`DateTime.MinValue`).
- **Wizard console al primo avvio (`ConfigWizard.cs`)**: se `config.json` non esiste, guida l'utente nel rilevamento del dispositivo MTP, scelta della cartella di destinazione e lista delle cartelle da sincronizzare.
- **Profilo di publish Windows standalone** (`Properties/PublishProfiles/win-x64.pubxml`) per generare un singolo eseguibile `.exe` self-contained (`win-x64`).
- `config.example.json` come template di configurazione privo di dati personali.

### Changed
- Progetto, soluzione e artifact CI rinominati in `SansCloud` (`SansCloud.csproj`, `SansCloud.sln`, `SansCloud-win-x64`).
- `FileSynchronizer`: pipeline asincrona per cartella con `System.Threading.Channels.Channel`, streaming diretto su disco per file `>= 50 MB`, scrittura atomica `.tmp` -> `File.Move`, flush garantito su disconnessione USB, `[GeneratedRegex]`, indice locale per cartella e cache delle directory create.
- `SyncResult`: contatori thread-safe (`Interlocked` / `Volatile.Read`) aggiornati solo a scrittura completata.
- `StateManager` / `SyncState`: rimossa la chiave globale `LastSyncTimestamp` in favore di `LastSyncByFolder`.
- `.gitignore`: esclusi `config.json` e `sync_state.json` dal versionamento.

### Fixed
- Condizionato `config.json` a `Condition="Exists('config.json')"` in `SansCloud.csproj` per consentire build e publish puliti in CI/CD senza file locali ignorati da Git.
- Confronto solo per `.Date` quando il nome file contiene una data `YYYYMMDD` senza ora (es. `IMG-YYYYMMDD-WAxxxx.jpg`), evitando di perdere file creati nella stessa giornata dopo una sincronizzazione precedente.
- `Dispose()` garantito di `MemoryStream` in caso di errore su `DownloadFile`.
- `lock` su `WriteColored` per evitare colori mescolati in console.
