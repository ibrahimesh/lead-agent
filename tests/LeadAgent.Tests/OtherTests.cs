using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using LeadAgent.Agent;
using LeadAgent.Leads;
using LeadAgent.Telegram;
using Microsoft.Extensions.Logging.Abstractions;

namespace LeadAgent.Tests;

public class LeadStoreTests
{
    private static Lead Lead(string key, string need = "Сайт") =>
        new(key, DateTimeOffset.UnixEpoch, "Анна", need, "", "", "@anna", LeadScore.Warm, "");

    [Fact]
    public async Task Keeps_leads_after_restart_without_duplicates()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "leads.jsonl");
        var store = new FileLeadStore(path);
        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => store.AddAsync(Lead("1:1"), default)));

        Assert.Equal(1, results.Count(added => added));
        var reopened = new FileLeadStore(path);
        Assert.Single(reopened.GetAll());
        Assert.False(await reopened.AddAsync(Lead("1:1"), default));
    }

    [Fact]
    public void Csv_does_not_let_excel_run_formulas()
    {
        var csv = LeadCsv.Build([Lead("1:1", "=1+1;\"x\"")]);
        Assert.Contains("\"'=1+1;\"\"x\"\"\"", csv);
    }
}

public class GeminiModelTests
{
    private sealed class Handler(params HttpStatusCode[] codes) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            return Task.FromResult(new HttpResponseMessage(codes[Requests.Count - 1])
            {
                Content = new StringContent("""
                    {"candidates":[{"content":{"role":"model","parts":[
                      {"text":"думаю"},
                      {"functionCall":{"id":"c1","name":"ask_client","args":{"text":"Привет"}},"thoughtSignature":"s"}]}}]}
                    """, Encoding.UTF8, "application/json")
            });
        }
    }

    private static GeminiModel Model(Handler handler) =>
        new(new HttpClient(handler), "secret-key", ["first", "second"], NullLogger<GeminiModel>.Instance);

    [Fact]
    public async Task Reads_the_chosen_tool_and_hides_the_key()
    {
        var handler = new Handler(HttpStatusCode.OK);
        var turn = await Model(handler).NextAsync([], default);

        Assert.Equal("ask_client", turn.Tool);
        Assert.Equal("Привет", turn.Args["text"]!.GetValue<string>());
        Assert.Equal("s", turn.Raw["parts"]![1]!["thoughtSignature"]!.GetValue<string>());
        Assert.DoesNotContain("secret-key", handler.Requests[0].RequestUri!.ToString());
    }

    [Fact]
    public async Task Tries_the_second_model_when_the_first_is_busy()
    {
        var handler = new Handler(HttpStatusCode.TooManyRequests, HttpStatusCode.OK);
        Assert.Equal("c1", (await Model(handler).NextAsync([], default)).CallId);
        Assert.Contains("second", handler.Requests[1].RequestUri!.ToString());
    }

    [Fact]
    public async Task Says_so_when_no_model_answers() =>
        await Assert.ThrowsAsync<ModelUnavailableException>(() =>
            Model(new Handler(HttpStatusCode.TooManyRequests, HttpStatusCode.ServiceUnavailable)).NextAsync([], default));

    [Fact]
    public void Rejects_an_answer_without_a_tool() =>
        Assert.Throws<ModelUnavailableException>(() => { GeminiModel.Parse(new JsonObject()); });
}

public class TelegramWorkerTests
{
    private readonly FakeTelegram _telegram = new();
    private readonly string _ownerFile = Path.GetTempFileName();

    private TelegramWorker Worker(FakeModel model) => new(_telegram,
        new LeadAgentService(model, new MemoryStore(), TimeProvider.System, NullLogger<LeadAgentService>.Instance),
        new OwnerRegistry(_ownerFile, "123456"), NullLogger<TelegramWorker>.Instance);

    private static TelegramUpdate Message(long chat, string? text) => new(1, chat, 1, null, text);
    private const string FullStory = "Сайт для кафе, 1500 $, две недели, +994 70 111 22 33";

    [Fact]
    public async Task Sends_hot_leads_to_the_owner()
    {
        var worker = Worker(new FakeModel(FakeModel.Save()));
        await worker.HandleSafelyAsync(Message(99, "/owner 123456"), default);
        await worker.HandleSafelyAsync(Message(1, FullStory), default);

        Assert.Contains(_telegram.Sent, m => m.Chat == 99 && m.Text.Contains("+994 70 111 22 33"));
    }

    [Fact]
    public async Task Stranger_with_a_wrong_code_gets_no_leads()
    {
        var worker = Worker(new FakeModel(FakeModel.Save()));
        await worker.HandleSafelyAsync(Message(66, "/owner 000000"), default);
        await worker.HandleSafelyAsync(Message(1, FullStory), default);

        Assert.DoesNotContain(_telegram.Sent, m => m.Chat == 66 && m.Text.Contains("Горячая"));
    }

    [Fact]
    public async Task Does_not_bother_the_owner_with_warm_leads()
    {
        var worker = Worker(new FakeModel(FakeModel.Save(score: "warm")));
        await worker.HandleSafelyAsync(Message(99, "/owner 123456"), default);
        await worker.HandleSafelyAsync(Message(1, FullStory), default);

        Assert.Equal(1, _telegram.Sent.Count(m => m.Chat == 99));
    }

    [Theory]
    [InlineData("en-US", "Hot lead")]
    [InlineData("ru", "Горячая заявка")]
    public async Task Owner_gets_the_lead_in_his_own_language(string language, string title)
    {
        var worker = Worker(new FakeModel(FakeModel.Save()));
        await worker.HandleSafelyAsync(Message(99, "/owner 123456") with { Language = language }, default);
        await worker.HandleSafelyAsync(Message(1, FullStory), default);

        Assert.Contains(_telegram.Sent, m => m.Chat == 99 && m.Text.Contains(title));
        Assert.Equal(language, new OwnerRegistry(_ownerFile, "").Language);
    }

    [Fact]
    public async Task Answers_stickers_and_photos()
    {
        await Worker(new FakeModel(FakeModel.Ask("?"))).HandleSafelyAsync(Message(1, null), default);
        Assert.Contains("только текст", _telegram.Sent.Single().Text);
    }
}
