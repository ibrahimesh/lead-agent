using System.Text;
using System.Text.Json;

namespace LeadAgent.Leads;

public interface ILeadStore
{
    /// <returns>false, если заявка из этого разговора уже сохранена.</returns>
    Task<bool> AddAsync(Lead lead, CancellationToken ct);
    IReadOnlyList<Lead> GetAll();
}

/// <summary>Хранит заявки в файле, по одной в строке JSON.</summary>
public sealed class FileLeadStore : ILeadStore
{
    private readonly string _path;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, Lead> _leads = [];

    public FileLeadStore(string path)
    {
        _path = path;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        if (!File.Exists(path)) return;
        foreach (var line in File.ReadLines(path).Where(l => !string.IsNullOrWhiteSpace(l)))
        {
            var lead = JsonSerializer.Deserialize<Lead>(line)!;
            _leads[lead.Key] = lead;
        }
    }

    public async Task<bool> AddAsync(Lead lead, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            lock (_leads) if (_leads.ContainsKey(lead.Key)) return false;
            // Сначала файл, потом память: иначе после сбоя заявка была бы видна, но не сохранена.
            await File.AppendAllTextAsync(_path, JsonSerializer.Serialize(lead) + "\n", ct);
            lock (_leads) _leads[lead.Key] = lead;
            return true;
        }
        finally { _gate.Release(); }
    }

    public IReadOnlyList<Lead> GetAll()
    {
        lock (_leads) return [.. _leads.Values.OrderByDescending(l => l.CreatedAt)];
    }
}

public static class LeadCsv
{
    public static string Build(IEnumerable<Lead> leads)
    {
        var csv = new StringBuilder("Дата;Оценка;Имя;Что нужно;Бюджет;Срок;Контакт;Почему\r\n");
        foreach (var l in leads)
            csv.AppendJoin(';', new[]
            {
                l.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"), l.Score.ToString(),
                l.Name, l.Need, l.Budget, l.Deadline, l.Contact, l.Reason
            }.Select(Cell)).Append("\r\n");
        return csv.ToString();
    }

    // Текст клиента вида «=ФОРМУЛА()» Excel выполнил бы, поэтому ставим перед ним апостроф.
    private static string Cell(string value)
    {
        if (value.Length > 0 && "=+-@\t\r".Contains(value[0])) value = "'" + value;
        return $"\"{value.Replace("\"", "\"\"")}\"";
    }
}
