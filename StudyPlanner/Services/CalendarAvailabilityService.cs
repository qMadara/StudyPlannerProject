using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using StudyPlanner.Data;
using StudyPlanner.Models;

namespace StudyPlanner.Services
{
    public class GoogleCalendarEvent
    {
        public string Id { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;
        public DateTime Start { get; set; }
        public DateTime End { get; set; }
        public bool AllDay { get; set; }
    }

    public class CalendarAvailabilityService
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ApplicationDbContext _context;
        private readonly GoogleCalendarService _calendarService;
        private readonly ILogger<CalendarAvailabilityService> _logger;

        public CalendarAvailabilityService(
            IHttpClientFactory httpClientFactory,
            ApplicationDbContext context,
            GoogleCalendarService calendarService,
            ILogger<CalendarAvailabilityService> logger)
        {
            _httpClientFactory = httpClientFactory;
            _context = context;
            _calendarService = calendarService;
            _logger = logger;
        }

        public async Task<List<GoogleCalendarEvent>> GetBusyEventsAsync(int userId, DateTime startDate, DateTime endDate)
        {
            var token = await _calendarService.GetTokenAsync(userId);
            if (token == null) return new List<GoogleCalendarEvent>();

            var client = _httpClientFactory.CreateClient();
            var timeMin = startDate.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ");
            var timeMax = endDate.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ");

            using var request = new HttpRequestMessage(HttpMethod.Get,
                "https://www.googleapis.com/calendar/v3/calendars/primary/events" +
                $"?timeMin={Uri.EscapeDataString(timeMin)}&timeMax={Uri.EscapeDataString(timeMax)}" +
                "&singleEvents=true&orderBy=startTime&maxResults=250");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

            var response = await client.SendAsync(request);
            if (!response.IsSuccessStatusCode) return new List<GoogleCalendarEvent>();

            var json = await response.Content.ReadAsStringAsync();
            var root = JsonDocument.Parse(json).RootElement;

            var events = new List<GoogleCalendarEvent>();
            if (!root.TryGetProperty("items", out var items)) return events;

            foreach (var item in items.EnumerateArray())
            {
                var summary = item.TryGetProperty("summary", out var s) ? s.GetString() ?? "" : "(No title)";

                // Skip our own synced events — check extendedProperties first (new style),
                // then fall back to old title prefixes for any un-re-synced events.
                var isOurEvent = false;
                if (item.TryGetProperty("extendedProperties", out var extProps) &&
                    extProps.TryGetProperty("private", out var priv) &&
                    priv.TryGetProperty("studyplanner", out var spFlag) &&
                    spFlag.GetString() == "true")
                {
                    isOurEvent = true;
                }
                if (isOurEvent || summary.StartsWith("[StudyPlanner]") || summary.StartsWith("[Reminder]"))
                    continue;

                var eventId = item.TryGetProperty("id", out var idProp) ? idProp.GetString() ?? "" : "";
                bool allDay = false;
                DateTime start, end;

                if (!item.TryGetProperty("start", out var startProp)) continue;
                if (!item.TryGetProperty("end", out var endProp)) continue;

                // dateTime fields carry a timezone offset (e.g. +01:00 for BST).
                // DateTimeOffset.Parse preserves that offset; .UtcDateTime gives the correct UTC instant.
                //
                // date-only fields (all-day events) are bare calendar dates with no time/offset.
                // DateTime.SpecifyKind(..., Utc) declares it as UTC midnight so the date is preserved.
                if (startProp.TryGetProperty("dateTime", out var startDt))
                    start = DateTimeOffset.Parse(startDt.GetString()!).UtcDateTime;
                else if (startProp.TryGetProperty("date", out var startD))
                {
                    start = DateTime.SpecifyKind(DateTime.Parse(startD.GetString()!), DateTimeKind.Utc);
                    allDay = true;
                }
                else continue;

                if (endProp.TryGetProperty("dateTime", out var endDt))
                    end = DateTimeOffset.Parse(endDt.GetString()!).UtcDateTime;
                else if (endProp.TryGetProperty("date", out var endD))
                    end = DateTime.SpecifyKind(DateTime.Parse(endD.GetString()!), DateTimeKind.Utc);
                else continue;

                events.Add(new GoogleCalendarEvent
                {
                    Id = eventId,
                    Summary = summary,
                    Start = start,
                    End = end,
                    AllDay = allDay
                });
            }

            return events;
        }

