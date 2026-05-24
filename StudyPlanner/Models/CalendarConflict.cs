using System;

namespace StudyPlanner.Models
{
    public class CalendarConflict
    {
        public int CalendarConflictId { get; set; }
        public int UserId { get; set; }
        public int? TaskItemId { get; set; }
        public int? ReminderId { get; set; }
        public string ConflictingEventTitle { get; set; } = string.Empty;
        public DateTime ConflictStart { get; set; }
        public DateTime ConflictEnd { get; set; }
        public bool IsResolved { get; set; } = false;
        public DateTime DetectedAt { get; set; } = DateTime.UtcNow;

        // Which StudyPlanner item type ("Task" or "Reminder")
        public string StudyPlannerItemType { get; set; } = "Unknown";
        // Display title of the StudyPlanner item for rendering without navigation load
        public string StudyPlannerTitle { get; set; } = string.Empty;
        // Google Calendar event ID for upsert fingerprinting (avoid duplicate conflicts)
        public string? GoogleCalendarEventId { get; set; }
        // AI-suggested alternative date/time to avoid the conflict
        public DateTime? SuggestedNewStart { get; set; }
        public DateTime? SuggestedNewEnd { get; set; }
        // "Active", "Ignored", or "Resolved"
        public string Status { get; set; } = "Active";

        public TaskItem? Task { get; set; }
        public Reminder? Reminder { get; set; }
    }
}
