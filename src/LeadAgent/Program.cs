using System.Security.Cryptography;
using System.Text;
using LeadAgent;
using LeadAgent.Agent;
using LeadAgent.Leads;
using LeadAgent.Telegram;

Console.OutputEncoding = Encoding.UTF8;
var secrets = Secrets.Load();

// Режим показа: английские фразы и пустой список заявок, настоящие заявки не трогаем.
var demo = args.Contains("--demo");
var leadsFile = Path.Combine(Secrets.Folder, demo ? "leads-demo.jsonl" : "leads.jsonl");
if (demo) File.Delete(leadsFile);

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:5080"); // страница видна только на этом компьютере
builder.Logging.AddSimpleConsole(o => o.SingleLine = true);
builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
builder.Logging.AddFilter("System.Net.Http", LogLevel.None); // в адресах Telegram есть токен

var models = builder.Configuration.GetSection("Gemini:Models").Get<string[]>()
    ?? ["gemini-3.5-flash-lite", "gemini-3.8-flash"];
var ownerCode = RandomNumberGenerator.GetInt32(100_000, 1_000_000).ToString();
var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ILeadStore>(new FileLeadStore(leadsFile));
builder.Services.AddSingleton<IModel>(s =>
    new GeminiModel(http, secrets.GeminiKey, models, s.GetRequiredService<ILogger<GeminiModel>>()));
builder.Services.AddSingleton<ITelegramClient>(new TelegramClient(http, secrets.TelegramToken, demo ? "en" : null));
builder.Services.AddSingleton(new OwnerRegistry(Path.Combine(Secrets.Folder, "owner.txt"), ownerCode));
builder.Services.AddSingleton<LeadAgentService>();
builder.Services.AddHostedService<TelegramWorker>();

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/api/leads", (ILeadStore store) => store.GetAll().Select(l => new
{
    l.CreatedAt, l.Name, l.Need, l.Budget, l.Deadline, l.Contact,
    Score = l.Score.ToString().ToLowerInvariant(), l.Reason
}));
app.MapGet("/leads.csv", (ILeadStore store) => Results.File(
    [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(LeadCsv.Build(store.GetAll()))],
    "text/csv", "leads.csv"));

Console.WriteLine($"\nЗаявки: http://localhost:5080{(demo ? "/?lang=en" : "")}");
Console.WriteLine($"Чтобы получать горячие заявки, отправь боту: /owner {ownerCode}\n");
app.Run();
