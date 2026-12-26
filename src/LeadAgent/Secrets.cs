using System.Text;
using System.Text.Json;

namespace LeadAgent;

/// <summary>
/// Токен и ключ. Лежат в личной папке пользователя, а не в проекте, поэтому на GitHub не попадут.
/// При первом запуске программа просит их вставить и вместо символов показывает звёздочки.
/// </summary>
public sealed record Secrets(string TelegramToken, string GeminiKey)
{
    public static string Folder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LeadAgent");

    public static Secrets Load()
    {
        var token = Environment.GetEnvironmentVariable("TELEGRAM_TOKEN");
        var key = Environment.GetEnvironmentVariable("GEMINI_KEY");
        if (!string.IsNullOrEmpty(token) && !string.IsNullOrEmpty(key)) return new(token, key);

        var file = Path.Combine(Folder, "secrets.json");
        if (File.Exists(file)) return JsonSerializer.Deserialize<Secrets>(File.ReadAllText(file))!;

        Console.WriteLine("\nПервый запуск. Вставь два ключа: правая кнопка мыши или Ctrl+V, потом Enter.\n");
        var secrets = new Secrets(Ask("Токен бота от BotFather: "), Ask("Ключ Gemini из AI Studio: "));
        Directory.CreateDirectory(Folder);
        File.WriteAllText(file, JsonSerializer.Serialize(secrets));
        Console.WriteLine($"\nСохранил в {file}\nЧтобы поменять ключи, удали этот файл.\n");
        return secrets;
    }

    private static string Ask(string question)
    {
        while (true)
        {
            Console.Write(question);
            var text = new StringBuilder();
            for (var k = Console.ReadKey(true); k.Key != ConsoleKey.Enter; k = Console.ReadKey(true))
            {
                if (k.Key == ConsoleKey.Backspace)
                {
                    if (text.Length > 0) { text.Length--; Console.Write("\b \b"); }
                }
                else if (!char.IsControl(k.KeyChar)) { text.Append(k.KeyChar); Console.Write('*'); }
            }
            Console.WriteLine();
            var value = text.ToString().Trim();
            if (value.Length >= 20) return value;
            Console.WriteLine("Слишком коротко, вставь ещё раз.");
        }
    }
}
