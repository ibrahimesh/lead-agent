using System.Text.Json.Nodes;
using LeadAgent.Leads;

namespace LeadAgent.Agent;

public sealed record ClientMessage(long ChatId, long MessageId, string? Username, string Text,
    string? Language = null);
public sealed record AgentReply(string Text, Lead? NewLead = null);

/// <summary>
/// Сам агент. На каждое сообщение: ИИ выбирает действие, код его проверяет,
/// и если ИИ ошибся, возвращает ему ошибку и просит исправить.
/// </summary>
public sealed class LeadAgentService(IModel model, ILeadStore store, TimeProvider time,
    ILogger<LeadAgentService> log)
{
    public const int MaxSteps = 3;            // попыток ИИ на одно сообщение
    public const int MaxClientMessages = 20;  // чтобы один человек не съел весь лимит
    public const int MaxTextLength = 1000;
    private const string WrongLanguage = "Wrong language. Write everything in the language of the client's last message.";


    private sealed class Conversation(string key)
    {
        public string Key { get; } = key;
        public List<JsonObject> History { get; } = [];
        public List<string> ClientTexts { get; } = [];
        public bool Finished { get; set; }
    }

    private readonly Dictionary<long, Conversation> _conversations = [];

    public async Task<AgentReply> HandleAsync(ClientMessage message, CancellationToken ct)
    {
        var text = message.Text.Trim();
        var say = Texts.For(message.Language);
        if (text is "/start" or "/new")
        {
            _conversations.Remove(message.ChatId);
            return new(say.Hello);
        }

        if (!_conversations.TryGetValue(message.ChatId, out var talk))
            _conversations[message.ChatId] = talk = new($"{message.ChatId}:{message.MessageId}");
        if (talk.Finished) return new(say.Done);
        if (talk.ClientTexts.Count >= MaxClientMessages) return new(say.TooLong);

        if (text.Length > MaxTextLength) text = text[..MaxTextLength];
        talk.ClientTexts.Add(text);
        talk.History.Add(UserText(talk.History.Count == 0 && message.Username is { } name
            ? $"[Client's Telegram: @{name}]\n{text}" : text));

        // Работаем на копии: если ИИ упадёт посередине, разговор останется целым.
        var history = new List<JsonObject>(talk.History);
        try
        {
            for (var step = 0; step < MaxSteps; step++)
            {
                var turn = await model.NextAsync(history, ct);
                history.Add(turn.Raw);
                var (reply, error) = await RunToolAsync(turn, talk, message, ct);
                history.Add(ToolResult(turn, error ?? "ok"));

                if (reply is not null)
                {
                    talk.History.Clear();
                    talk.History.AddRange(history);
                    return reply;
                }
                log.LogInformation("ИИ ошибся, прошу исправить: {Error}", error);
            }
        }
        catch (ModelUnavailableException e)
        {
            log.LogWarning("{Reason}", e.Message);
            return new(say.Busy);
        }
        return new(say.Clarify);
    }

    private async Task<(AgentReply? Reply, string? Error)> RunToolAsync(
        ModelTurn turn, Conversation talk, ClientMessage message, CancellationToken ct)
    {
        string? Arg(string name) => turn.Args[name] is JsonValue v ? v.ToString() : null;

        switch (turn.Tool)
        {
            case Prompt.AskClient:
                if (string.IsNullOrWhiteSpace(Arg("text"))) return (null, "The text is empty.");
                return ReplyLanguage.Matches(message.Text, Arg("text"))
                    ? (new AgentReply(Arg("text")!), null)
                    : (null, WrongLanguage);

            case Prompt.SaveLead:
                if (!ReplyLanguage.Matches(message.Text, Arg("goodbye"), Arg("reason"), Arg("need")))
                    return (null, WrongLanguage);
                var draft = new LeadDraft(Arg("name"), Arg("need"), Arg("budget"), Arg("deadline"),
                    Arg("contact"), Arg("score"), Arg("reason"));
                var (lead, error) = LeadValidator.Validate(
                    draft, talk.ClientTexts, message.Username, talk.Key, time.GetUtcNow());
                if (lead is null) return (null, error);

                var isNew = await store.AddAsync(lead, ct);
                talk.Finished = true;
                var goodbye = Arg("goodbye");
                return (new AgentReply(
                    string.IsNullOrWhiteSpace(goodbye) ? Texts.For(message.Language).Thanks : goodbye,
                    isNew ? lead : null), null);

            default:
                return (null, $"There is no tool {turn.Tool}.");
        }
    }

    private static JsonObject UserText(string text) => new()
    {
        ["role"] = "user",
        ["parts"] = new JsonArray(new JsonObject { ["text"] = text })
    };

    private static JsonObject ToolResult(ModelTurn turn, string result)
    {
        var response = new JsonObject
        {
            ["name"] = turn.Tool,
            ["response"] = new JsonObject { ["result"] = result }
        };
        if (turn.CallId is not null) response["id"] = turn.CallId;
        return new JsonObject
        {
            ["role"] = "user",
            ["parts"] = new JsonArray(new JsonObject { ["functionResponse"] = response })
        };
    }
}
