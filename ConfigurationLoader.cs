using System.Text.Json;
// Classe dedicata al caricamento della configurazione
public static class ConfigurationLoader
{
    public static AppConfig? Load(string filePath)
    {
        try
        {
            if (!File.Exists(filePath))
            {
                Console.WriteLine($"Errore: File di configurazione '{filePath}' non trovato.");
                return null;
            }
            string jsonConfigString = File.ReadAllText(filePath);
            var config = JsonSerializer.Deserialize<AppConfig>(jsonConfigString);
            if (config == null)
            {
                Console.WriteLine("Errore: la configurazione non è stata caricata correttamente (il file JSON potrebbe essere vuoto o malformato).");
                return null;
            }
            return config;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Errore critico durante la lettura della configurazione: {ex.Message}");
            return null;
        }
    }
}
