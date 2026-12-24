using System;
using System.IO;
using System.Text.Json;

public static class StateManager
{
    public static DateTime ReadState(string filePath)
    {
        try
        {
            if (File.Exists(filePath))
            {
                string jsonStateString = File.ReadAllText(filePath);
                var state = JsonSerializer.Deserialize<SyncState>(jsonStateString);
                if (state != null)
                {
                    DateTime ts = state.LastSyncTimestamp.Kind == DateTimeKind.Unspecified
                        ? DateTime.SpecifyKind(state.LastSyncTimestamp, DateTimeKind.Utc)
                        : state.LastSyncTimestamp.ToUniversalTime();
                    Console.WriteLine($"[INFO] Ultima sincronizzazione: {ts.ToLocalTime()}. Ricerca file più recenti.");
                    return ts;
                }
                else
                {
                    Console.WriteLine("[WARN] Il file di stato era corrotto. Ricerca di tutti i file.");
                    return DateTime.MinValue;
                }
            }
            else
            {
                Console.WriteLine("[INFO] Nessuna sincronizzazione precedente trovata. Ricerca di tutti i file.");
                return DateTime.MinValue;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[WARN] Impossibile leggere lo stato di sincronizzazione. Verranno cercati tutti i file. Errore: {ex.Message}");
            return DateTime.MinValue;
        }
    }

    public static void WriteState(string filePath, DateTime syncStartTime)
    {
        try
        {
            var newState = new SyncState { LastSyncTimestamp = syncStartTime };
            string jsonString = JsonSerializer.Serialize(newState, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(filePath, jsonString);
            Console.WriteLine($"[INFO] Sincronizzazione completata. Timestamp aggiornato a: {syncStartTime.ToLocalTime()}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[FATAL] Impossibile salvare il nuovo stato di sincronizzazione. La prossima esecuzione potrebbe riscaricare dei file. Errore: {ex.Message}");
        }
    }
}
