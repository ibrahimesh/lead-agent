using LeadAgent.Agent;
using LeadAgent.Leads;
using Microsoft.Extensions.Logging.Abstractions;

namespace LeadAgent.Tests;

public class LeadAgentServiceTests
{
    private const string FullStory = "Сайт для кафе, 1500 $, две недели, +994 70 111 22 33";
    private readonly MemoryStore _store = new();
    private long _messageId;

    private LeadAgentService Agent(FakeModel model) =>
        new(model, _store, TimeProvider.System, NullLogger<LeadAgentService>.Instance);

    private Task<AgentReply> Say(LeadAgentService agent, string text, long chat = 1) =>
        agent.HandleAsync(new(chat, ++_messageId, null, text), default);

    [Fact]
    public async Task Asks_a_question_then_saves_the_lead()
    {
        var agent = Agent(new FakeModel(FakeModel.Ask("Какой бюджет?"), FakeModel.Save()));

        Assert.Equal("Какой бюджет?", (await Say(agent, "Нужен сайт для кафе")).Text);
        var reply = await Say(agent, FullStory);

        Assert.Equal("Спасибо!", reply.Text);
        Assert.Equal(LeadScore.Hot, reply.NewLead!.Score);
        Assert.Single(_store.Leads);
    }

    [Fact]
    public async Task Returns_the_error_to_the_model_when_it_invents_a_phone()
    {
        var model = new FakeModel(FakeModel.Save(contact: "+994 55 000 00 00"), FakeModel.Ask("Как с вами связаться?"));

        var reply = await Say(Agent(model), "Нужен сайт, 1500 $, две недели");

        Assert.Equal("Как с вами связаться?", reply.Text);
        Assert.Empty(_store.Leads);
        Assert.Contains("never gave this contact",
            model.Calls[1][^1]["parts"]![0]!["functionResponse"]!["response"]!["result"]!.GetValue<string>());
    }

    [Fact]
    public async Task Stops_after_three_wrong_attempts()
    {
        var model = new FakeModel(FakeModel.Save(contact: "+994 55 000 00 00"));

        Assert.Equal(Texts.Ru.Clarify, (await Say(Agent(model), "Нужен сайт")).Text);
        Assert.Equal(LeadAgentService.MaxSteps, model.Calls.Count);
        Assert.Empty(_store.Leads);
    }

    [Fact]
    public async Task Remembers_the_message_when_the_model_is_down()
    {
        var model = new FakeModel(new ModelUnavailableException("429"), FakeModel.Save());
        var agent = Agent(model);

        Assert.Equal(Texts.Ru.Busy, (await Say(agent, FullStory)).Text);
        Assert.NotNull((await Say(agent, "ау")).NewLead);
    }

    [Fact]
    public async Task Does_not_save_the_same_talk_twice()
    {
        var model = new FakeModel(FakeModel.Save());
        var agent = Agent(model);
        await Say(agent, FullStory);

        Assert.Equal(Texts.Ru.Done, (await Say(agent, "и ещё")).Text);
        Assert.Single(model.Calls);

        await Say(agent, "/new");
        Assert.NotNull((await Say(agent, FullStory)).NewLead);
        Assert.Equal(2, _store.Leads.Count);
    }

    [Fact]
    public async Task Does_not_mix_two_clients()
    {
        var model = new FakeModel(FakeModel.Ask("Да?"), FakeModel.Save(), FakeModel.Ask("Контакт?"));
        var agent = Agent(model);
        await Say(agent, FullStory, chat: 1);

        var other = await Say(agent, "Нужен бот", chat: 2);

        Assert.Equal("Контакт?", other.Text);
        Assert.Empty(_store.Leads);
    }

    [Fact]
    public async Task Limits_messages_from_one_client()
    {
        var model = new FakeModel(FakeModel.Ask("А ещё?"));
        var agent = Agent(model);
        for (var i = 0; i < LeadAgentService.MaxClientMessages; i++) await Say(agent, "привет");

        Assert.Equal(Texts.Ru.TooLong, (await Say(agent, "привет")).Text);
        Assert.Equal(LeadAgentService.MaxClientMessages, model.Calls.Count);
    }

    [Fact]
    public async Task Sends_the_models_own_message_back_unchanged()
    {
        var model = new FakeModel(FakeModel.Ask("Да?"));
        var agent = Agent(model);
        await Say(agent, "раз");
        await Say(agent, "два");

        Assert.Equal("sig", model.Calls[1][1]["thoughtSignature"]!.GetValue<string>());
        Assert.Equal("call-1", model.Calls[1][2]["parts"]![0]!["functionResponse"]!["id"]!.GetValue<string>());
    }

    [Fact]
    public async Task Makes_the_model_answer_in_the_clients_language()
    {
        var model = new FakeModel(FakeModel.Ask("Какой у вас бюджет?"), FakeModel.Ask("What is your budget?"));

        Assert.Equal("What is your budget?", (await Say(Agent(model), "I need a website for my cafe")).Text);
    }

    [Theory]
    [InlineData("I need a website", "Какой у вас бюджет?", false)]
    [InlineData("Нужен сайт для кафе", "What is your budget?", false)]
    [InlineData("Нужен сайт для кафе", "Сделаем сайт на React и TypeScript?", true)]
    [InlineData("Salam, mənə sayt lazımdır", "Büdcəniz nə qədərdir?", true)]
    [InlineData("ok", "Какой у вас бюджет?", true)]
    public void Compares_alphabets(string client, string reply, bool ok) =>
        Assert.Equal(ok, ReplyLanguage.Matches(client, reply));
}
