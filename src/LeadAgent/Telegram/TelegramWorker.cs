using System.Net;
using LeadAgent.Agent;
using LeadAgent.Leads;

namespace LeadAgent.Telegram;

/// <summary>Кому слать горячие заявки. Хозяин подтверждает себя кодом из консоли.</summary>
public sealed class OwnerRegistry
{
    private readonly string _path, _code;
    public long? ChatId { get; private set; }
    public string? Language { get; private set; }

    public OwnerRegistry(string path, string code)
    {
        (_path, _code) = (path, code);
        var saved = File.Exists(path) ? File.ReadAllText(path).Split(';') : [];
        if (saved.Length == 0 || !long.TryParse(saved[0], out var id)) return;
        ChatId = id;
        Language = saved.ElementAtOrDefault(1);
    }

    public bool TryRegister(long chatId, string? language, string entered)
    {
        if (entered.Trim() != _code) return false;
        File.WriteAllText(_path, $"{chatId};{language}");
        (ChatId, Language) = (chatId, language);
        return true;
    }
}

public sealed class TelegramWorker(ITelegramClient telegram, LeadAgentService agent,
    OwnerRegistry owner, ILogger<TelegramWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        long offset = 0;
        var connected = false;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (!connected)
                {
                    log.LogInformation("Бот на связи: https://t.me/{Bot}", await telegram.GetBotNameAsync(ct));
                    connected = true;
                }
                foreach (var update in await telegram.GetUpdatesAsync(offset, ct))
                {
                    offset = update.Id + 1;
                    await HandleSafelyAsync(update, ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception e)
            {
                log.LogWarning("Нет связи с Telegram: {Reason}", Reason(e));
                await Task.Delay(TimeSpan.FromSeconds(5), ct).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    // Ошибка в одном чате не должна остановить остальные.
    public async Task HandleSafelyAsync(TelegramUpdate update, CancellationToken ct)
    {
        if (update.ChatId == 0) return;
        try { await HandleAsync(update, ct); }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            log.LogError("Сообщение {Id} не обработано: {Reason}", update.Id, Reason(e));
        }
    }

    private async Task HandleAsync(TelegramUpdate update, CancellationToken ct)
    {
        var say = Texts.For(update.Language);
        if (string.IsNullOrWhiteSpace(update.Text))
        {
            await telegram.SendAsync(update.ChatId, say.OnlyText, ct);
            return;
        }
        if (update.Text.StartsWith("/owner", StringComparison.Ordinal))
        {
            var ok = owner.TryRegister(update.ChatId, update.Language, update.Text["/owner".Length..]);
            await telegram.SendAsync(update.ChatId, ok ? say.OwnerOk : say.OwnerWrong, ct);
            return;
        }

        // «Печатает…» показываем параллельно, чтобы не задерживать ответ.
        var typing = ShowTypingAsync(update.ChatId, ct);
        var reply = await agent.HandleAsync(
            new(update.ChatId, update.MessageId, update.Username, update.Text, update.Language), ct);
        await typing;
        await telegram.SendAsync(update.ChatId, reply.Text, ct);

        if (reply.NewLead is { Score: LeadScore.Hot } lead && owner.ChatId is { } ownerChat)
            await telegram.SendAsync(ownerChat, Texts.For(owner.Language).HotLead(lead), ct);
    }

    private async Task ShowTypingAsync(long chatId, CancellationToken ct)
    {
        try { await telegram.ShowTypingAsync(chatId, ct); }
        catch (HttpRequestException) { } // без «печатает…» можно и обойтись
    }

    private static string Reason(Exception e) => e is HttpRequestException { StatusCode: HttpStatusCode.Unauthorized }
        ? "Telegram не принял токен бота, проверь его"
        : e is HttpRequestException { StatusCode: HttpStatusCode.Conflict }
            ? "бот уже запущен в другом окне"
            : e is HttpRequestException { StatusCode: not null } ? e.Message : e.GetType().Name;
}
