using MediaDevices;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

public static class ConfigWizard
{
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    public static AppConfig? Run(string configPath)
    {
        Console.WriteLine("=== Configurazione iniziale (wizard) ===");
        Console.WriteLine($"Il file '{configPath}' non è stato trovato. Verrà creato ora.\n");

        string deviceName = SelectDeviceName();
        if (string.IsNullOrWhiteSpace(deviceName))
        {
            Console.WriteLine("[FATAL] Nome dispositivo non valido. Configurazione annullata.");
            return null;
        }

        Console.Write("\nCartella locale di destinazione (es. D:\\Backup\\Android): ");
        string? destinationPath = Console.ReadLine()?.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(destinationPath))
        {
            Console.WriteLine("[FATAL] Percorso di destinazione non valido. Configurazione annullata.");
            return null;
        }

        const string defaultRoot = "\\Memoria interna condivisa\\";
        Console.Write($"Percorso radice sul dispositivo [{defaultRoot}]: ");
        string? deviceRoot = Console.ReadLine()?.Trim();
        if (string.IsNullOrWhiteSpace(deviceRoot))
            deviceRoot = defaultRoot;

        Console.WriteLine("\nInserisci le cartelle del dispositivo da sincronizzare (una per riga).");
        Console.WriteLine("Premi INVIO su una riga vuota per terminare.");
        Console.WriteLine($"Esempio: {deviceRoot.TrimEnd('\\')}\\DCIM\\Camera");

        var folders = new List<string>();
        while (true)
        {
            Console.Write($"Cartella {folders.Count + 1}: ");
            string? folder = Console.ReadLine()?.Trim();
            if (string.IsNullOrEmpty(folder))
                break;

            folders.Add(folder);
        }

        if (folders.Count == 0)
        {
            string defaultCamera = $"{deviceRoot.TrimEnd('\\')}\\DCIM\\Camera";
            Console.WriteLine($"[INFO] Nessuna cartella inserita: aggiungo predefinita '{defaultCamera}'.");
            folders.Add(defaultCamera);
        }

        var config = new AppConfig
        {
            DeviceName = deviceName,
            BaseDestinationPath = destinationPath,
            DeviceRootPath = deviceRoot,
            ImportantFolders = folders.ToArray()
        };

        try
        {
            string json = JsonSerializer.Serialize(config, WriteOptions);
            File.WriteAllText(configPath, json);
            Console.WriteLine($"\n[INFO] Configurazione salvata in '{configPath}'.\n");
            return config;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[FATAL] Impossibile salvare '{configPath}': {ex.Message}");
            return null;
        }
    }

    private static string SelectDeviceName()
    {
        List<MediaDevice> devices;
        try
        {
            devices = MediaDevice.GetDevices().ToList();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[WARN] Impossibile rilevare i dispositivi MTP: {ex.Message}");
            devices = new List<MediaDevice>();
        }

        if (devices.Count > 0)
        {
            Console.WriteLine("Dispositivi MTP rilevati:");
            for (int i = 0; i < devices.Count; i++)
            {
                Console.WriteLine($"  [{i + 1}] {devices[i].FriendlyName}");
            }

            Console.Write($"Scegli il numero del dispositivo (1-{devices.Count}) o scrivi un nome manuale: ");
            string? input = Console.ReadLine()?.Trim();
            if (int.TryParse(input, out int choice) && choice >= 1 && choice <= devices.Count)
                return devices[choice - 1].FriendlyName;

            if (!string.IsNullOrWhiteSpace(input))
                return input;
        }
        else
        {
            Console.WriteLine("Nessun dispositivo MTP rilevato al momento.");
            Console.Write("Inserisci il nome esatto del dispositivo (come appare in Esplora File): ");
            return Console.ReadLine()?.Trim() ?? string.Empty;
        }

        return string.Empty;
    }
}
