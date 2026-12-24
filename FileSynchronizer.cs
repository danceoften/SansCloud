using MediaDevices;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

public partial class FileSynchronizer
{
    private const long DirectToDiskThresholdBytes = 50L * 1024 * 1024; // 50 MB: streaming diretto su disco
    private const int WriteChannelCapacity = 16;
    private const int DiskBufferSize = 128 * 1024; // 128 KB

    private static readonly object ConsoleLock = new();

    private readonly AppConfig _config;
    private readonly MediaDevice _device;
    private readonly HashSet<string> _createdDirs = new(StringComparer.OrdinalIgnoreCase);

    public FileSynchronizer(AppConfig config, MediaDevice device)
    {
        _config = config;
        _device = device;
    }

    public async Task<SyncResult> Run(SyncState syncState, string stateFilePath, DateTime syncStartTime)
    {
        var result = new SyncResult();
        string baseDestinationPath = _config.BaseDestinationPath;
        // Normalizza: rimuove eventuale slash finale per rendere Substring deterministico
        string deviceRootPath = _config.DeviceRootPath.TrimEnd('\\');

        foreach (var folder in _config.ImportantFolders)
        {
            DateTime folderLastSync = StateManager.GetFolderLastSync(syncState, folder);
            string label = folderLastSync == DateTime.MinValue
                ? "da zero (nuova cartella)"
                : $"da {folderLastSync.ToLocalTime()}";
            Console.WriteLine($"\n--- Scansione cartella: {folder} ({label}) ---");

            var channel = Channel.CreateBounded<WriteWorkItem>(new BoundedChannelOptions(WriteChannelCapacity)
            {
                SingleWriter = true,
                SingleReader = true,
                FullMode = BoundedChannelFullMode.Wait
            });

            int folderErrors = 0;
            bool deviceDisconnected = false;

            Task writerTask = ProcessWriteChannelAsync(channel.Reader, result, () => Interlocked.Increment(ref folderErrors));

            try
            {
                string localFolderPath = GetDestinationPath(folder, deviceRootPath, baseDestinationPath);
                Dictionary<string, long> localFiles = BuildLocalFileIndex(localFolderPath);

                // Enumera solo path stringa: nessun metadato MTP, massima velocità
                var filePaths = _device.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories);

                foreach (var filePath in filePaths)
                {
                    string relativePath = string.Empty;
                    try
                    {
                        // Salta path invalidi (es. directory restituite come file da MTP dopo disconnessione)
                        if (string.IsNullOrEmpty(Path.GetFileName(filePath)))
                            continue;

                        relativePath = GetRelativePath(filePath, deviceRootPath);
                        string destinationFilePath = Path.Combine(baseDestinationPath, relativePath);

                        // FILTRO 1 (solo nome, zero MTP): se la data nel nome ha ora confronta timestamp completo,
                        // altrimenti confronta solo .Date per non perdere file con sola data (es. IMG-YYYYMMDD-WAxxxx)
                        var parsedNameTime = GetTimeFromFileName(filePath);
                        if (parsedNameTime.HasValue)
                        {
                            bool isOlder = parsedNameTime.Value.HasTime
                                ? parsedNameTime.Value.Time < folderLastSync
                                : parsedNameTime.Value.Time.Date < folderLastSync.Date;
                            if (isOlder)
                                continue;
                        }

                        // FILTRO 2 (indice locale in memoria): file già presente senza data nel nome → scarta silenziosamente
                        bool existsLocally = localFiles.TryGetValue(destinationFilePath, out long localLength);
                        if (!parsedNameTime.HasValue && existsLocally)
                            continue;

                        // Da qui in poi serve GetFileInfo: recupera metadati MTP solo per i file candidati
                        var file = _device.GetFileInfo(filePath);

                        // REGOLA 1 fallback: nessuna data nel nome → usa LastWriteTime
                        if (!parsedNameTime.HasValue && file.LastWriteTime.HasValue)
                        {
                            DateTime lwt = DateTime.SpecifyKind(file.LastWriteTime.Value, DateTimeKind.Utc);
                            if (lwt < folderLastSync)
                                continue;
                        }

                        long remoteLength = (long)file.Length;
                        bool isOverwrite = existsLocally;

                        // REGOLA 2: file esiste con stessa dimensione → skip
                        if (isOverwrite && localLength == remoteLength)
                        {
                            result.IncrementSkipped();
                            continue;
                        }

                        DateTime? targetTime = parsedNameTime?.Time;

                        // File grandi (>= 50 MB): streaming diretto su file temporaneo senza passare per la RAM
                        if (remoteLength >= DirectToDiskThresholdBytes)
                        {
                            DownloadDirectlyToDisk(filePath, destinationFilePath, targetTime);
                            if (isOverwrite)
                            {
                                WriteColored($"[OVERWRITE] {relativePath}", ConsoleColor.Yellow);
                                result.IncrementOverwrite();
                            }
                            else
                            {
                                WriteColored($"[DOWNLOAD] {relativePath}", ConsoleColor.Green);
                                result.IncrementDownloaded();
                            }
                            continue;
                        }

                        // File piccoli/medi: lettura MTP pre-allocata sul thread principale (MTP non è thread-safe)
                        int initialCapacity = remoteLength > 0 && remoteLength <= int.MaxValue
                            ? (int)remoteLength
                            : 0;
                        var memoryStream = new MemoryStream(initialCapacity);
                        try
                        {
                            _device.DownloadFile(filePath, memoryStream);
                            memoryStream.Position = 0;

                            var item = new WriteWorkItem(
                                destinationFilePath,
                                relativePath,
                                memoryStream,
                                targetTime,
                                isOverwrite);

                            await channel.Writer.WriteAsync(item);
                        }
                        catch
                        {
                            memoryStream.Dispose();
                            throw;
                        }
                    }
                    catch (Exception fileEx)
                    {
                        if (IsDeviceDisconnected(fileEx))
                        {
                            WriteColored("[FATAL] Dispositivo disconnesso durante il trasferimento. Interruzione.", ConsoleColor.Red);
                            result.IncrementError();
                            Interlocked.Increment(ref folderErrors);
                            deviceDisconnected = true;
                            break;
                        }
                        WriteColored($"[ERROR] Fallimento durante la gestione del file {relativePath}. Errore: {fileEx.Message}", ConsoleColor.Red);
                        result.IncrementError();
                        Interlocked.Increment(ref folderErrors);
                    }
                }
            }
            catch (Exception ex)
            {
                if (IsDeviceDisconnected(ex))
                {
                    WriteColored("[FATAL] Dispositivo disconnesso. Interruzione.", ConsoleColor.Red);
                    result.IncrementError();
                    Interlocked.Increment(ref folderErrors);
                    deviceDisconnected = true;
                }
                else
                {
                    WriteColored($"[ERROR] Impossibile accedere alla cartella '{folder}'. Errore: {ex.Message}", ConsoleColor.Red);
                    result.IncrementError();
                    Interlocked.Increment(ref folderErrors);
                }
            }
            finally
            {
                // Flush garantito di tutti i file già scaricati per questa cartella, anche su disconnessione USB
                channel.Writer.TryComplete();
                await writerTask;
            }

            // Checkpoint per cartella: salva subito su disco se completata senza errori
            if (!deviceDisconnected && Volatile.Read(ref folderErrors) == 0)
            {
                syncState.LastSyncByFolder[folder] = syncStartTime;
                StateManager.WriteState(stateFilePath, syncState);
                Console.WriteLine($"[INFO] Checkpoint aggiornato per '{folder}': {syncStartTime.ToLocalTime()}");
            }
            else if (Volatile.Read(ref folderErrors) > 0)
            {
                WriteColored($"[WARN] Errori in '{folder}': checkpoint NON aggiornato.", ConsoleColor.Yellow);
            }

            if (deviceDisconnected)
                return result;
        }

