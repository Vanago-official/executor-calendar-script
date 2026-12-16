using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Calendar.v3;
using Google.Apis.Calendar.v3.Data;
using Google.Apis.Services;
using Google.Apis.Util.Store;
using System.Text.Json;

namespace NextEvent
{
    class Program
    {
        static string[] Scopes = { CalendarService.Scope.CalendarReadonly };
        static string ApplicationName = "Next Event CLI";

        static async Task Main(string[] args)
        {
            var configDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "next_event");
            Directory.CreateDirectory(configDir);

            var credPath = Path.Combine(configDir, "credentials.json");
            var tokensDir = Path.Combine(configDir, "tokens");
            var configPath = Path.Combine(configDir, "config.json");

            if (!File.Exists(credPath))
            {
                Console.WriteLine($"Error: credentials.json not found at {credPath}");
                Console.WriteLine("To use this, create a Google Cloud Desktop OAuth 2.0 app and place credentials.json there.");
                return;
            }

            Directory.CreateDirectory(tokensDir);

            if (args.Length > 0)
            {
                string cmd = args[0];
                switch (cmd)
                {
                    case "--help":
                    case "-h":
                        ShowHelp();
                        return;

                    case "--add-account":
                    case "-a":
                        if (args.Length < 2)
                        {
                            Console.WriteLine("Error: Please provide account name.");
                            return;
                        }
                        await AddAccount(credPath, tokensDir, args[1]);
                        return;

                    case "--list-accounts":
                    case "--accounts":
                    case "-l":
                        await ListAccounts(credPath, tokensDir);
                        return;

                    case "--delete-account":
                    case "-d":
                        if (args.Length < 2)
                        {
                            Console.WriteLine("Error: Please provide account name to delete.");
                            return;
                        }
                        DeleteAccount(tokensDir, args[1]);
                        return;

                    case "--rename-account":
                    case "-r":
                        if (args.Length < 3)
                        {
                            Console.WriteLine("Error: Please provide old and new account names.");
                            return;
                        }
                        RenameAccount(tokensDir, args[1], args[2]);
                        return;

                    case "--reload-account":
                        if (args.Length < 2)
                        {
                            Console.WriteLine("Error: Please provide account name to reload.");
                            return;
                        }
                        await ReloadAccount(credPath, tokensDir, args[1]);
                        return;

                    case "--reauth-account":
                        if (args.Length < 2)
                        {
                            Console.WriteLine("Error: Please provide account name to re-authorize.");
                            return;
                        }
                        await ReauthAccount(credPath, tokensDir, args[1]);
                        return;

                    case "--waybar":
                        await ShowNextEvent(credPath, tokensDir, configPath, waybar: true);
                        return;

                    default:
                        if (cmd.StartsWith("-"))
                        {
                            Console.WriteLine($"Unknown command: {cmd}");
                            Console.WriteLine("Use --help for usage information.");
                            return;
                        }
                        break;
                }
            }

            // Core logic: Fetching and showing events
            await ShowNextEvent(credPath, tokensDir, configPath);
        }

        static void ShowHelp()
        {
            Console.WriteLine("NextEvent CLI - Manage and view your Google Calendar events.");
            Console.WriteLine();
            Console.WriteLine("Usage:");
            Console.WriteLine("  ./next-event [command]");
            Console.WriteLine();
            Console.WriteLine("Commands:");
            Console.WriteLine("  -a, --add-account <name>      Connect a new Google account");
            Console.WriteLine("  -l, --list-accounts           Show connected accounts and their status");
            Console.WriteLine("  -d, --delete-account <name>   Remove an account");
            Console.WriteLine("  -r, --rename-account <old> <new> Rename a connected account");
            Console.WriteLine("  --reauth-account <name>       Refresh authorization for an account");
            Console.WriteLine("  --reload-account <name>       Force refresh token for an account");
            Console.WriteLine("  -h, --help                    Show this help message");
            Console.WriteLine();
            Console.WriteLine("If no command is provided, it shows the next upcoming event.");
        }

