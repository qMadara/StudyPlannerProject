using System;

namespace StudyPlanner.Models
{
    public class Reminder
    {
        public int ReminderId { get; set; }

        public int TaskId { get; set; }

        public DateTime ReminderDateTime { get; set; }

        public bool IsSent { get; set; }

        public bool IsRead { get; set; } = false;

        public string? GoogleCalendarEventId { get; set; }

        public TaskItem? Task { get; set; }
    }
}