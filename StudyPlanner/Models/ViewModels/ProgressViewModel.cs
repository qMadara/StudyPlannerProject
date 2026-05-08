namespace StudyPlanner.Models.ViewModels
{
    public class ProgressViewModel
    {
        public int TotalTasks { get; set; }

        public int CompletedTasks { get; set; }

        public int PendingTasks { get; set; }

        public double ProgressPercentage { get; set; }

        public List<CompletedTaskViewModel> RecentCompletedTasks { get; set; } = new();

        public List<TopicProgressViewModel> TopicProgressList { get; set; } = new();

        public List<ModuleProgressViewModel> ModuleProgressList { get; set; } = new();
    }

    public class CompletedTaskViewModel
    {
        public string Title { get; set; } = string.Empty;

        public string ModuleName { get; set; } = string.Empty;

        public string DueDate { get; set; } = string.Empty;
    }

    public class ModuleProgressViewModel
    {
        public string ModuleName { get; set; } = string.Empty;
        public int TotalTasks { get; set; }
        public int CompletedTasks { get; set; }
        public double Percentage => TotalTasks > 0 ? (double)CompletedTasks / TotalTasks * 100 : 0;
    }

    public class TopicProgressViewModel
    {
        public int TopicId { get; set; }

        public string TopicTitle { get; set; } = string.Empty;

        public string ModuleName { get; set; } = string.Empty;

        public double BestScore { get; set; }

        public bool Passed { get; set; }

        public int AttemptCount { get; set; }

        public bool IsCompleted { get; set; }
    }
}