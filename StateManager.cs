using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

public static class StateManager
{
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    public static SyncState ReadState(string filePath)
    {
        try
        {
            if (!File.Exists(filePath))
            {
                Console.WriteLine("[INFO] Nessuno stato precedente trovato. Le cartelle partiranno da zero.");
                return new SyncState();
            }

            string jsonStateString = File.ReadAllText(filePath);
            var raw = JsonSerializer.Deserialize<SyncState>(jsonStateString);
            if (raw?.LastSyncByFolder == null)
            {
                Console.WriteLine("[WARN] Il file di stato è vuoto o non valido. Le cartelle partiranno da zero.");
                return new SyncState();
            }

            var normalized = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            foreach (var (folder, value) in raw.LastSyncByFolder)
            {
                DateTime utc = value.Kind == DateTimeKind.Unspecified
                    ? DateTime.SpecifyKind(value, DateTimeKind.Utc)
                    : value.ToUniversalTime();
                normalized[folder] = utc;
            }

            Console.WriteLine($"[INFO] Stato caricato: {normalized.Count} cartelle tracciate.");
            return new SyncState { LastSyncByFolder = normalized };
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[WARN] Impossibile leggere lo stato di sincronizzazione. Le cartelle partiranno da zero. Errore: {ex.Message}");
            return new SyncState();
        }
    }

    public static DateTime GetFolderLastSync(SyncState state, string folder)
    {
        if (state.LastSyncByFolder.TryGetValue(folder, out DateTime ts))
            return ts;

        return DateTime.MinValue;
    }

    public static void WriteState(string filePath, SyncState state)
    {
        try
        {
            string jsonString = JsonSerializer.Serialize(state, WriteOptions);
            File.WriteAllText(filePath, jsonString);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[FATAL] Impossibile salvare lo stato di sincronizzazione. La prossima esecuzione potrebbe riscaricare dei file. Errore: {ex.Message}");
        }
    }
}
