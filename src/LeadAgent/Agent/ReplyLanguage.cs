namespace LeadAgent.Agent;

/// <summary>Ловит грубую ошибку: клиент пишет латиницей, а ИИ отвечает кириллицей, или наоборот.</summary>
public static class ReplyLanguage
{
    private const int EnoughLetters = 10; // «ok» или ник ещё ничего не говорят о языке

    public static bool Matches(string client, params string?[] replies)
    {
        var (cyrillic, latin) = Count(client);
        if (cyrillic + latin < EnoughLetters) return true;
        return replies.All(reply =>
        {
            var (c, l) = Count(reply ?? "");
            if (cyrillic == 0) return c < 3;               // на латиницу кириллицей не отвечаем
            return c > 0 || l < EnoughLetters || latin > cyrillic; // «React» в русском ответе это нормально
        });
    }

    private static (int Cyrillic, int Latin) Count(string text) =>
        (text.Count(c => c is >= '\u0400' and <= '\u04FF'), text.Count(c => char.IsLetter(c) && c < '\u0250'));
}
