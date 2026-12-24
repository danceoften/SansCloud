<p align="center">
  <img src="SansCloud.svg" alt="SansCloud — Your files. Your machine." width="640" />
</p>

# SansCloud — Sincronizzatore File Android

Applicazione console C# che sincronizza file da un dispositivo Android (collegato tramite MTP) a una cartella locale su PC Windows. Scarica solo i file nuovi rispetto all'ultima esecuzione, preserva la struttura delle cartelle e i metadati originali (EXIF/GPS/fotocamera), e imposta le date del filesystem in base alla data di scatto EXIF/QuickTime (o al nome del file come fallback).

## Funzionalità Principali

*   **Sincronizzazione Incrementale per Cartella:** Ogni cartella mantiene il proprio timestamp UTC in `LastSyncByFolder` dentro `sync_state.json`. Le nuove cartelle partono automaticamente da zero (`DateTime.MinValue`).
*   **Configurazione Esterna e Wizard Guidato:** Tutte le impostazioni sono in `config.json`. Se il file non esiste, al primo avvio parte automaticamente il wizard in console (`ConfigWizard`).
*   **Preservazione della Struttura:** Ricrea l'albero delle cartelle del dispositivo nella destinazione locale.
*   **Impostazione Intelligente e Preservazione dei Metadati:** Copia i file bit per bit senza ricodifica, mantenendo intatti tutti i metadati originali presenti (GPS, modello fotocamera, orientamento, ecc.). Imposta `CreationTime` e `LastWriteTime` dalla data di scatto EXIF/QuickTime (con fallback alla data estratta dal nome del file, es. `IMG_20231027_123000.jpg`).
*   **Logging Colorato:** Output in console con colori distinti per ogni azione (`[DOWNLOAD]` verde, `[OVERWRITE]` giallo). I file scartati silenziosamente non producono output.
*   **Scrittura Asincrona con Pipeline:** La lettura da MTP avviene sequenzialmente (vincolo del protocollo), mentre la scrittura su disco gira in parallelo tramite `System.Threading.Channels.Channel` (capacità 16). I file grandi (`>= 50 MB`) vengono scaricati in streaming diretto su disco per non saturare la RAM.
*   **Scrittura Atomica e Affidabilità USB:** Ogni file viene scritto prima come `.tmp` e poi spostato con `File.Move(..., overwrite: true)`. In caso di disconnessione USB, la coda dei file già scaricati in RAM viene comunque svuotata (`finally`) prima di terminare.
*   **Architettura Modulare:** Codice suddiviso in classi con responsabilità specifiche.

## Come Funziona

### Flusso Generale

