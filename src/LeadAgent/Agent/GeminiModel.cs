using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LeadAgent.Agent;

/// <summary>Отправляет разговор в Gemini. Если первая модель занята, пробует следующую.</summary>
public sealed class GeminiModel(HttpClient http, string apiKey, IReadOnlyList<string> models,
    ILogger<GeminiModel> log) : IModel
{
    // Если модель зависла, не ждём минуту, а идём к следующей.
    private static readonly TimeSpan ModelTimeout = TimeSpan.FromSeconds(15);

    public async Task<ModelTurn> NextAsync(IReadOnlyList<JsonObject> history, CancellationToken ct)
    {
        Exception? last = null;
        foreach (var model in models)
        {
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(ModelTimeout);
                var started = Stopwatch.GetTimestamp();
                var turn = await CallAsync(model, history, limit.Token);
                log.LogInformation("{Model} ответила за {Seconds:0.0} с", model,
                    Stopwatch.GetElapsedTime(started).TotalSeconds);
                return turn;
            }
            catch (Exception e) when (e is HttpRequestException or JsonException or ModelUnavailableException
                || (e is TaskCanceledException && !ct.IsCancellationRequested))
            {
                log.LogWarning("Модель {Model} не ответила: {Reason}", model, e.Message);
                last = e;
            }
        }
        throw new ModelUnavailableException("Ни одна модель не ответила.", last);
    }

    private async Task<ModelTurn> CallAsync(string model, IReadOnlyList<JsonObject> history, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["systemInstruction"] = new JsonObject
            {
                ["parts"] = new JsonArray(new JsonObject { ["text"] = Prompt.System })
            },
            ["contents"] = new JsonArray([.. history.Select(h => h.DeepClone())]),
            ["tools"] = Prompt.Tools(),
            // ANY: модель обязана выбрать инструмент, а не ответить чем попало.
            ["toolConfig"] = new JsonObject
            {
                ["functionCallingConfig"] = new JsonObject { ["mode"] = "ANY" }
            },
            // Вопросы простые, поэтому долгие раздумья модели только тормозят ответ.
            ["generationConfig"] = new JsonObject
            {
                ["thinkingConfig"] = new JsonObject
                {
                    ["thinkingLevel"] = model.Contains("lite") ? "minimal" : "low"
                }
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent")
        {
            Content = JsonContent.Create(body)
        };
        // Ключ идёт в заголовке, а не в адресе: адреса часто попадают в логи.
        request.Headers.Add("x-goog-api-key", apiKey);

        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
            throw new ModelUnavailableException(Explain(response.StatusCode));

        var json = await response.Content.ReadFromJsonAsync<JsonObject>(ct);
        return Parse(json);
    }

    public static ModelTurn Parse(JsonObject? json)
    {
        var content = (json?["candidates"] as JsonArray)?.FirstOrDefault()?["content"] as JsonObject;
        var call = (content?["parts"] as JsonArray)?
            .Select(p => p?["functionCall"] as JsonObject).FirstOrDefault(c => c is not null);
        if (content is null || call?["name"] is null)
            throw new ModelUnavailableException("В ответе нет вызова инструмента.");

        return new((JsonObject)content.DeepClone(), call["name"]!.GetValue<string>(),
            (call["args"] as JsonObject)?.DeepClone() as JsonObject ?? [],
            call["id"]?.GetValue<string>());
    }

    private static string Explain(HttpStatusCode code) => (int)code switch
    {
        400 or 401 or 403 => $"код {(int)code}, проверь ключ Gemini",
        404 => "код 404, такой модели нет",
        429 => "код 429, закончился бесплатный лимит",
        _ => $"код {(int)code}"
    };
}
