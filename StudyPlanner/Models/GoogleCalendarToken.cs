using System;

namespace StudyPlanner.Models
{
    public class GoogleCalendarToken
    {
        public int GoogleCalendarTokenId { get; set; }
        public int UserId { get; set; }
        public string AccessToken { get; set; } = string.Empty;
        public string RefreshToken { get; set; } = string.Empty;
        public DateTime ExpiresAt { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? LastSyncedAt { get; set; }
        public bool AutoRescheduleEnabled { get; set; } = false;
        public bool AutoConflictCheckEnabled { get; set; } = true;
        public DateTime? LastConflictCheckAt { get; set; }
    }
}
