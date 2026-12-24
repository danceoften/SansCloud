using System;
using MediaDevices;
using System.IO;
using System.Linq;
using System.Text.Json;

internal class Program
{
    private const string ConfigFilePath = "config.json";
    private const string StateFilePath = "sync_state.json";

    private static async Task Main(string[] args)
    {
        AppConfig? config = File.Exists(ConfigFilePath)
            ? ConfigurationLoader.Load(ConfigFilePath)
            : ConfigWizard.Run(ConfigFilePath);
        if (config == null) return;

        SyncState syncState = StateManager.ReadState(StateFilePath);
        DateTime syncStartTime = DateTime.UtcNow;

        var device = DeviceConnector.FindDevice(config.DeviceName);
        if (device == null) return;

        using (device)
        {
            device.Connect();
            Console.WriteLine($"[INFO] Connesso a: {device.FriendlyName}");

            var synchronizer = new FileSynchronizer(config, device);
            var syncResult = await synchronizer.Run(syncState, StateFilePath, syncStartTime);

            Console.WriteLine("\n--- Riepilogo Sincronizzazione ---");
            Console.WriteLine($"File scaricati:   {syncResult.DownloadedCount}");
            Console.WriteLine($"File sovrascritti:{syncResult.OverwriteCount}");
            Console.WriteLine($"File saltati:     {syncResult.SkippedCount}");
            Console.WriteLine($"Errori:           {syncResult.ErrorCount}");
            Console.WriteLine("------------------------------------");

            if (syncResult.ErrorCount > 0)
                Console.WriteLine("[WARN] Esecuzione completata con errori: i checkpoint delle cartelle in errore non sono stati aggiornati.");

            Console.WriteLine("[INFO] Disconnesso dal dispositivo.");
        }
    }
}