        return result;
    }

    private async Task ProcessWriteChannelAsync(ChannelReader<WriteWorkItem> reader, SyncResult result, Action onError)
    {
        await foreach (var item in reader.ReadAllAsync())
        {
            try
            {
                WriteStreamToDiskAtomic(item.DestinationPath, item.Stream);
                ApplyFileTimestamps(item.DestinationPath, item.TargetTime);

                if (item.IsOverwrite)
                {
                    WriteColored($"[OVERWRITE] {item.RelativePath}", ConsoleColor.Yellow);
                    result.IncrementOverwrite();
                }
                else
                {
                    WriteColored($"[DOWNLOAD] {item.RelativePath}", ConsoleColor.Green);
                    result.IncrementDownloaded();
                }
            }
            catch (Exception writeEx)
            {
                WriteColored($"[ERROR] Scrittura fallita per {item.DestinationPath}: {writeEx.Message}", ConsoleColor.Red);
                result.IncrementError();
                onError();
            }
            finally
            {
                item.Stream.Dispose();
            }
        }
    }

    private void DownloadDirectlyToDisk(string deviceFilePath, string destinationPath, DateTime? targetTime)
    {
        EnsureParentDirectory(destinationPath);
        string tempPath = destinationPath + ".tmp";

        try
        {
            using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, DiskBufferSize))
            {
                _device.DownloadFile(deviceFilePath, fs);
            }

            File.Move(tempPath, destinationPath, overwrite: true);
            ApplyFileTimestamps(destinationPath, targetTime);
        }
        catch
        {
            TryDeleteFile(tempPath);
            throw;
        }
    }

    private void WriteStreamToDiskAtomic(string filePath, MemoryStream memoryStream)
    {
        EnsureParentDirectory(filePath);
        string tempPath = filePath + ".tmp";

        try
        {
            using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, DiskBufferSize))
            {
                memoryStream.CopyTo(fs, DiskBufferSize);
            }

            File.Move(tempPath, filePath, overwrite: true);
        }
        catch
        {
            TryDeleteFile(tempPath);
            throw;
        }
    }

    private void EnsureParentDirectory(string filePath)
    {
        string? dir = Path.GetDirectoryName(filePath);
        if (dir == null)
            return;

        if (_createdDirs.Add(dir))
            Directory.CreateDirectory(dir);
    }

    private static void ApplyFileTimestamps(string filePath, DateTime? fallbackTime)
    {
        // Preferisce la data di scatto EXIF/QuickTime; se assente usa la data estratta dal nome file
        DateTime? effectiveTime = MediaMetadataHelper.TryGetCaptureDate(filePath) ?? fallbackTime;
        if (!effectiveTime.HasValue)
            return;

        File.SetLastWriteTime(filePath, effectiveTime.Value);
        File.SetCreationTime(filePath, effectiveTime.Value);
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Ignora errori secondari di pulizia del file temporaneo
        }
    }

    private static string GetRelativePath(string deviceFilePath, string deviceRootPath)
    {
        string relativePath = deviceFilePath;
        if (relativePath.StartsWith(deviceRootPath, StringComparison.OrdinalIgnoreCase))
            relativePath = relativePath.Substring(deviceRootPath.Length);
        return relativePath.TrimStart('\\');
    }

    private static string GetDestinationPath(string deviceFolderPath, string deviceRootPath, string baseDestinationPath)
    {
        return Path.Combine(baseDestinationPath, GetRelativePath(deviceFolderPath, deviceRootPath));
    }

    private static Dictionary<string, long> BuildLocalFileIndex(string localFolderPath)
    {
        var index = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(localFolderPath))
            return index;

        foreach (var path in Directory.EnumerateFiles(localFolderPath, "*", SearchOption.AllDirectories))
        {
            try
            {
                index[path] = new FileInfo(path).Length;
            }
            catch
            {
                // Se un file locale non è leggibile, verrà gestito durante il ciclo principale
            }
        }

        return index;
    }

    private static bool IsDeviceDisconnected(Exception ex)
    {
        if (ex is System.Runtime.InteropServices.COMException com)
            return com.HResult == unchecked((int)0x8007001F)  // ERROR_GEN_FAILURE: disconnessione fisica
                || com.HResult == unchecked((int)0x80070141)  // ERROR_DEVICE_NOT_CONNECTED
                || com.HResult == unchecked((int)0x802A0006); // MTP_DEVICE_ERROR: stato interno corrotto
        return false;
    }

    private static (DateTime Time, bool HasTime)? GetTimeFromFileName(string filePath)
    {
        // Opera su nameWithoutExt per evitare che l'estensione sposti gli indici
        string nameWithoutExt = Path.GetFileNameWithoutExtension(filePath);

        var dateMatch = DateRegex().Match(nameWithoutExt);
        if (!dateMatch.Success)
            return null;

        string dateString = dateMatch.Groups[1].Value;
        DateTime parsedDate = DateTime.ParseExact(
            dateString,
            "yyyyMMdd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

        // Cerca HHMMSS dopo la data, tutto sullo stesso nameWithoutExt
        int searchFromIndex = dateMatch.Index + dateMatch.Length;
        if (nameWithoutExt.Length > searchFromIndex)
        {
            var timeMatch = TimeRegex().Match(nameWithoutExt.AsSpan(searchFromIndex).ToString());
            if (timeMatch.Success &&
                TimeSpan.TryParseExact(timeMatch.Groups[1].Value, "HHmmss", CultureInfo.InvariantCulture, out TimeSpan parsedTime))
            {
                return (parsedDate.Add(parsedTime), true);
            }
        }

        return (parsedDate, false);
    }

    private static void WriteColored(string message, ConsoleColor color)
    {
        lock (ConsoleLock)
        {
            Console.ForegroundColor = color;
            Console.WriteLine(message);
            Console.ResetColor();
        }
    }

    [GeneratedRegex(@"(20\d{2}(?:0[1-9]|1[0-2])(?:0[1-9]|[12]\d|3[01]))")]
    private static partial Regex DateRegex();

    [GeneratedRegex(@"(\d{6})")]
    private static partial Regex TimeRegex();

    private sealed record WriteWorkItem(
        string DestinationPath,
        string RelativePath,
        MemoryStream Stream,
        DateTime? TargetTime,
        bool IsOverwrite);
}
