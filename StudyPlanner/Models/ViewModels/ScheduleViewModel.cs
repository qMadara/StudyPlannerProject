using System;
using System.Collections.Generic;

namespace StudyPlanner.Models.ViewModels
{
    public class ScheduleItemViewModel
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Type { get; set; } = "task"; // "task" or "reminder"
        public string Time { get; set; } = string.Empty;
        public string Priority { get; set; } = string.Empty;
        public bool IsCompleted { get; set; }
        public string ModuleName { get; set; } = string.Empty;
    }

    public class ScheduleDayViewModel
    {
        public DateTime Date { get; set; }
        public bool IsToday { get; set; }
        public List<ScheduleItemViewModel> Items { get; set; } = new();
    }

    public class ScheduleViewModel
    {
        public DateTime WeekStart { get; set; }
        public DateTime WeekEnd { get; set; }
        public List<ScheduleDayViewModel> Days { get; set; } = new();
        public int TotalThisWeek { get; set; }
        public int TotalToday { get; set; }
        public int CompletedThisWeek { get; set; }
    }
}