        static async Task AddAccount(string credPath, string tokensDir, string accountName)
        {
            var accountPath = Path.Combine(tokensDir, accountName);
            Console.WriteLine($"Login for account: {accountName}...");
            await AuthorizeAsync(credPath, accountPath);
            Console.WriteLine("Login success!");
        }

        static async Task ListAccounts(string credPath, string tokensDir)
        {
            var folders = Directory.GetDirectories(tokensDir);
            if (folders.Length == 0)
            {
                Console.WriteLine("No connected accounts.");
                return;
            }

            Console.WriteLine("Connected accounts:");
            foreach (var folder in folders)
            {
                var name = Path.GetFileName(folder);
                string status = "Unknown";
                try
                {
                    var credential = await AuthorizeAsync(credPath, folder);
                    if (credential.Token.IsExpired(credential.Flow.Clock))
                    {
                        await credential.RefreshTokenAsync(CancellationToken.None);
                    }
                    status = "Active";
                }
                catch (Exception ex)
                {
                    status = $"Error: {ex.Message}";
                }
                Console.WriteLine($"- {name}: [{status}]");
            }
        }

        static void DeleteAccount(string tokensDir, string accountName)
        {
            var accountPath = Path.Combine(tokensDir, accountName);
            if (!Directory.Exists(accountPath))
            {
                Console.WriteLine($"Error: Account '{accountName}' not found.");
                return;
            }

            try
            {
                Directory.Delete(accountPath, true);
                Console.WriteLine($"Account '{accountName}' deleted.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error deleting account: {ex.Message}");
            }
        }

        static void RenameAccount(string tokensDir, string oldName, string newName)
        {
            var oldPath = Path.Combine(tokensDir, oldName);
            var newPath = Path.Combine(tokensDir, newName);

            if (!Directory.Exists(oldPath))
            {
                Console.WriteLine($"Error: Account '{oldName}' not found.");
                return;
            }

            if (Directory.Exists(newPath))
            {
                Console.WriteLine($"Error: Account '{newName}' already exists.");
                return;
            }

            try
            {
                Directory.Move(oldPath, newPath);
                Console.WriteLine($"Account '{oldName}' renamed to '{newName}'.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error renaming account: {ex.Message}");
            }
        }

        static async Task ReauthAccount(string credPath, string tokensDir, string accountName)
        {
            var accountPath = Path.Combine(tokensDir, accountName);
            if (Directory.Exists(accountPath))
            {
                Directory.Delete(accountPath, true);
            }
            await AddAccount(credPath, tokensDir, accountName);
        }

