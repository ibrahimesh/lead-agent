using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace LeadAgent.Telegram;

public sealed record TelegramUpdate(long Id, long ChatId, long MessageId, string? Username, string? Text,
    string? Language = null);

public interface ITelegramClient
{
    Task<string> GetBotNameAsync(CancellationToken ct);
    Task<IReadOnlyList<TelegramUpdate>> GetUpdatesAsync(long offset, CancellationToken ct);
    Task SendAsync(long chatId, string text, CancellationToken ct);
    Task ShowTypingAsync(long chatId, CancellationToken ct);
}

/// <summary>Сам спрашивает у Telegram новые сообщения, поэтому не нужен сервер с открытым адресом.</summary>
public sealed class TelegramClient(HttpClient http, string token, string? language = null) : ITelegramClient
{
    public async Task<string> GetBotNameAsync(CancellationToken ct) =>
        (await CallAsync("getMe", [], ct))?["username"]?.GetValue<string>() ?? "";

    public async Task<IReadOnlyList<TelegramUpdate>> GetUpdatesAsync(long offset, CancellationToken ct)
    {
        var result = await CallAsync("getUpdates", new JsonObject
        {
            ["offset"] = offset,
            ["timeout"] = 25,
            ["allowed_updates"] = new JsonArray("message")
        }, ct) as JsonArray ?? [];

        return [.. result.OfType<JsonObject>().Select(Read)];
    }

    public Task SendAsync(long chatId, string text, CancellationToken ct) =>
        CallAsync("sendMessage", new JsonObject
        {
            ["chat_id"] = chatId,
            ["text"] = text.Length <= 4000 ? text : text[..4000]
        }, ct);

    public Task ShowTypingAsync(long chatId, CancellationToken ct) =>
        CallAsync("sendChatAction", new JsonObject { ["chat_id"] = chatId, ["action"] = "typing" }, ct);

    // ChatId = 0 значит «пропустить»: группы и служебные события агенту не нужны.
    private TelegramUpdate Read(JsonObject update)
    {
        var id = update["update_id"]!.GetValue<long>();
        var message = update["message"];
        if (message?["chat"]?["type"]?.GetValue<string>() != "private")
            return new(id, 0, 0, null, null);
        return new(id, message["chat"]!["id"]!.GetValue<long>(), message["message_id"]!.GetValue<long>(),
            message["from"]?["username"]?.GetValue<string>(), message["text"]?.GetValue<string>(),
            language ?? message["from"]?["language_code"]?.GetValue<string>());
    }

    private async Task<JsonNode?> CallAsync(string method, JsonObject body, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync(
            $"https://api.telegram.org/bot{token}/{method}", body, ct);
        // Адрес с токеном в текст ошибки не попадает.
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Telegram, {method}: код {(int)response.StatusCode}",
                null, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonObject>(ct))?["result"];
    }
}
