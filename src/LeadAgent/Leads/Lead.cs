namespace LeadAgent.Leads;

public enum LeadScore { Cold, Warm, Hot }

/// <summary>То, что ИИ предлагает сохранить. Пока код это не проверил, верить нельзя.</summary>
public sealed record LeadDraft(
    string? Name, string? Need, string? Budget, string? Deadline,
    string? Contact, string? Score, string? Reason);

/// <summary>Проверенная заявка. Key не даёт сохранить один разговор дважды.</summary>
public sealed record Lead(
    string Key, DateTimeOffset CreatedAt, string Name, string Need,
    string Budget, string Deadline, string Contact, LeadScore Score, string Reason);
