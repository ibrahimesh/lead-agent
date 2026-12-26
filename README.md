# Lead Agent

A Telegram AI agent that takes client requests. It decides what to ask, scores the lead and shows it to the manager.

C#, .NET 10, ASP.NET Core, Gemini API, xUnit. The app itself has no third-party packages.

[По-русски](README.ru.md)

![Leads page: the cafe with a budget is hot, the barbershop without one is warm](docs/leads.png)

## How it works

1. A client tells the bot what they need.
2. The model picks one of two tools: `ask_client` (write to the client) or `save_lead` (save the lead).
3. The code checks the data. If the model got something wrong, it receives the error and tries again, up to three times.
4. The lead appears at `http://localhost:5080`. The manager gets hot leads in Telegram right away.

## Why the data can be trusted

A model can make up a phone number or a budget, so `LeadValidator` compares them with the client's own words:

- the contact must be in the client's messages or Telegram profile;
- numbers in the budget must come from the client's messages;
- a lead can't be hot without a budget and a deadline, and "I don't know" doesn't count;
- one conversation can't be saved twice.

## Run it

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download), a bot token from [@BotFather](https://t.me/BotFather) and a key from [Google AI Studio](https://aistudio.google.com).

On Windows, open `start.bat`. For an English demo with an empty list, open `start-demo.bat`. Elsewhere: `dotnet run --project src/LeadAgent`.

The app asks for the token and the key on first launch and keeps them in your user folder, outside the project.

Tests: `dotnet test`

## Limits

- An unfinished conversation lives in memory and is lost on restart. Saved leads are kept in a file.
- Messages are handled one at a time. Heavy traffic would need a queue per chat.
- Google uses free-tier Gemini data to improve its products. Use a paid tier for real clients.