        static async Task ReloadAccount(string credPath, string tokensDir, string accountName)
        {
            var accountPath = Path.Combine(tokensDir, accountName);
            if (!Directory.Exists(accountPath))
            {
                Console.WriteLine($"Error: Account '{accountName}' not found.");
                return;
            }

            try
            {
                Console.WriteLine($"Reloading account: {accountName}...");
                var credential = await AuthorizeAsync(credPath, accountPath);
                var success = await credential.RefreshTokenAsync(CancellationToken.None);
                if (success)
                {
                    Console.WriteLine("Account reloaded successfully.");
                }
                else
                {
                    Console.WriteLine("Failed to reload account. It may require re-authorization using --reauth-account.");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error reloading account: {ex.Message}");
            }
        }

        static async Task ShowNextEvent(string credPath, string tokensDir, string configPath, bool waybar = false)
        {
            var tokenFolders = Directory.GetDirectories(tokensDir);

            if (tokenFolders.Length == 0)
            {
                var defaultTokenPath = Path.Combine(tokensDir, "default");
                Console.WriteLine("No accounts found. Starting login for 'default' account...");
                await AuthorizeAsync(credPath, defaultTokenPath);
                tokenFolders = new[] { defaultTokenPath };
            }

            List<string> includeCalendars = new List<string>();
            List<string> excludeCalendars = new List<string> { "Holidays", "Свята" };

            if (File.Exists(configPath))
            {
                try
                {
                    var json = File.ReadAllText(configPath);
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("include", out var includeProp))
                    {
                        includeCalendars = includeProp.EnumerateArray().Select(x => x.GetString()).Where(x => x != null).ToList();
                    }
                    if (doc.RootElement.TryGetProperty("exclude", out var excludeProp))
                    {
                        excludeCalendars = excludeProp.EnumerateArray().Select(x => x.GetString()).Where(x => x != null).ToList();
                    }
                }
                catch { }
            }

            var allEvents = new List<(Event Event, DateTime Start, DateTime End)>();
            // Today + tomorrow, incl. finished and all-day events: for the waybar tooltip
            var agenda = new List<(Event Event, DateTime Start, DateTime End, bool AllDay)>();
            DateTime now = DateTime.Now;
            DateTime timeMin = now.Date;
            DateTime timeMax = now.AddDays(7);

            foreach (var tokenFolder in tokenFolders)
            {
                try
                {
                    var credential = await AuthorizeAsync(credPath, tokenFolder);
                    var service = new CalendarService(new BaseClientService.Initializer()
                    {
                        HttpClientInitializer = credential,
                        ApplicationName = ApplicationName,
                    });

                    var calendarList = await service.CalendarList.List().ExecuteAsync();

                    foreach (var calendar in calendarList.Items)
                    {
                        if (includeCalendars.Count == 0 && calendar.Selected.GetValueOrDefault(false) == false)
                            continue;

                        bool skip = false;
                        foreach (var ex in excludeCalendars)
                        {
                            if (calendar.Summary != null && calendar.Summary.Contains(ex, StringComparison.OrdinalIgnoreCase))
                                skip = true;
                        }

                        if (skip && !includeCalendars.Contains(calendar.Summary) && !includeCalendars.Contains(calendar.Id))
                            continue;

                        if (includeCalendars.Count > 0 && !includeCalendars.Contains(calendar.Summary) && !includeCalendars.Contains(calendar.Id))
                            continue;

                        var request = service.Events.List(calendar.Id);
                        request.TimeMinDateTimeOffset = timeMin;
                        request.TimeMaxDateTimeOffset = timeMax;
                        request.ShowDeleted = false;
                        request.SingleEvents = true;
                        request.MaxResults = 50;
                        request.OrderBy = EventsResource.ListRequest.OrderByEnum.StartTime;

                        try
                        {
                            var events = await request.ExecuteAsync();
                            foreach (var ev in events.Items)
                            {
                                if (ev.Start == null || ev.End == null) continue;

                                DateTime? start = ev.Start.DateTimeDateTimeOffset?.DateTime ?? (ev.Start.Date != null ? DateTime.Parse(ev.Start.Date) : null);
                                DateTime? end = ev.End.DateTimeDateTimeOffset?.DateTime ?? (ev.End.Date != null ? DateTime.Parse(ev.End.Date) : null);

                                if (start == null || end == null) continue;
                                bool allDay = ev.Start.DateTimeDateTimeOffset == null;
                                if (start.Value < now.Date.AddDays(2) && end.Value > now.Date)
                                    agenda.Add((ev, start.Value, end.Value, allDay));
                                if (allDay) continue;

                                if (end.Value > now)
                                {
                                    allEvents.Add((ev, start.Value, end.Value));
                                }
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            }

            if (allEvents.Count == 0)
            {
                if (waybar)
                    Console.WriteLine(JsonSerializer.Serialize(new { text = "", tooltip = agenda.Count > 0 ? BuildAgenda(agenda, now) : "No scheduled events" },
                        new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
                else
                    Console.WriteLine("No scheduled events");
                return;
            }

            var sortedEvents = allEvents.OrderBy(x => x.Start).ThenBy(x => x.End).ToList();
            var ongoingEvents = sortedEvents.Where(e => e.Start <= now && e.End > now).ToList();

            (Event Event, DateTime Start, DateTime End) nextEvt;
            int otherCount = 0;

            if (ongoingEvents.Any())
            {
                var latestOngoing = ongoingEvents.OrderByDescending(x => x.Start).First();
                var nextDuring = sortedEvents.FirstOrDefault(e => e.Start > now && e.Start < latestOngoing.End);

                if (nextDuring.Event != null)
                {
                    nextEvt = nextDuring;
                    otherCount = ongoingEvents.Count;
                }
                else
                {
                    nextEvt = latestOngoing;
                    otherCount = ongoingEvents.Count - 1;
                }
            }
            else
            {
                nextEvt = sortedEvents.First();
                otherCount = 0;
            }

            var diffDays = (nextEvt.Start.Date - now.Date).Days;
            string dayStr;

            if (nextEvt.Start <= now && now <= nextEvt.End)
            {
                string prefix = otherCount > 0 ? $"+{otherCount} " : "● ";
                dayStr = $"{prefix}Now";
            }
            else
            {
                string prefix = otherCount > 0 ? $"+{otherCount} " : "";
                if (diffDays == 0) dayStr = $"{prefix}Today";
                else if (diffDays == 1) dayStr = $"{prefix}Tomorrow";
                else dayStr = $"{prefix}{nextEvt.Start:dd.MM}";
            }

            string timeStr = $"{nextEvt.Start:HH:mm} - {nextEvt.End:HH:mm}";
            string full = $"{dayStr} | {timeStr} | {nextEvt.Event.Summary}";
            if (!waybar)
            {
                Console.WriteLine(full);
                return;
            }

            // Waybar: only when, the full line goes to the tooltip
            string when;
            string more = otherCount > 0 ? $"+{otherCount} " : "";
            if (nextEvt.Start <= now && now <= nextEvt.End) when = otherCount > 0 ? $"+{otherCount} Now" : "● Now";
            else if (diffDays == 0) when = $"{more}{nextEvt.Start:HH:mm}";
            else if (diffDays == 1) when = $"{more}Tomorrow";
            else when = $"{more}in {diffDays} days";
            string tooltip = agenda.Count > 0 ? BuildAgenda(agenda, now) : full;
            Console.WriteLine(JsonSerializer.Serialize(new { text = when, tooltip },
                new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        }

        // Tooltip: every event of today and tomorrow, grouped by day
        static string BuildAgenda(List<(Event Event, DateTime Start, DateTime End, bool AllDay)> agenda, DateTime now)
        {
            var lines = new List<string>();
            var days = new[] { (now.Date, "Today"), (now.Date.AddDays(1), "Tomorrow") };
            foreach (var (day, title) in days)
            {
                var items = agenda
                    .Where(e => e.Start < day.AddDays(1) && e.End > day)
                    .GroupBy(e => e.Event.Id).Select(g => g.First())
                    .OrderBy(e => e.AllDay ? 0 : 1).ThenBy(e => e.Start).ToList();
                if (lines.Count > 0) lines.Add("");
                lines.Add($"{title} · {day:dd.MM}");
                if (items.Count == 0) { lines.Add("   nothing"); continue; }
                foreach (var e in items)
                {
                    string mark = e.AllDay ? " " : e.End <= now ? "✓" : e.Start <= now ? "●" : " ";
                    string time = e.AllDay ? "all day      " : $"{e.Start:HH:mm}–{e.End:HH:mm}";
                    lines.Add($"{mark}  {time}  {e.Event.Summary}");
                }
            }
            return string.Join("\n", lines);
        }

        static async Task<UserCredential> AuthorizeAsync(string credPath, string tokenPath)
        {
            using (var stream = new FileStream(credPath, FileMode.Open, FileAccess.Read))
            {
                return await GoogleWebAuthorizationBroker.AuthorizeAsync(
                    GoogleClientSecrets.FromStream(stream).Secrets,
                    Scopes,
                    "user",
                    CancellationToken.None,
                    new FileDataStore(tokenPath, true));
            }
        }
    }
}
