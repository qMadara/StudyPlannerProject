using System.Collections.Generic;

namespace StudyPlanner.Models.ViewModels
{
    public class NotificationItem
    {
        public string Message { get; set; } = string.Empty;
        public string Type { get; set; } = "info"; // "danger", "warning", "info"
        public string Icon { get; set; } = "🔔";
        public string LinkUrl { get; set; } = string.Empty;
    }

    public class DashboardViewModel
    {
        public string FullName { get; set; } = string.Empty;

        public int TotalModules { get; set; }

        public int TotalTasks { get; set; }

        public int TotalReminders { get; set; }

        public int DueTodayCount { get; set; }

        public int UpcomingCount { get; set; }

        public double ProgressPercentage { get; set; }

        public int CompletedTaskCount { get; set; }

        public List<string> WeeklyScheduleItems { get; set; } = new List<string>();

        public string FocusNow { get; set; } = "No focus task yet.";

        public List<string> AIRecommendations { get; set; } = new List<string>();

        public List<DashboardTaskItemViewModel> PriorityTasks { get; set; } = new List<DashboardTaskItemViewModel>();

        public List<NotificationItem> Notifications { get; set; } = new List<NotificationItem>();

        public int UnreadCount { get; set; }
    }

    public class DashboardTaskItemViewModel
    {
        public int TaskItemId { get; set; }

        public string Title { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        public string DueText { get; set; } = string.Empty;

        public string Priority { get; set; } = string.Empty;

        public bool IsCompleted { get; set; }
    }
}