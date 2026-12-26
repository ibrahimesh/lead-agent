using System.Text.Json.Nodes;
using LeadAgent.Agent;
using LeadAgent.Leads;
using LeadAgent.Telegram;

namespace LeadAgent.Tests;

/// <summary>Вместо Gemini: отвечает по сценарию, интернет не нужен.</summary>
sealed class FakeModel(params object[] script) : IModel
{
    private int _next;
    public List<IReadOnlyList<JsonObject>> Calls { get; } = [];

    public Task<ModelTurn> NextAsync(IReadOnlyList<JsonObject> history, CancellationToken ct)
    {
        Calls.Add([.. history]);
        return script[Math.Min(_next++, script.Length - 1)] switch
        {
            ModelTurn turn => Task.FromResult(turn),
            Exception e => Task.FromException<ModelTurn>(e),
            _ => throw new InvalidOperationException()
        };
    }

    public static ModelTurn Ask(string text) => Turn(Prompt.AskClient, new() { ["text"] = text });

    public static ModelTurn Save(string contact = "+994 70 111 22 33", string budget = "1500 $",
        string deadline = "две недели", string score = "hot") => Turn(Prompt.SaveLead, new()
        {
            ["need"] = "Сайт для кафе", ["budget"] = budget, ["deadline"] = deadline,
            ["contact"] = contact, ["score"] = score, ["reason"] = "Всё ясно", ["goodbye"] = "Спасибо!"
        });

    private static ModelTurn Turn(string tool, JsonObject args) =>
        new(new JsonObject { ["role"] = "model", ["thoughtSignature"] = "sig" }, tool, args, "call-1");
}

sealed class MemoryStore : ILeadStore
{
    public Dictionary<string, Lead> Leads { get; } = [];
    public Task<bool> AddAsync(Lead lead, CancellationToken ct) => Task.FromResult(Leads.TryAdd(lead.Key, lead));
    public IReadOnlyList<Lead> GetAll() => [.. Leads.Values];
}

sealed class FakeTelegram : ITelegramClient
{
    public List<(long Chat, string Text)> Sent { get; } = [];
    public Task<string> GetBotNameAsync(CancellationToken ct) => Task.FromResult("bot");
    public Task<IReadOnlyList<TelegramUpdate>> GetUpdatesAsync(long offset, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<TelegramUpdate>>([]);
    public Task SendAsync(long chatId, string text, CancellationToken ct)
    {
        Sent.Add((chatId, text));
        return Task.CompletedTask;
    }
    public Task ShowTypingAsync(long chatId, CancellationToken ct) => Task.CompletedTask;
}