1.  **Lettura Configurazione e Stato**: Legge `config.json` e il timestamp dell'ultima sync da `sync_state.json`. Il timestamp è sempre in formato UTC (`Z`) per garantire confronti corretti indipendentemente dal fuso orario.
2.  **Scansione Dispositivo e Indice Locale**: Per ogni cartella, costruisce un indice locale in memoria (`Dictionary<string, long>`) dei file e dimensioni già presenti nella destinazione, poi si connette via MTP e ottiene la lista di path stringa con `EnumerateFiles` ricorsivo (zero metadati trasmessi). Su questa lista vengono applicati due filtri locali prima di qualsiasi chiamata MTP aggiuntiva.
3.  **Filtri Preliminari (zero costo MTP)**:
    1.  **Filtro 1 — Data nel nome**: Estrae la data (e l'eventuale ora) dal path tramite `[GeneratedRegex]`. Se è presente l'ora, confronta il timestamp completo (`< lastSyncTime`); se è presente solo la data (es. `IMG-YYYYMMDD-WAxxxx.jpg`), confronta solo `.Date` (`< lastSyncTime.Date`) per non perdere file scattati nella stessa giornata. Se precedente → scartato silenziosamente.
    2.  **Filtro 2 — Esistenza locale (solo per file senza data nel nome)**: Se il file è già presente nell'indice locale → scartato silenziosamente, nessuna chiamata MTP.
4.  **Ciclo di Decisione per i file candidati** (solo quelli che superano i filtri): `GetFileInfo` viene chiamato qui per ottenere `LastWriteTime` e `Length`:
    1.  **Regola 1 fallback — `LastWriteTime`**: Solo per file senza data nel nome. Se `LastWriteTime` è **precedente** all'ultima sync → scartato silenziosamente. Se `LastWriteTime` è null (comportamento noto di WhatsApp/Telegram su MTP) → scaricato cautelativamente (la prossima esecuzione lo salterà per Filtro 2).
    2.  **Regola 2 — Esistenza + Dimensione**: Se il file esiste già nella destinazione con la **stessa dimensione** → skip (solo contatore, nessun output).
    3.  **Regola 3 — Sovrascrittura**: Se il file esiste ma ha **dimensione diversa** → `[OVERWRITE]`.
    4.  **Regola 4 — Download**: Se il file non esiste nella destinazione → `[DOWNLOAD]`.
5.  **Scrittura Asincrona, Atomica e Streaming File Grandi**:
    *   File `< 50 MB`: letti su `MemoryStream` pre-allocato con `file.Length` (con `Dispose()` garantito in caso di errore) e accodati su un `Channel<WriteWorkItem>` elaborato in parallelo dal consumer di scrittura.
    *   File `>= 50 MB`: scaricati direttamente su file `.tmp` su disco (buffer 128 KB), evitando allocazioni in RAM/LOH.
    *   Tutti i file vengono finalizzati in modo atomico (`File.Move` con overwrite) e i contatori/log di `SyncResult` vengono aggiornati in modo thread-safe solo a scrittura riuscita.
    *   In chiusura o su disconnessione USB, il blocco `finally` chiude il channel e attende il flush completo dei file già scaricati.
6.  **Impostazione Metadati**: Poiché i file vengono copiati bit per bit senza ricodifica, tutti i metadati originali (GPS, modello fotocamera, orientamento, ecc.) restano intatti se presenti sul file sorgente *(le immagini ricevute tramite WhatsApp/Telegram possono esserne prive già all'origine)*. Dopo la finalizzazione, `MediaMetadataHelper` legge in sola lettura la data di scatto reale dai metadati EXIF (`TagDateTimeOriginal` / `TagDateTimeDigitized` / `IFD0`) o QuickTime (`TagCreated`) tramite `MetadataExtractor`. Se assente, usa la data estratta dal nome del file come fallback per impostare `CreationTime` e `LastWriteTime`.
7.  **Salvataggio Stato per Cartella**: Al termine di ogni cartella, se non si sono verificati errori (`folderErrors == 0`), il suo checkpoint in `LastSyncByFolder` viene salvato subito in `sync_state.json` con il timestamp di inizio sync (`syncStartTime` UTC). Le cartelle con errori mantengono il timestamp precedente; in caso di disconnessione USB le cartelle già completate restano salvate.

### Estrazione Data dal Nome File

Il metodo `GetTimeFromFileName` supporta i formati più comuni:

*   `IMG_20231027_123000.jpg` → data `2023-10-27`, ora `12:30:00`
*   `IMG-20231027-WA0004.jpg` → data `2023-10-27`, nessuna ora (WhatsApp)
*   `VID-20231027-WA0004.mp4` → data `2023-10-27`, nessuna ora (WhatsApp)
*   File Telegram con nome numerico → nessuna data, usa `LastWriteTime`

Il regex valida anno (`20xx`), mese (`01-12`) e giorno (`01-31`) prima del parsing. L'ora viene cercata come sequenza di 6 cifre consecutive dopo la data.

### Gestione del Fuso Orario

Tutti i `DateTime` sono normalizzati a UTC:
*   Il timestamp letto da `sync_state.json` viene forzato a `DateTimeKind.Utc` dopo la deserializzazione.
*   Le date estratte dai nomi file usano `DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal`.
*   Il `LastWriteTime` di `MediaFileInfo` (sempre `Unspecified`) viene convertito con `DateTime.SpecifyKind(..., DateTimeKind.Utc)`.

## Struttura del Progetto

*   `Program.cs`: Punto di ingresso `async`. Orchestra il flusso: carica config, legge stato, connette dispositivo, avvia sync, salva stato.
*   `FileSynchronizer.cs`: Cuore del programma. Scansione cartelle, algoritmo di decisione a 4 regole, pipeline asincrona di scrittura.
*   `MediaMetadataHelper.cs`: Lettura della data di scatto originale da metadati EXIF/QuickTime tramite `MetadataExtractor`.
*   `ConfigWizard.cs`: Wizard console guidato per creare `config.json` al primo avvio.
*   `ConfigurationLoader.cs`: Lettura e parsing di `config.json`.
*   `StateManager.cs`: Lettura e scrittura di `sync_state.json` con normalizzazione UTC.
*   `DeviceConnector.cs`: Ricerca e connessione al dispositivo Android via MTP.
*   `SansCloud.svg`, `SansCloud-icon.svg`, `SansCloud.ico`: Banner del repository e icona dell'eseguibile Windows.
*   `AppConfig.cs`, `SyncState.cs`, `SyncResult.cs`: DTO per configurazione, stato e risultati.
*   `config.json`: File di configurazione utente (non versionato).
*   `sync_state.json`: Stato generato automaticamente con l'ultimo timestamp UTC di sync.

## Guida Rapida

### 1. Prerequisiti

*   .NET SDK 10 (`net10.0-windows`).
*   PC Windows.
*   Dispositivo Android collegato via USB in modalità "Trasferimento di file" (MTP).

### 2. Configurazione

Apri `config.json` e imposta:

*   `DeviceName`: nome esatto del dispositivo come appare in Esplora File.
*   `BaseDestinationPath`: cartella di destinazione sul PC.
*   `DeviceRootPath`: percorso radice del dispositivo (es. `\Memoria interna condivisa`).
*   `ImportantFolders`: array di percorsi assoluti sul dispositivo da sincronizzare.

### 3. Prima Esecuzione

Se `config.json` non esiste, l'app avvia automaticamente il **wizard console** per rilevare il dispositivo MTP e salvare `config.json`. In alternativa puoi copiare `config.example.json` in `config.json` e compilarlo a mano.

Per impostare manualmente la data di partenza di una cartella specifica in `sync_state.json`:

```json
{
  "LastSyncByFolder": {
    "\\Memoria interna condivisa\\DCIM\\Camera": "2024-01-01T00:00:00Z"
  }
}
```

### 4. Esecuzione

```bash
dotnet run
```

### 5. Creazione eseguibile Windows standalone (`.exe`)

```bash
dotnet publish -p:PublishProfile=win-x64
```

L'eseguibile singolo self-contained viene generato in `bin\Release\net10.0-windows\win-x64\publish\`.

### 6. Note Operative

*   Se `sync_state.json` non esiste (o una cartella non è ancora presente in `LastSyncByFolder`), quella cartella parte da zero (`DateTime.MinValue`).
*   I file WhatsApp/Telegram con `LastWriteTime` null e senza data nel nome vengono sempre scaricati; dalla seconda esecuzione vengono saltati per Filtro 2.
*   Il checkpoint salvato per ogni cartella è il timestamp di **inizio** della sync, aggiornato **solo se quella cartella termina senza errori**.
*   I file con data nel nome precedente al checkpoint della cartella vengono scartati silenziosamente senza chiamate MTP aggiuntive.
