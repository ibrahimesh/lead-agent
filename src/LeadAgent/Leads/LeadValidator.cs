using System.Text.RegularExpressions;

namespace LeadAgent.Leads;

public sealed record ValidationResult(Lead? Lead, string? Error);

/// <summary>
/// Проверяет ответ ИИ по словам самого клиента. Модель может придумать телефон
/// или бюджет, поэтому то, чего клиент не писал, в заявку не попадает.
/// </summary>
public static partial class LeadValidator
{
    public static ValidationResult Validate(
        LeadDraft draft, IReadOnlyList<string> clientTexts, string? username,
        string key, DateTimeOffset now)
    {
        var said = string.Join('\n', clientTexts);
        // «Не знаю» это не бюджет и не срок. Иначе такая заявка могла бы стать горячей.
        draft = draft with { Budget = KnownOrEmpty(draft.Budget), Deadline = KnownOrEmpty(draft.Deadline) };

        if (IsBlank(draft.Need))
            return Fail("The task is missing. Ask what the client needs.");
        if (IsBlank(draft.Contact))
            return Fail("No contact. Ask for a phone, email or Telegram.");
        if (ContactFrom(draft.Contact!, said, username) is not { } contact)
            return Fail("The client never gave this contact. Do not invent it, ask for one.");
        if (!IsBlank(draft.Budget) && !AreNumbersFrom(draft.Budget!, said))
            return Fail("The client never named this budget. Copy the client's words or leave it empty.");
        if (!IsBlank(draft.Budget) && !IsFromClient(draft.Budget!, said)
            || !IsBlank(draft.Deadline) && !IsFromClient(draft.Deadline!, said))
            return Fail("Copy budget and deadline in the client's own words, or leave them empty.");
        if (!Enum.TryParse<LeadScore>(draft.Score, ignoreCase: true, out var score)
            || !Enum.IsDefined(score))
            return Fail("Score must be hot, warm or cold.");
        if (score == LeadScore.Hot && (IsBlank(draft.Budget) || IsBlank(draft.Deadline)))
            return Fail("Hot is only possible when both budget and deadline are known.");

        return new(new Lead(key, now, Text(draft.Name), Text(draft.Need), Text(draft.Budget),
            Text(draft.Deadline), contact, score, Text(draft.Reason)), null);
    }

    /// <summary>
    /// Разбирает контакт на части и сверяет каждую: рядом с настоящей почтой ИИ может
    /// дописать выдуманный телефон. Ник из профиля берём, только если клиент не дал ничего сам.
    /// </summary>
    private static string? ContactFrom(string contact, string said, string? username)
    {
        var emails = Email().Matches(contact).Select(m => m.Value).ToList();
        var rest = Email().Replace(contact, " ");
        var phones = PhoneInText().Matches(rest).Select(m => m.Value.Trim()).ToList();
        rest = PhoneInText().Replace(rest, " ");
        var nicks = NickInText().Matches(rest).Select(m => m.Groups[1].Value).ToList();
        if (emails.Count + phones.Count + nicks.Count == 0 && Nick().Match(contact.Trim()) is { Success: true } bare)
            nicks.Add(bare.Groups[1].Value);

        var saidNicks = NickInText().Matches(said).Select(m => m.Groups[1].Value).ToList();
        var profile = nicks.Where(n => Same(n, username?.TrimStart('@')) && !saidNicks.Any(x => Same(x, n))).ToList();
        nicks = [.. nicks.Except(profile)];

        var allKnown = emails.All(e => Email().Matches(said).Any(m => Same(m.Value, e)))
            && phones.All(p => PhoneInText().Matches(said).Any(m => Digits(m.Value) == Digits(p)))
            && nicks.All(n => saidNicks.Any(x => Same(x, n)));
        if (!allKnown) return null;

        List<string> given = [.. emails, .. phones, .. nicks.Select(n => "@" + n)];
        if (given.Count == 0) given = [.. profile.Select(n => "@" + n)];
        return given.Count == 0 ? null : string.Join(", ", given.Distinct(StringComparer.OrdinalIgnoreCase));
    }

    // Хотя бы одно слово или число должно быть из сообщений клиента.
    private static bool IsFromClient(string value, string said) =>
        Word().Matches(value).Any(m => said.Contains(m.Value, StringComparison.OrdinalIgnoreCase));

    private static bool Same(string left, string? right) =>
        left.Equals(right, StringComparison.OrdinalIgnoreCase);

    // «1 500» и «1500» это одно число, а «1500 2 недели» это два разных.
    private static bool AreNumbersFrom(string value, string said)
    {
        var known = NumberInText().Matches(said)
            .SelectMany(m => m.Value.Split(' ', '.', ',').Append(Digits(m.Value))).ToHashSet();
        return NumberInText().Matches(value).All(m => known.Contains(Digits(m.Value)));
    }

    private static string Digits(string text) => string.Concat(text.Where(char.IsAsciiDigit));
    private static string? KnownOrEmpty(string? text) =>
        text is not null && Unknown().IsMatch(text) ? "" : text;
    private static bool IsBlank(string? text) => string.IsNullOrWhiteSpace(text);
    private static string Text(string? text)
    {
        var value = text?.Trim() ?? "";
        return value.Length <= 500 ? value : value[..500];
    }
    private static ValidationResult Fail(string error) => new(null, error);

    [GeneratedRegex(@"^\W*(?:(?:я|пока|ещё|еще|точно|клиент|i|i'm|hələ)\s+)*(?:не\s+(?:знаю|знает|уверен|решил|определ|назв|указ|извест)|неизвестн|нет\W*$|don'?t know|do not know|not\s+(?:sure|specified|given|provided|known|stated|mentioned|decided)|unspecified|tbd|unknown|none\W*$|n/?a\W*$|bilmirəm)", RegexOptions.IgnoreCase)] private static partial Regex Unknown();
    [GeneratedRegex(@"[\p{L}]{3,}|\d+")] private static partial Regex Word();
    [GeneratedRegex(@"\+?\d[\d ().-]{5,}\d")] private static partial Regex PhoneInText();
    [GeneratedRegex(@"[\w.+-]+@[\w-]+(?:\.[\w-]+)+")] private static partial Regex Email();
    [GeneratedRegex(@"^(?:https?://)?(?:t\.me/)?@?([A-Za-z]\w{4,31})$", RegexOptions.ECMAScript)] private static partial Regex Nick();
    [GeneratedRegex(@"(?:(?<![\w.+-])@|t\.me/)([A-Za-z][A-Za-z0-9_]{4,31})")] private static partial Regex NickInText();
    [GeneratedRegex(@"\d+(?:[ .,]\d+)*")] private static partial Regex NumberInText();
}