        public async Task<List<(DateTime Start, DateTime End)>> FindFreeStudySlotsAsync(
            int userId, DateTime startDate, DateTime endDate, double requiredHours)
        {
            var busyEvents = await GetBusyEventsAsync(userId, startDate, endDate);
            var slots = new List<(DateTime Start, DateTime End)>();
            double hoursFound = 0;

            var current = startDate.Date.AddHours(8);
            var limit = endDate.Date.AddHours(22);

            while (current < limit && hoursFound < requiredHours)
            {
                var slotEnd = current.AddHours(2);
                if (slotEnd > limit) break;

                var hasConflict = busyEvents.Any(e => e.Start < slotEnd && e.End > current && !e.AllDay);
                if (!hasConflict)
                {
                    slots.Add((current, slotEnd));
                    hoursFound += 2;
                }

                current = current.AddHours(2);
            }

            return slots;
        }

        public async Task<int> DetectScheduleConflictsAsync(int userId)
        {
            var now = DateTime.UtcNow;
            // Use today's midnight as the window start so all-day events starting today are included
            var windowStart = now.Date;
            var lookAhead   = windowStart.AddDays(30);

            var busyEvents = await GetBusyEventsAsync(userId, windowStart, lookAhead);
            _logger.LogInformation(
                "[ConflictCheck] User {UserId}: fetched {EventCount} Google Calendar event(s) ({From} to {To})",
                userId, busyEvents.Count,
                windowStart.ToString("yyyy-MM-dd"), lookAhead.ToString("yyyy-MM-dd"));

            // Load all upcoming tasks for this user
            var tasks = await _context.Tasks
                .Where(t => t.UserId == userId && t.DueDate >= windowStart && t.DueDate <= lookAhead)
                .ToListAsync();

            // Load all existing conflicts for upsert logic
            var existingConflicts = await _context.CalendarConflicts
                .Where(c => c.UserId == userId)
                .ToListAsync();

            // Active task-based conflicts whose ConflictStart falls inside our detection window.
            // These are the only ones we can authoritatively verify this run.
            var conflictsInWindow = existingConflicts
                .Where(c => !c.IsResolved
                         && c.Status == "Active"
                         && c.ReminderId == null
                         && c.ConflictStart >= windowStart
                         && c.ConflictStart <= lookAhead)
                .ToList();

            _logger.LogInformation(
                "[ConflictCheck] User {UserId}: {Count} active task conflict(s) in detection window before cleanup",
                userId, conflictsInWindow.Count);

            // Reminders are notification-only — they are not study sessions and should never
            // be treated as busy time. Auto-resolve any existing reminder-based conflicts.
            foreach (var c in existingConflicts.Where(c => !c.IsResolved && c.ReminderId != null))
            {
                c.IsResolved = true;
                c.Status = "Resolved";
            }

            int newConflictCount = 0;
            // Track conflict IDs that are still valid this run so we can remove stale ones afterwards
            var reconfirmedConflictIds = new HashSet<int>();
            // Track task IDs with active conflicts so we can set NeedsRescheduling
            var tasksWithActiveConflicts = new HashSet<int>();

            foreach (var ge in busyEvents)
            {
                // ── Tasks ───────────────────────────────────────────────────────
                foreach (var task in tasks)
                {
                    bool isConflict;
                    if (ge.AllDay)
                    {
                        // Google all-day end is exclusive: "2026-05-20" means last day is May 19
                        isConflict = task.DueDate.Date >= ge.Start.Date && task.DueDate.Date < ge.End.Date;
                    }
                    else
                    {
                        // Timed event: flag if task due date falls on the same calendar day
                        isConflict = task.DueDate.Date == ge.Start.Date;
                    }

                    if (!isConflict) continue;

                    var existing = existingConflicts.FirstOrDefault(c =>
                        c.GoogleCalendarEventId == ge.Id &&
                        c.TaskItemId == task.TaskItemId &&
                        c.ReminderId == null);

                    if (existing != null)
                    {
                        // Ignored conflicts are kept as-is; mark them re-confirmed so they aren't stale-resolved
                        reconfirmedConflictIds.Add(existing.CalendarConflictId);
                        if (existing.Status == "Ignored") continue;

                        existing.ConflictStart = ge.Start;
                        existing.ConflictEnd = ge.End;
                        existing.ConflictingEventTitle = ge.Summary;
                        existing.IsResolved = false;
                        existing.Status = "Active";
                        existing.StudyPlannerTitle = task.Title;
                        existing.StudyPlannerItemType = "Task";
                        tasksWithActiveConflicts.Add(task.TaskItemId);
                    }
                    else
                    {
                        var suggested = FindSuggestedDate(task.DueDate, busyEvents);
                        _context.CalendarConflicts.Add(new CalendarConflict
                        {
                            UserId = userId,
                            TaskItemId = task.TaskItemId,
                            StudyPlannerItemType = "Task",
                            StudyPlannerTitle = task.Title,
                            GoogleCalendarEventId = ge.Id,
                            ConflictingEventTitle = ge.Summary,
                            ConflictStart = ge.Start,
                            ConflictEnd = ge.End,
                            SuggestedNewStart = suggested,
                            SuggestedNewEnd = suggested?.AddDays(1),
                            IsResolved = false,
                            Status = "Active",
                            DetectedAt = now
                        });
                        tasksWithActiveConflicts.Add(task.TaskItemId);
                        newConflictCount++;
                    }
                }
            }

            // Any in-window conflict that was NOT re-confirmed is now stale:
            // either the Google Calendar event was deleted/moved, or the task's due date
            // was changed so it no longer overlaps the event.
            int staleCount = 0;
            foreach (var c in conflictsInWindow.Where(c => !reconfirmedConflictIds.Contains(c.CalendarConflictId)))
            {
                _logger.LogInformation(
                    "[ConflictCheck] Resolving stale conflict #{Id}: '{StudyTitle}' vs '{GCalEvent}' (GoogleEventId: {EventId})",
                    c.CalendarConflictId, c.StudyPlannerTitle, c.ConflictingEventTitle,
                    c.GoogleCalendarEventId ?? "(null)");
                c.IsResolved = true;
                c.Status = "Resolved";
                staleCount++;
            }

            var activeAfterCount = conflictsInWindow.Count(c => !c.IsResolved) + newConflictCount;
            _logger.LogInformation(
                "[ConflictCheck] User {UserId}: {NewCount} new, {StaleCount} stale resolved, {ActiveCount} active after cleanup",
                userId, newConflictCount, staleCount, activeAfterCount);

            // Sync the NeedsRescheduling flag on every task for this user.
            // Tasks in tasksWithActiveConflicts get flagged; all others are cleared.
            // We only write to the DB if the flag actually needs to change.
            var allUserTasks = await _context.Tasks
                .Where(t => t.UserId == userId)
                .ToListAsync();
            foreach (var t in allUserTasks)
            {
                var shouldFlag = tasksWithActiveConflicts.Contains(t.TaskItemId);
                if (t.NeedsRescheduling != shouldFlag)
                    t.NeedsRescheduling = shouldFlag;
            }

            var token = await _context.GoogleCalendarTokens
                .FirstOrDefaultAsync(t => t.UserId == userId);
            if (token != null) token.LastConflictCheckAt = now;

            await _context.SaveChangesAsync();
            return newConflictCount;
        }

        // Returns the first UTC-midnight date in the next 14 days with no Google event covering it.
        private static DateTime? FindSuggestedDate(DateTime afterDate, List<GoogleCalendarEvent> busyEvents)
        {
            for (int i = 1; i <= 14; i++)
            {
                var candidate = afterDate.Date.AddDays(i);
                var hasConflict = busyEvents.Any(e =>
                    e.AllDay
                        ? candidate >= e.Start.Date && candidate < e.End.Date
                        : e.Start.Date == candidate);
                if (!hasConflict)
                    return DateTime.SpecifyKind(candidate, DateTimeKind.Utc);
            }
            return null;
        }

    }
}
