using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using StudyPlanner.Data;
using StudyPlanner.Models;

namespace StudyPlanner.Services
{
    public class GoogleCalendarService
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IConfiguration _config;
        private readonly ApplicationDbContext _context;
        private readonly ILogger<GoogleCalendarService> _logger;

        public GoogleCalendarService(
            IHttpClientFactory httpClientFactory,
            IConfiguration config,
            ApplicationDbContext context,
            ILogger<GoogleCalendarService> logger)
        {
            _httpClientFactory = httpClientFactory;
            _config            = config;
            _context           = context;
            _logger            = logger;
        }

        public string GetAuthorizationUrl(int userId)
        {
            var clientId    = _config["GoogleCalendar:ClientId"]    ?? "";
            var redirectUri = _config["GoogleCalendar:RedirectUri"] ?? "";
            const string scope = "https://www.googleapis.com/auth/calendar";

            return "https://accounts.google.com/o/oauth2/v2/auth" +
                   $"?client_id={Uri.EscapeDataString(clientId)}" +
                   $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
                   "&response_type=code" +
                   $"&scope={Uri.EscapeDataString(scope)}" +
                   "&access_type=offline" +
                   "&prompt=consent" +
                   $"&state={Uri.EscapeDataString(userId.ToString())}";
        }

        public async Task<bool> HandleCallbackAsync(string code, int userId)
        {
            var clientId     = _config["GoogleCalendar:ClientId"]     ?? "";
            var clientSecret = _config["GoogleCalendar:ClientSecret"] ?? "";
            var redirectUri  = _config["GoogleCalendar:RedirectUri"]  ?? "";

            var client = _httpClientFactory.CreateClient();
            var response = await client.PostAsync("https://oauth2.googleapis.com/token",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["code"]          = code,
                    ["client_id"]     = clientId,
                    ["client_secret"] = clientSecret,
                    ["redirect_uri"]  = redirectUri,
                    ["grant_type"]    = "authorization_code"
                }));

            if (!response.IsSuccessStatusCode) return false;

            var json = await response.Content.ReadAsStringAsync();
            var root = JsonDocument.Parse(json).RootElement;

            var accessToken  = root.GetProperty("access_token").GetString() ?? "";
            var refreshToken = root.TryGetProperty("refresh_token", out var rt) ? rt.GetString() ?? "" : "";
            var expiresAt    = DateTime.UtcNow.AddSeconds(root.GetProperty("expires_in").GetInt32());

            var existing = await _context.GoogleCalendarTokens.FirstOrDefaultAsync(t => t.UserId == userId);
            if (existing != null)
            {
                existing.AccessToken = accessToken;
                if (!string.IsNullOrEmpty(refreshToken))
                    existing.RefreshToken = refreshToken;
                existing.ExpiresAt = expiresAt;
            }
            else
            {
                _context.GoogleCalendarTokens.Add(new GoogleCalendarToken
                {
                    UserId       = userId,
                    AccessToken  = accessToken,
                    RefreshToken = refreshToken,
                    ExpiresAt    = expiresAt,
                    CreatedAt    = DateTime.UtcNow
                });
            }

            await _context.SaveChangesAsync();
            return true;
        }

        public async Task<bool> IsConnectedAsync(int userId)
            => await _context.GoogleCalendarTokens.AnyAsync(t => t.UserId == userId);

        public async Task<GoogleCalendarToken?> GetTokenAsync(int userId)
        {
            var token = await _context.GoogleCalendarTokens.FirstOrDefaultAsync(t => t.UserId == userId);
            if (token == null) return null;

            if (token.ExpiresAt <= DateTime.UtcNow.AddMinutes(5))
            {
                var refreshed = await RefreshTokenAsync(token);
                if (!refreshed) return null;
            }

            return token;
        }

        private async Task<bool> RefreshTokenAsync(GoogleCalendarToken token)
        {
            var clientId     = _config["GoogleCalendar:ClientId"]     ?? "";
            var clientSecret = _config["GoogleCalendar:ClientSecret"] ?? "";

            var client = _httpClientFactory.CreateClient();
            var response = await client.PostAsync("https://oauth2.googleapis.com/token",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["refresh_token"] = token.RefreshToken,
                    ["client_id"]     = clientId,
                    ["client_secret"] = clientSecret,
                    ["grant_type"]    = "refresh_token"
                }));

            if (!response.IsSuccessStatusCode) return false;

            var json = await response.Content.ReadAsStringAsync();
            var root = JsonDocument.Parse(json).RootElement;

            token.AccessToken = root.GetProperty("access_token").GetString() ?? "";
            token.ExpiresAt   = DateTime.UtcNow.AddSeconds(root.GetProperty("expires_in").GetInt32());

            await _context.SaveChangesAsync();
            return true;
        }

        public async Task<int> SyncTasksAsync(int userId)
        {
            var token = await GetTokenAsync(userId);
            if (token == null) return 0;

            // Load module names for rich event descriptions
            var modules = (await _context.Modules.Where(m => m.UserId == userId).ToListAsync())
                .ToDictionary(m => m.ModuleId, m => m);

            var tasks = await _context.Tasks.Where(t => t.UserId == userId).ToListAsync();
            var taskIds = tasks.Select(t => t.TaskItemId).ToList();
            var reminders = await _context.Reminders
                .Include(r => r.Task)
                .Where(r => taskIds.Contains(r.TaskId))
                .ToListAsync();

            int synced = 0;

            foreach (var task in tasks)
            {
                modules.TryGetValue(task.ModuleId, out var module);
                try
                {
                    var eventId = await SyncTaskEventAsync(token, task, module);
                    if (eventId != null)
                    {
                        task.GoogleCalendarEventId = eventId;
                        synced++;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "[GCal] Skipping task {TaskId} ('{Title}') — Google Calendar API error.", task.TaskItemId, task.Title);
                }
            }

            foreach (var reminder in reminders)
            {
                try
                {
                    var eventId = await SyncReminderEventAsync(token, reminder);
                    if (eventId != null)
                    {
                        reminder.GoogleCalendarEventId = eventId;
                        synced++;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "[GCal] Skipping reminder {ReminderId} — Google Calendar API error.", reminder.ReminderId);
                }
            }

            token.LastSyncedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            return synced;
        }

        private async Task<string?> SyncTaskEventAsync(GoogleCalendarToken token, TaskItem task, Module? module)
        {
            var moduleLabel = module != null
                ? $"{module.ModuleName} ({module.ModuleCode})"
                : "Unknown Module";

            var description = "StudyPlanner Task\n" +
                $"Module: {moduleLabel}\n" +
                $"Priority: {task.Priority}\n" +
                $"Status: {task.Status}" +
                (string.IsNullOrWhiteSpace(task.Description) ? "" : $"\n\n{task.Description}");

            var eventBody = new Dictionary<string, object>
            {
                ["summary"]     = task.Title,
                ["description"] = description,
                ["start"]       = new { date = task.DueDate.ToString("yyyy-MM-dd") },
                ["end"]         = new { date = task.DueDate.AddDays(1).ToString("yyyy-MM-dd") },
                ["reminders"]   = new
                {
                    useDefault = false,
                    overrides  = new[]
                    {
                        new { method = "popup", minutes = 1440 },
                        new { method = "popup", minutes = 60 }
                    }
                },
                ["extendedProperties"] = new Dictionary<string, object>
                {
                    ["private"] = new Dictionary<string, string> { ["studyplanner"] = "true" }
                }
            };

            return await UpsertEvent(token, task.GoogleCalendarEventId, eventBody);
        }

        private async Task<string?> SyncReminderEventAsync(GoogleCalendarToken token, Reminder reminder)
        {
            var taskTitle = reminder.Task?.Title ?? $"Task {reminder.TaskId}";
            var dt    = reminder.ReminderDateTime.ToUniversalTime();
            var dtEnd = dt.AddHours(1);

            var description = "StudyPlanner Reminder\n" +
                $"Task: {taskTitle}\n" +
                $"Time: {reminder.ReminderDateTime.ToLocalTime():ddd, dd MMM yyyy h:mm tt}";

            var eventBody = new Dictionary<string, object>
            {
                ["summary"]      = $"Reminder: {taskTitle}",
                ["description"]  = description,
                ["start"]        = new { dateTime = dt.ToString("yyyy-MM-ddTHH:mm:ssZ"), timeZone = "UTC" },
                ["end"]          = new { dateTime = dtEnd.ToString("yyyy-MM-ddTHH:mm:ssZ"), timeZone = "UTC" },
                // "transparent" = free/available — reminder events must not block time on Google Calendar
                // so they are never picked up as a "busy" slot by conflict detection.
                ["transparency"] = "transparent",
                ["reminders"]    = new
                {
                    useDefault = false,
                    overrides  = new[] { new { method = "popup", minutes = 0 } }
                },
                ["extendedProperties"] = new Dictionary<string, object>
                {
                    ["private"] = new Dictionary<string, string> { ["studyplanner"] = "true" }
                }
            };

            return await UpsertEvent(token, reminder.GoogleCalendarEventId, eventBody);
        }

        // Updates a single task's Google Calendar event plus all reminders linked to it.
        // Uses PUT (update-in-place) when a GoogleCalendarEventId already exists, so no duplicates appear.
        public async Task SyncTaskWithRemindersAsync(int userId, int taskItemId)
        {
            var token = await GetTokenAsync(userId);
            if (token == null)
            {
                _logger.LogWarning("[GCal] No valid token for user {UserId} — skipping sync for task {TaskId}.", userId, taskItemId);
                return;
            }

            var modules = (await _context.Modules.Where(m => m.UserId == userId).ToListAsync())
                .ToDictionary(m => m.ModuleId, m => m);

            var task = await _context.Tasks
                .FirstOrDefaultAsync(t => t.TaskItemId == taskItemId && t.UserId == userId);
            if (task == null) return;

            modules.TryGetValue(task.ModuleId, out var module);

            _logger.LogInformation("[GCal] Updating task '{Title}' (TaskItemId={Id}) in Google Calendar for user {UserId}.", task.Title, task.TaskItemId, userId);
            var taskEventId = await SyncTaskEventAsync(token, task, module);
            if (taskEventId != null)
                task.GoogleCalendarEventId = taskEventId;

            var reminders = await _context.Reminders
                .Include(r => r.Task)
                .Where(r => r.TaskId == taskItemId)
                .ToListAsync();

            foreach (var reminder in reminders)
            {
                _logger.LogInformation("[GCal] Updating reminder (ReminderId={Id}) linked to task {TaskId} in Google Calendar.", reminder.ReminderId, taskItemId);
                var reminderEventId = await SyncReminderEventAsync(token, reminder);
                if (reminderEventId != null)
                    reminder.GoogleCalendarEventId = reminderEventId;
            }

            token.LastSyncedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            _logger.LogInformation("[GCal] Done — task {TaskId} + {Count} reminder(s) synced to Google Calendar (user {UserId}).", taskItemId, reminders.Count, userId);
        }

        private async Task<string?> UpsertEvent(GoogleCalendarToken token, string? existingEventId, object body)
        {
            var client = _httpClientFactory.CreateClient();
            var json = JsonSerializer.Serialize(body);
            const string baseUrl = "https://www.googleapis.com/calendar/v3/calendars/primary/events";

            HttpResponseMessage response;

            if (!string.IsNullOrEmpty(existingEventId))
            {
                using var putReq = new HttpRequestMessage(HttpMethod.Put, $"{baseUrl}/{existingEventId}");
                putReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
                putReq.Content = new StringContent(json, Encoding.UTF8, "application/json");
                response = await client.SendAsync(putReq);

                if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    using var retryReq = new HttpRequestMessage(HttpMethod.Post, baseUrl);
                    retryReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
                    retryReq.Content = new StringContent(json, Encoding.UTF8, "application/json");
                    response = await client.SendAsync(retryReq);
                }
            }
            else
            {
                using var postReq = new HttpRequestMessage(HttpMethod.Post, baseUrl);
                postReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
                postReq.Content = new StringContent(json, Encoding.UTF8, "application/json");
                response = await client.SendAsync(postReq);
            }

            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync();
                _logger.LogError("[GCal] Google Calendar API error {Status} for event '{EventId}': {Body}",
                    (int)response.StatusCode, existingEventId ?? "new", errorBody);
                throw new InvalidOperationException(
                    $"Google Calendar returned {(int)response.StatusCode}. " +
                    "The event may not have been updated. Try 'Sync Now' to push your changes.");
            }

            var responseJson = await response.Content.ReadAsStringAsync();
            var returnedId   = JsonDocument.Parse(responseJson).RootElement.GetProperty("id").GetString();
            _logger.LogInformation("[GCal] Event {EventId} created/updated successfully in Google Calendar.", returnedId);
            return returnedId;
        }

        public async Task DisconnectAsync(int userId)
        {
            var token = await _context.GoogleCalendarTokens.FirstOrDefaultAsync(t => t.UserId == userId);
            if (token != null)
            {
                var client = _httpClientFactory.CreateClient();
                try
                {
                    await client.PostAsync(
                        $"https://oauth2.googleapis.com/revoke?token={Uri.EscapeDataString(token.AccessToken)}",
                        null);
                }
                catch { /* best-effort revocation */ }

                _context.GoogleCalendarTokens.Remove(token);
            }

            var tasks = await _context.Tasks
                .Where(t => t.UserId == userId && t.GoogleCalendarEventId != null)
                .ToListAsync();
            foreach (var t in tasks) t.GoogleCalendarEventId = null;

            var taskIds = await _context.Tasks.Where(t => t.UserId == userId)
                .Select(t => t.TaskItemId).ToListAsync();
            var reminders = await _context.Reminders
                .Where(r => taskIds.Contains(r.TaskId) && r.GoogleCalendarEventId != null)
                .ToListAsync();
            foreach (var r in reminders) r.GoogleCalendarEventId = null;

            await _context.SaveChangesAsync();
        }
    }
}
