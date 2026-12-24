using System;
using MediaDevices;
using System.IO;
using System.Linq;
using System.Text.Json;

internal class Program
{
    private static async Task Main(string[] args)
    {
        AppConfig? config = ConfigurationLoader.Load("config.json");
        if (config == null) return;

        DateTime lasttime = StateManager.ReadState("sync_state.json");
        DateTime syncStartTime = DateTime.UtcNow;

        var device = DeviceConnector.FindDevice(config.DeviceName);
        if (device == null) return;

        using (device)
        {
            device.Connect();
            Console.WriteLine($"[INFO] Connesso a: {device.FriendlyName}");

            var synchronizer = new FileSynchronizer(config, device);
            var syncResult = await synchronizer.Run(lasttime);

            Console.WriteLine("\n--- Riepilogo Sincronizzazione ---");
            Console.WriteLine($"File scaricati:   {syncResult.DownloadedCount}");
            Console.WriteLine($"File sovrascritti:{syncResult.OverwriteCount}");
            Console.WriteLine($"File saltati:     {syncResult.SkippedCount}");
            Console.WriteLine($"Errori:           {syncResult.ErrorCount}");
            Console.WriteLine("------------------------------------");

            if (syncResult.ErrorCount > 0)
                Console.WriteLine("[WARN] Esecuzione con errori. Timestamp NON aggiornato.");
            else
                StateManager.WriteState("sync_state.json", syncStartTime);

            Console.WriteLine("[INFO] Disconnesso dal dispositivo.");
        }
    }
}
