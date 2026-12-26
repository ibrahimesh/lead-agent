using LeadAgent.Leads;

namespace LeadAgent.Agent;

/// <summary>Готовые фразы бота. Всё остальное ИИ пишет сам на языке клиента.</summary>
public sealed record Texts(string Hello, string Busy, string Done, string TooLong, string Clarify,
    string Thanks, string OnlyText, string OwnerOk, string OwnerWrong, Func<Lead, string> HotLead)
{
    public static readonly Texts Ru = new(
        Hello: "Привет! 👋 Я принимаю заявки на сайты, ботов и автоматизации. Расскажите, что вам нужно?",
        Busy: "Сейчас я немного перегружен 😅 Напишите ещё раз через минуту, я всё помню.",
        Done: "Заявка уже у менеджера. Чтобы оставить новую, отправьте /new",
        TooLong: "Давайте начнём заново. Отправьте /new и коротко опишите задачу.",
        Clarify: "Подскажите, пожалуйста, что именно нужно сделать и как с вами связаться?",
        Thanks: "Спасибо! Менеджер скоро напишет вам.",
        OnlyText: "Пока я понимаю только текст 🙂",
        OwnerOk: "Готово, горячие заявки буду присылать сюда 🔥",
        OwnerWrong: "Код не подошёл.",
        HotLead: l => $"🔥 Горячая заявка\n\nЧто нужно: {l.Need}\nБюджет: {l.Budget}\nСрок: {l.Deadline}\n" +
                      $"Контакт: {l.Contact}\n\nПочему горячая: {l.Reason}");

    public static readonly Texts En = new(
        Hello: "Hi! 👋 I take requests for websites, bots and automations. What do you need?",
        Busy: "I'm a bit busy right now 😅 Please write again in a minute, I remember everything.",
        Done: "Your request is already with our manager. Send /new to leave another one.",
        TooLong: "Let's start over. Send /new and describe your task briefly.",
        Clarify: "Could you tell me what exactly you need and how we can contact you?",
        Thanks: "Thank you! Our manager will write to you soon.",
        OnlyText: "I only understand text for now 🙂",
        OwnerOk: "Done, I'll send hot leads here 🔥",
        OwnerWrong: "Wrong code.",
        HotLead: l => $"🔥 Hot lead\n\nNeed: {l.Need}\nBudget: {l.Budget}\nDeadline: {l.Deadline}\n" +
                      $"Contact: {l.Contact}\n\nWhy hot: {l.Reason}");

    /// <param name="language">Язык Telegram у клиента, например «ru» или «en-US».</param>
    public static Texts For(string? language) => language?.Split('-')[0].ToLowerInvariant() switch
    {
        null or "" or "ru" or "az" or "uk" or "be" or "kk" => Ru,
        _ => En
    };
}
