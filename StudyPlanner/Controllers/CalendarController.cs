using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StudyPlanner.Data;
using StudyPlanner.Models;
using StudyPlanner.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace StudyPlanner.Controllers
{
    public class CalendarController : AppController
    {
        private readonly ApplicationDbContext _context;
        private readonly GoogleCalendarService _calendarService;
        private readonly CalendarAvailabilityService _availabilityService;
        private readonly int _conflictCheckIntervalMinutes;

        public CalendarController(
            ApplicationDbContext context,
            GoogleCalendarService calendarService,
            CalendarAvailabilityService availabilityService,
            IConfiguration configuration)
        {
            _context = context;
            _calendarService = calendarService;
            _availabilityService = availabilityService;
            _conflictCheckIntervalMinutes = configuration.GetValue<int>("CalendarConflictChecker:IntervalMinutes", 5);
        }

        public async Task<IActionResult> Index()
        {
            var userId      = CurrentUserId;
            var isConnected = await _calendarService.IsConnectedAsync(userId);

            var token = isConnected
                ? await _context.GoogleCalendarTokens.FirstOrDefaultAsync(t => t.UserId == userId)
                : null;

            // Auto-check conflicts when the Calendar Sync page is opened,
            // but only if: connected, auto-check is enabled, and >30 min since last check.
            if (isConnected && (token?.AutoConflictCheckEnabled ?? true))
            {
                var shouldCheck = token?.LastConflictCheckAt == null ||
                                  (DateTime.UtcNow - token.LastConflictCheckAt.Value).TotalMinutes > 30;
                if (shouldCheck)
                    try { await _availabilityService.DetectScheduleConflictsAsync(userId); } catch { }
            }

            var userTaskIds = _context.Tasks.Where(t => t.UserId == userId).Select(t => t.TaskItemId).ToList();

            var previewReminders = _context.Reminders
                .Include(r => r.Task)
                .Where(r => userTaskIds.Contains(r.TaskId))
                .OrderBy(r => r.ReminderDateTime)
                .Take(3)
                .ToList();

            var activeConflicts = isConnected
                ? await _context.CalendarConflicts
                    .Where(c => c.UserId == userId && !c.IsResolved)
                    .OrderBy(c => c.ConflictStart)
                    .Take(10)
                    .ToListAsync()
                : new List<CalendarConflict>();

            ViewBag.IsConnected                    = isConnected;
            ViewBag.LastSyncedAt                   = token?.LastSyncedAt;
            ViewBag.LastConflictCheckAt            = token?.LastConflictCheckAt;
            ViewBag.AutoRescheduleEnabled          = token?.AutoRescheduleEnabled      ?? false;
            ViewBag.AutoConflictCheckEnabled       = token?.AutoConflictCheckEnabled   ?? true;
            ViewBag.ConflictCheckIntervalMinutes   = _conflictCheckIntervalMinutes;
            ViewBag.TaskCount                      = _context.Tasks.Count(t => t.UserId == userId);
            ViewBag.ReminderCount                  = _context.Reminders.Count(r => userTaskIds.Contains(r.TaskId));
            ViewBag.ConflictCount                  = activeConflicts.Count;
            ViewBag.Conflicts                      = activeConflicts;

            if (TempData.ContainsKey("SyncMessage")) ViewBag.SyncMessage = TempData["SyncMessage"];
            if (TempData.ContainsKey("SyncError"))   ViewBag.SyncError   = TempData["SyncError"];

            return View(previewReminders);
        }

        public IActionResult Connect()
        {
            var clientId = HttpContext.RequestServices
                .GetRequiredService<IConfiguration>()["GoogleCalendar:ClientId"];

            if (string.IsNullOrWhiteSpace(clientId) || clientId == "YOUR_CLIENT_ID")
            {
                TempData["SyncError"] = "Google Calendar credentials are not configured yet. Add ClientId and ClientSecret to appsettings.json.";
                return RedirectToAction("Index");
            }

            var url = _calendarService.GetAuthorizationUrl(CurrentUserId);
            return Redirect(url);
        }

        public async Task<IActionResult> Callback(string? code, string? state, string? error)
        {
            if (!string.IsNullOrEmpty(error) || string.IsNullOrEmpty(code))
            {
                TempData["SyncError"] = "Google authorization was denied or failed. Please try again.";
                return RedirectToAction("Index");
            }

            if (!int.TryParse(state, out var stateUserId) || stateUserId != CurrentUserId)
            {
                TempData["SyncError"] = "Invalid authorization state. Please try connecting again.";
                return RedirectToAction("Index");
            }

            var success = await _calendarService.HandleCallbackAsync(code, CurrentUserId);

            TempData[success ? "SyncMessage" : "SyncError"] = success
                ? "Google Calendar connected successfully! Click 'Sync Now' to sync your tasks."
                : "Failed to connect Google Calendar. Please try again.";

            return RedirectToAction("Index");
        }

        [HttpPost]
        public async Task<IActionResult> SyncNow()
        {
            try
            {
                var count = await _calendarService.SyncTasksAsync(CurrentUserId);
                TempData["SyncMessage"] = count == 0
                    ? "Sync complete — no items to sync yet. Add tasks or reminders first."
                    : $"Sync complete — {count} item(s) synced to Google Calendar. " +
                      "Open Google Calendar on your phone (using the same Google account) to view your StudyPlanner events.";

                // Run conflict detection in the background after sync (don't block the redirect)
                _ = Task.Run(async () =>
                {
                    try { await _availabilityService.DetectScheduleConflictsAsync(CurrentUserId); } catch { }
                });
            }
            catch (Exception ex)
            {
                TempData["SyncError"] = $"Sync failed: {ex.Message}";
            }

            return RedirectToAction("Index");
        }

        [HttpPost]
        public async Task<IActionResult> CheckConflictsNow()
        {
            try
            {
                var count = await _availabilityService.DetectScheduleConflictsAsync(CurrentUserId);
                TempData["SyncMessage"] = count == 0
                    ? "Conflict check complete — no new conflicts found."
                    : $"Conflict check complete — {count} new conflict(s) found with your Google Calendar.";
            }
            catch (Exception ex)
            {
                TempData["SyncError"] = $"Conflict check failed: {ex.Message}";
            }

            return RedirectToAction("Index");
        }

        // Same as CheckConflictsNow but redirects back to ViewCalendar so the user
        // can immediately see the updated conflict state without leaving the calendar.
        [HttpPost]
        public async Task<IActionResult> RefreshConflictsNow()
        {
            try
            {
                var count = await _availabilityService.DetectScheduleConflictsAsync(CurrentUserId);
                TempData["ConflictRefreshMessage"] = count == 0
                    ? "Conflict check complete — no new conflicts found."
                    : $"Conflict check complete — {count} new conflict(s) detected.";
            }
            catch (Exception ex)
            {
                TempData["ConflictRefreshError"] = $"Conflict check failed: {ex.Message}";
            }

            return RedirectToAction("ViewCalendar");
        }

        [HttpPost]
        public async Task<IActionResult> ToggleAutoReschedule()
        {
            var token = await _context.GoogleCalendarTokens
                .FirstOrDefaultAsync(t => t.UserId == CurrentUserId);
            if (token == null)
                return Json(new { success = false });

            token.AutoRescheduleEnabled = !token.AutoRescheduleEnabled;
            await _context.SaveChangesAsync();
            return Json(new { success = true, enabled = token.AutoRescheduleEnabled });
        }

        [HttpPost]
        public async Task<IActionResult> ToggleAutoConflictCheck()
        {
            var token = await _context.GoogleCalendarTokens
                .FirstOrDefaultAsync(t => t.UserId == CurrentUserId);
            if (token == null)
                return Json(new { success = false });

            token.AutoConflictCheckEnabled = !token.AutoConflictCheckEnabled;
            await _context.SaveChangesAsync();
            return Json(new { success = true, enabled = token.AutoConflictCheckEnabled });
        }

        [HttpPost]
        public async Task<IActionResult> IgnoreConflict(int conflictId)
        {
            var conflict = await _context.CalendarConflicts
                .FirstOrDefaultAsync(c => c.CalendarConflictId == conflictId && c.UserId == CurrentUserId);
            if (conflict != null)
            {
                conflict.Status = "Ignored";
                conflict.IsResolved = true;
                await _context.SaveChangesAsync();
            }
            return RedirectToAction("ViewCalendar");
        }

        [HttpPost]
        public async Task<IActionResult> AcceptSuggestion(int conflictId)
        {
            var userId = CurrentUserId;

            var conflict = await _context.CalendarConflicts
                .FirstOrDefaultAsync(c => c.CalendarConflictId == conflictId && c.UserId == userId);

            if (conflict == null || !conflict.SuggestedNewStart.HasValue)
                return RedirectToAction("ViewCalendar");

            string rescheduleMessage;

            if (conflict.StudyPlannerItemType == "Task" && conflict.TaskItemId.HasValue)
            {
                // Step 1: Load task explicitly (same as Task Edit POST — not via navigation property)
                var task = await _context.Tasks
                    .FirstOrDefaultAsync(t => t.TaskItemId == conflict.TaskItemId.Value && t.UserId == userId);

                if (task == null)
                    return RedirectToAction("ViewCalendar");

                var newDueDateUtc = DateTime.SpecifyKind(conflict.SuggestedNewStart.Value.Date, DateTimeKind.Utc);
                task.DueDate = newDueDateUtc;

                // Step 2: Save task date change (separate SaveChanges, same as Task Edit)
                await _context.SaveChangesAsync();

                // Step 3: Update linked reminders to one day before the new task date
                var linkedReminders = await _context.Reminders
                    .Where(r => r.TaskId == task.TaskItemId)
                    .ToListAsync();
                foreach (var r in linkedReminders)
                    r.ReminderDateTime = ComputeReminderDateTime(newDueDateUtc, r.ReminderDateTime);
                if (linkedReminders.Any())
                    await _context.SaveChangesAsync();

                // Step 4: Mark conflict resolved (separate SaveChanges, same as Task Edit)
                conflict.Status     = "Resolved";
                conflict.IsResolved = true;
                await _context.SaveChangesAsync();

                // Step 5: Push task + reminders to Google Calendar (awaited, not fire-and-forget)
                var isConnected = await _calendarService.IsConnectedAsync(userId);
                if (isConnected)
                {
                    try
                    {
                        await _calendarService.SyncTaskWithRemindersAsync(userId, task.TaskItemId);
                        rescheduleMessage = "Task, reminder, and Google Calendar updated successfully.";
                    }
                    catch (Exception ex)
                    {
                        rescheduleMessage = $"Rescheduled in StudyPlanner, but Google Calendar could not be updated: {ex.Message} " +
                                            "Use 'Sync Now' on the Calendar Sync page to push the change.";
                    }
                }
                else
                {
                    rescheduleMessage = "Rescheduled in StudyPlanner. Connect Google Calendar to also update your phone.";
                }

                // Step 6: Re-run conflict detection (same as Task Edit — catches any remaining conflicts)
                try { await _availabilityService.DetectScheduleConflictsAsync(userId); } catch { }
            }
            else if (conflict.StudyPlannerItemType == "Reminder" && conflict.ReminderId.HasValue)
            {
                var reminder = await _context.Reminders
                    .FirstOrDefaultAsync(r => r.ReminderId == conflict.ReminderId.Value);

                if (reminder != null)
                {
                    reminder.ReminderDateTime = conflict.SuggestedNewStart.Value;
                    await _context.SaveChangesAsync();
                }

                conflict.Status     = "Resolved";
                conflict.IsResolved = true;
                await _context.SaveChangesAsync();

                rescheduleMessage = "Reminder rescheduled successfully.";
            }
            else
            {
                return RedirectToAction("ViewCalendar");
            }

            TempData["RescheduleMessage"] = rescheduleMessage;
            return RedirectToAction("ViewCalendar");
        }

        [HttpPost]
        public async Task<IActionResult> Disconnect()
        {
            await _calendarService.DisconnectAsync(CurrentUserId);
            TempData["SyncMessage"] = "Google Calendar disconnected. Your Google Calendar events were not deleted.";
            return RedirectToAction("Index");
        }

        public async Task<IActionResult> ViewCalendar()
        {
            var userId = CurrentUserId;
            var isConnected = await _calendarService.IsConnectedAsync(userId);

            if (isConnected)
            {
                var token = await _context.GoogleCalendarTokens
                    .FirstOrDefaultAsync(t => t.UserId == userId);

                // Auto-check on ViewCalendar open (if enabled and >1 min since last check)
                if (token?.AutoConflictCheckEnabled ?? true)
                {
                    var shouldCheck = token?.LastConflictCheckAt == null ||
                                      (DateTime.UtcNow - token.LastConflictCheckAt.Value).TotalMinutes > 1;
                    if (shouldCheck)
                        try { await _availabilityService.DetectScheduleConflictsAsync(userId); } catch { }
                }
            }

            var conflicts = await _context.CalendarConflicts
                .Where(c => c.UserId == userId && !c.IsResolved)
                .OrderBy(c => c.ConflictStart)
                .Take(20)
                .ToListAsync();

            ViewBag.Conflicts = conflicts;

            if (TempData.ContainsKey("RescheduleMessage"))
                ViewBag.RescheduleMessage = TempData["RescheduleMessage"];

            if (TempData.ContainsKey("ConflictRefreshMessage"))
                ViewBag.ConflictRefreshMessage = TempData["ConflictRefreshMessage"];

            if (TempData.ContainsKey("ConflictRefreshError"))
                ViewBag.ConflictRefreshError = TempData["ConflictRefreshError"];

            return View();
        }

        [HttpGet]
        public async Task<IActionResult> GetCalendarEvents(string start, string end)
        {
            var userId = CurrentUserId;

            // FullCalendar sends ISO strings with a timezone offset (e.g. "2026-05-01T00:00:00+01:00").
            // DateTimeOffset.TryParse preserves the offset; .UtcDateTime gives the correct UTC boundary.
            if (!DateTimeOffset.TryParse(start, out var startOffset) ||
                !DateTimeOffset.TryParse(end, out var endOffset))
                return BadRequest("Invalid date range.");

            var startDate = startOffset.UtcDateTime;
            var endDate   = endOffset.UtcDateTime;

            var events = new List<object>();

            // Tasks (all-day events on due date)
            var tasks = await _context.Tasks
                .Where(t => t.UserId == userId && t.DueDate >= startDate && t.DueDate <= endDate)
                .ToListAsync();

            foreach (var task in tasks)
            {
                events.Add(new
                {
                    id = $"task-{task.TaskItemId}",
                    title = task.Title,
                    start = task.DueDate.ToString("yyyy-MM-dd"),
                    allDay = true,
                    color = "#3b82f6",
                    extendedProps = new { type = "task", description = task.Description ?? "" }
                });
            }

            // Reminders (timed events)
            var allTaskIds = await _context.Tasks
                .Where(t => t.UserId == userId)
                .Select(t => t.TaskItemId)
                .ToListAsync();

            var reminders = await _context.Reminders
                .Include(r => r.Task)
                .Where(r => allTaskIds.Contains(r.TaskId)
                            && r.ReminderDateTime >= startDate
                            && r.ReminderDateTime <= endDate)
                .ToListAsync();

            foreach (var reminder in reminders)
            {
                var dt = reminder.ReminderDateTime.ToUniversalTime();
                events.Add(new
                {
                    id = $"reminder-{reminder.ReminderId}",
                    title = $"Reminder: {reminder.Task?.Title ?? "Task"}",
                    start = dt.ToString("yyyy-MM-ddTHH:mm:ssZ"),
                    end = dt.AddHours(1).ToString("yyyy-MM-ddTHH:mm:ssZ"),
                    color = "#f59e0b",
                    extendedProps = new { type = "reminder" }
                });
            }

            // Google Calendar events (if connected)
            var isConnected = await _calendarService.IsConnectedAsync(userId);
            if (isConnected)
            {
                try
                {
                    var googleEvents = await _availabilityService.GetBusyEventsAsync(userId, startDate, endDate);
                    foreach (var ge in googleEvents)
                    {
                        if (ge.AllDay)
                        {
                            events.Add(new
                            {
                                id = $"google-{ge.Id}",
                                title = ge.Summary,
                                start = ge.Start.ToString("yyyy-MM-dd"),
                                end = ge.End.ToString("yyyy-MM-dd"),   // exclusive end preserved — FullCalendar handles it the same way as Google
                                allDay = true,
                                color = "#10b981",
                                extendedProps = new { type = "google" }
                            });
                        }
                        else
                        {
                            events.Add(new
                            {
                                id = $"google-{ge.Id}",
                                title = ge.Summary,
                                start = ge.Start.ToString("yyyy-MM-ddTHH:mm:ssZ"),
                                end = ge.End.ToString("yyyy-MM-ddTHH:mm:ssZ"),
                                color = "#10b981",
                                extendedProps = new { type = "google" }
                            });
                        }
                    }
                }
                catch { /* best-effort: don't fail the whole calendar if Google API is unavailable */ }
            }

            // Active conflicts as red overlay events
            var conflicts = await _context.CalendarConflicts
                .Where(c => c.UserId == userId
                            && !c.IsResolved
                            && c.ConflictStart >= startDate
                            && c.ConflictStart <= endDate)
                .ToListAsync();

            foreach (var conflict in conflicts)
            {
                var label = conflict.StudyPlannerTitle.Length > 0
                    ? conflict.StudyPlannerTitle
                    : conflict.Reminder?.Task?.Title ?? "Study Session";

                if (conflict.ConflictEnd > conflict.ConflictStart)
                {
                    events.Add(new
                    {
                        id = $"conflict-{conflict.CalendarConflictId}",
                        title = $"⚠ CONFLICT: {label}",
                        start = conflict.ConflictStart.ToString("yyyy-MM-ddTHH:mm:ssZ"),
                        end = conflict.ConflictEnd.ToString("yyyy-MM-ddTHH:mm:ssZ"),
                        color = "#ef4444",
                        extendedProps = new { type = "conflict", conflictWith = conflict.ConflictingEventTitle }
                    });
                }
                else
                {
                    events.Add(new
                    {
                        id = $"conflict-{conflict.CalendarConflictId}",
                        title = $"⚠ CONFLICT: {label}",
                        start = conflict.ConflictStart.ToString("yyyy-MM-dd"),
                        allDay = true,
                        color = "#ef4444",
                        extendedProps = new { type = "conflict", conflictWith = conflict.ConflictingEventTitle }
                    });
                }
            }

            return Json(events);
        }

        // AJAX: check whether a specific calendar date conflicts with any Google Calendar event.
        // Returns { hasConflict, conflictingEvent?, suggestedDate?, suggestedLabel? }
        // Called by the Task Edit page before the form is submitted.
        [HttpGet]
        public async Task<IActionResult> CheckDateConflict(string date)
        {
            if (!DateTime.TryParse(date, out var parsedDate))
                return Json(new { hasConflict = false });

            var userId      = CurrentUserId;
            var isConnected = await _calendarService.IsConnectedAsync(userId);
            if (!isConnected)
                return Json(new { hasConflict = false });

            try
            {
                var dayStart = DateTime.SpecifyKind(parsedDate.Date, DateTimeKind.Utc);
                // Fetch events for the selected day plus the next 14 days so we can suggest a free day
                var busyEvents = await _availabilityService.GetBusyEventsAsync(
                    userId, dayStart, dayStart.AddDays(15));

                // Check whether any busy event covers the selected date
                var conflict = busyEvents.FirstOrDefault(e =>
                    e.AllDay
                        ? parsedDate.Date >= e.Start.Date && parsedDate.Date < e.End.Date
                        : e.Start.Date == parsedDate.Date);

                if (conflict == null)
                    return Json(new { hasConflict = false });

                // Find the next free day within 14 days after the selected date
                DateTime? suggested = null;
                for (int i = 1; i <= 14; i++)
                {
                    var candidate = parsedDate.Date.AddDays(i);
                    var isBusy   = busyEvents.Any(e =>
                        e.AllDay
                            ? candidate >= e.Start.Date && candidate < e.End.Date
                            : e.Start.Date == candidate);
                    if (!isBusy) { suggested = candidate; break; }
                }

                return Json(new
                {
                    hasConflict      = true,
                    conflictingEvent = conflict.Summary,
                    suggestedDate    = suggested?.ToString("yyyy-MM-dd"),
                    suggestedLabel   = suggested?.ToString("ddd, dd MMM yyyy")
                });
            }
            catch
            {
                // If Google Calendar is unreachable, don't block the save
                return Json(new { hasConflict = false });
            }
        }

        // AJAX: check whether a proposed date/time window overlaps any Google Calendar event.
        // Returns { isFree, conflictingEvent? } — called by the "Choose Date" modal in ViewCalendar.
        [HttpGet]
        public async Task<IActionResult> CheckTimeConflict(string proposedStart, string proposedEnd)
        {
            if (!DateTime.TryParse(proposedStart, out var parsedStart) ||
                !DateTime.TryParse(proposedEnd, out var parsedEnd))
                return Json(new { isFree = true });

            var isConnected = await _calendarService.IsConnectedAsync(CurrentUserId);
            if (!isConnected)
                return Json(new { isFree = true });

            try
            {
                // Treat the browser-supplied local datetime as local time and convert to UTC for comparison
                var startUtc = DateTime.SpecifyKind(parsedStart, DateTimeKind.Local).ToUniversalTime();
                var endUtc   = DateTime.SpecifyKind(parsedEnd,   DateTimeKind.Local).ToUniversalTime();

                var busy = await _availabilityService.GetBusyEventsAsync(
                    CurrentUserId, startUtc.AddHours(-1), endUtc.AddHours(1));

                var clash = busy.FirstOrDefault(e => e.Start < endUtc && e.End > startUtc);
                if (clash != null)
                    return Json(new { isFree = false, conflictingEvent = clash.Summary });

                return Json(new { isFree = true });
            }
            catch
            {
                // If the Google Calendar API is unreachable, don't block the student
                return Json(new { isFree = true, warning = "Google Calendar check unavailable." });
            }
        }

        // AJAX: save a student-chosen reschedule date/time for a conflict.
        // Updates the task (and any linked reminders), marks the conflict resolved,
        // then pushes the changes to Google Calendar so the phone calendar updates.
        [HttpPost]
        public async Task<IActionResult> RescheduleConflict(
            int conflictId, string newDate, string newStartTime = "09:00", string newEndTime = "10:00")
        {
            var conflict = await _context.CalendarConflicts
                .Include(c => c.Task)
                .Include(c => c.Reminder)
                .FirstOrDefaultAsync(c => c.CalendarConflictId == conflictId && c.UserId == CurrentUserId);

            if (conflict == null)
                return Json(new { success = false, error = "Conflict not found." });

            try
            {
                int? syncTaskId = null;

                if (conflict.StudyPlannerItemType == "Task" && conflict.Task != null)
                {
                    var newDueDateUtc = DateTime.SpecifyKind(DateTime.Parse(newDate), DateTimeKind.Utc);

                    // Move the task
                    conflict.Task.DueDate = newDueDateUtc;

                    // Recalculate each linked reminder based on the NEW task date (one day before),
                    // not by offsetting from the old reminder date.
                    var linkedReminders = await _context.Reminders
                        .Where(r => r.TaskId == conflict.Task.TaskItemId)
                        .ToListAsync();
                    foreach (var r in linkedReminders)
                        r.ReminderDateTime = ComputeReminderDateTime(newDueDateUtc, r.ReminderDateTime);

                    syncTaskId = conflict.Task.TaskItemId;
                }
                else if (conflict.StudyPlannerItemType == "Reminder" && conflict.Reminder != null)
                {
                    // For a reminder-only conflict, update the reminder date+time to what the student picked
                    conflict.Reminder.ReminderDateTime = DateTime.Parse($"{newDate} {newStartTime}");
                }

                conflict.Status     = "Resolved";
                conflict.IsResolved = true;
                await _context.SaveChangesAsync();

                // Push updated event(s) to Google Calendar immediately (awaited, not fire-and-forget).
                // Fire-and-forget with scoped services causes ObjectDisposedException after the
                // HTTP request completes — the DI scope is gone before the background task runs.
                var userId = CurrentUserId;
                var isConnected = await _calendarService.IsConnectedAsync(userId);

                if (isConnected)
                {
                    try
                    {
                        if (syncTaskId.HasValue)
                            await _calendarService.SyncTaskWithRemindersAsync(userId, syncTaskId.Value);
                        else
                            await _calendarService.SyncTasksAsync(userId);

                        return Json(new { success = true, googleError = (string?)null });
                    }
                    catch (Exception ex)
                    {
                        return Json(new
                        {
                            success     = true,
                            googleError = $"Saved in StudyPlanner, but Google Calendar could not be updated: {ex.Message} " +
                                          "Use 'Sync Now' on the Calendar Sync page."
                        });
                    }
                }

                return Json(new { success = true, googleError = (string?)null });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, error = ex.Message });
            }
        }

        public IActionResult ExportICS()
        {
            var userId      = CurrentUserId;
            var tasks       = _context.Tasks.Where(t => t.UserId == userId).ToList();
            var userTaskIds = tasks.Select(t => t.TaskItemId).ToList();
            var reminders   = _context.Reminders.Where(r => userTaskIds.Contains(r.TaskId)).ToList();

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("BEGIN:VCALENDAR");
            sb.AppendLine("VERSION:2.0");
            sb.AppendLine("PRODID:-//StudyPlanner//EN");
            sb.AppendLine("CALSCALE:GREGORIAN");
            sb.AppendLine("METHOD:PUBLISH");

            foreach (var task in tasks)
            {
                var dt  = task.DueDate.ToUniversalTime();
                var uid = $"task-{task.TaskItemId}@studyplanner";
                sb.AppendLine("BEGIN:VEVENT");
                sb.AppendLine($"UID:{uid}");
                sb.AppendLine($"DTSTART;VALUE=DATE:{dt:yyyyMMdd}");
                sb.AppendLine($"DTEND;VALUE=DATE:{dt.AddDays(1):yyyyMMdd}");
                sb.AppendLine($"SUMMARY:{EscapeICS(task.Title)}");
                sb.AppendLine($"DESCRIPTION:{EscapeICS(task.Description)}");
                sb.AppendLine($"CATEGORIES:{EscapeICS(task.Priority ?? "Normal")}");
                sb.AppendLine("END:VEVENT");
            }

            foreach (var reminder in reminders)
            {
                var dt        = reminder.ReminderDateTime.ToUniversalTime();
                var uid       = $"reminder-{reminder.ReminderId}@studyplanner";
                var taskTitle = _context.Tasks.Where(t => t.TaskItemId == reminder.TaskId)
                    .Select(t => t.Title).FirstOrDefault() ?? "Task " + reminder.TaskId;
                sb.AppendLine("BEGIN:VEVENT");
                sb.AppendLine($"UID:{uid}");
                sb.AppendLine($"DTSTART:{dt:yyyyMMddTHHmmssZ}");
                sb.AppendLine($"DTEND:{dt.AddHours(1):yyyyMMddTHHmmssZ}");
                sb.AppendLine($"SUMMARY:Reminder: {EscapeICS(taskTitle)}");
                sb.AppendLine("BEGIN:VALARM");
                sb.AppendLine("TRIGGER:-PT0M");
                sb.AppendLine("ACTION:DISPLAY");
                sb.AppendLine($"DESCRIPTION:StudyPlanner reminder for {EscapeICS(taskTitle)}");
                sb.AppendLine("END:VALARM");
                sb.AppendLine("END:VEVENT");
            }

            sb.AppendLine("END:VCALENDAR");

            var bytes = System.Text.Encoding.UTF8.GetBytes(sb.ToString());
            return File(bytes, "text/calendar", "studyplanner-schedule.ics");
        }

        private static string EscapeICS(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,")
                        .Replace("\n", "\\n").Replace("\r", "");
        }

        // Rule: reminder = one day before the new task date, at the same time-of-day.
        // If the stored reminder has no specific time (midnight), default to 9 AM.
        // No past-date adjustments — the date must always be exactly NewTaskDate - 1 day.
        private static DateTime ComputeReminderDateTime(DateTime newTaskDateUtc, DateTime oldReminderDateTime)
        {
            var originalTime = oldReminderDateTime.TimeOfDay == TimeSpan.Zero
                ? TimeSpan.FromHours(9)
                : oldReminderDateTime.TimeOfDay;
            var reminderDay = newTaskDateUtc.Date.AddDays(-1);
            return DateTime.SpecifyKind(reminderDay.Add(originalTime), DateTimeKind.Utc);
        }
    }
}
