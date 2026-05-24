using System.ComponentModel.DataAnnotations;

namespace StudyPlanner.Models
{
    public class UserSettings
    {
        public int UserSettingsId { get; set; }
        public int UserId { get; set; }

        // Notifications
        public bool ReminderNotifications { get; set; } = true;
        public bool EmailReminders { get; set; } = false;
        public bool ConflictNotifications { get; set; } = true;
        public bool StudyPlanNotifications { get; set; } = true;

        // AI Preferences
        public bool AiAssistanceEnabled { get; set; } = true;
        [MaxLength(50)]
        public string AiSupportStyle { get; set; } = "Detailed";
        public bool StudyBotMemory { get; set; } = true;

        // Study Preferences
        [MaxLength(100)]
        public string PreferredStudyDays { get; set; } = "Mon,Tue,Wed,Thu,Fri";
        [MaxLength(10)]
        public string StudyStartTime { get; set; } = "09:00";
        [MaxLength(10)]
        public string StudyEndTime { get; set; } = "17:00";
        public int DailyStudyLimitHours { get; set; } = 4;
        public int WeeklyStudyHoursGoal { get; set; } = 12;
        public bool BreakReminderEnabled { get; set; } = true;
        public bool AvoidLateNight { get; set; } = true;
        [MaxLength(50)]
        public string StudyStyle { get; set; } = "Visual Learning";
        [MaxLength(50)]
        public string PlanningStyle { get; set; } = "Balanced";
        [MaxLength(50)]
        public string SessionLength { get; set; } = "Medium (60-90 minutes)";

        // Appearance
        [MaxLength(20)]
        public string Theme { get; set; } = "light";
        public bool CompactMode { get; set; } = false;

        public User? User { get; set; }
    }
}
