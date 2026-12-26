using System.Text.Json.Nodes;

namespace LeadAgent.Agent;

/// <summary>Ответ модели: какой инструмент она выбрала и с какими данными.</summary>
/// <param name="Raw">Исходное сообщение. Его нужно вернуть модели без изменений.</param>
public sealed record ModelTurn(JsonObject Raw, string Tool, JsonObject Args, string? CallId);

public interface IModel
{
    Task<ModelTurn> NextAsync(IReadOnlyList<JsonObject> history, CancellationToken ct);
}

public sealed class ModelUnavailableException(string message, Exception? inner = null)
    : Exception(message, inner);
