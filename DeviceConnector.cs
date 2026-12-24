using System;
using System.Linq;
using MediaDevices;

public static class DeviceConnector
{
    public static MediaDevice? FindDevice(string deviceName)
    {
        try
        {
            var device = MediaDevice.GetDevices().FirstOrDefault(d => d.FriendlyName == deviceName);
            if (device == null)
            {
                Console.WriteLine($"[FATAL] Dispositivo non trovato: '{deviceName}'. Assicurarsi che sia connesso e visibile.");
                return null;
            }
            Console.WriteLine($"[INFO] Dispositivo trovato: {device.FriendlyName}");
            return device;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[FATAL] Errore durante la ricerca dei dispositivi. Errore: {ex.Message}");
            return null;
        }
    }
}
