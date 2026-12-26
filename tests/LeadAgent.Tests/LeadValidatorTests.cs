using LeadAgent.Leads;

namespace LeadAgent.Tests;

public class LeadValidatorTests
{
    private static ValidationResult Check(string said, string? contact = "+994701112233",
        string? budget = "", string? deadline = "", string? score = "warm",
        string? need = "Сайт", string? username = null) =>
        LeadValidator.Validate(new("Анна", need, budget, deadline, contact, score, "причина"),
            [said], username, "1:1", DateTimeOffset.UnixEpoch);

    [Theory]
    [InlineData("пишите +994 70 111-22-33", "+994701112233")]
    [InlineData("мой ник @anna_cafe", "@anna_cafe")]
    [InlineData("мой ник @anna_cafe", "https://t.me/anna_cafe")]
    [InlineData("почта Anna@Cafe.az, жду", "anna@cafe.az")]
    [InlineData("WhatsApp 050 111 22 33", "WhatsApp: 0501112233")]
    public void Accepts_contact_the_client_wrote(string said, string contact) =>
        Assert.NotNull(Check(said, contact).Lead);

    [Theory]
    [InlineData("нужен сайт", "+994701112233")]
    [InlineData("мой номер +994701112233", "+994709999999")]
    [InlineData("нужен сайт для кафе", "сайт")]
    [InlineData("почта anna@cafe.az", "boss@cafe.az")]
    [InlineData("мой ник @anna_cafe", "@anna")]
    [InlineData("почта anna@gmail.com", "@gmail")]
    [InlineData("нужен сайт", "")]
    public void Rejects_contact_the_client_did_not_write(string said, string contact) =>
        Assert.Null(Check(said, contact).Lead);

    [Fact]
    public void Rejects_a_made_up_phone_next_to_a_real_email() =>
        Assert.Null(Check("почта anna@cafe.az", "anna@cafe.az, +994709999999").Lead);

    [Fact]
    public void Own_contact_wins_over_the_profile_name() =>
        Assert.Equal("anna@cafe.az", Check("почта anna@cafe.az", "@anna_cafe, anna@cafe.az", username: "anna_cafe").Lead!.Contact);

    [Theory]
    [InlineData("reasonable")]
    [InlineData("urgent")]
    public void Rejects_words_the_client_never_said(string deadline) =>
        Assert.Null(Check("website, +994701112233", deadline: deadline).Lead);

    [Fact]
    public void Accepts_the_clients_own_telegram_name() =>
        Assert.NotNull(Check("пишите сюда", "@anna_cafe", username: "anna_cafe").Lead);

    [Theory]
    [InlineData("бюджет 1500, +994701112233", "1 500 $", true)]
    [InlineData("бюджет 1500 2 недели, +994701112233", "1500", true)]
    [InlineData("полторы тысячи, +994701112233", "полторы тысячи", true)]
    [InlineData("бюджет 1500, +994701112233", "15000", false)]
    [InlineData("бюджета пока нет, +994701112233", "1000 $", false)]
    public void Budget_must_come_from_the_client(string said, string budget, bool ok) =>
        Assert.Equal(ok, Check(said, budget: budget).Lead is not null);

    [Fact]
    public void Hot_needs_both_budget_and_deadline()
    {
        const string said = "500 $, завтра, +994701112233";
        Assert.Null(Check(said, budget: "500 $", score: "hot").Lead);
        Assert.Null(Check(said, deadline: "завтра", score: "hot").Lead);
        Assert.Equal(LeadScore.Hot, Check(said, budget: "500 $", deadline: "завтра", score: "hot").Lead!.Score);
    }

    [Theory]
    [InlineData("пока не знаю")]
    [InlineData("Не знаю")]
    [InlineData("ещё не решил")]
    [InlineData("I don't know")]
    [InlineData("hələ bilmirəm")]
    [InlineData("not specified")]
    public void I_do_not_know_is_not_an_answer(string answer)
    {
        const string said = "+994701112233";
        var lead = Check(said, budget: answer, deadline: answer).Lead!;
        Assert.Equal("", lead.Budget);
        Assert.Equal("", lead.Deadline);
        Assert.Null(Check(said, budget: answer, deadline: "завтра", score: "hot").Lead);
    }

    [Theory]
    [InlineData("не больше 500 $")]
    [InlineData("не позже пятницы")]
    public void Keeps_real_answers_that_start_with_not(string answer) =>
        Assert.Equal(answer, Check(answer + ", +994701112233", deadline: answer).Lead!.Deadline);

    [Theory]
    [InlineData("super")]
    [InlineData("7")]
    [InlineData(null)]
    public void Rejects_unknown_score(string? score) =>
        Assert.Null(Check("+994701112233", score: score).Lead);

    [Fact]
    public void Rejects_lead_without_a_task() => Assert.Null(Check("+994701112233", need: " ").Lead);
}
