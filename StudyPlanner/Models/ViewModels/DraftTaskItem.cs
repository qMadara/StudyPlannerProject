namespace StudyPlanner.Models.ViewModels
{
    public class DraftTaskItem
    {
        public string Title            { get; set; } = string.Empty;
        public string Description      { get; set; } = string.Empty;
        public string DueDate          { get; set; } = string.Empty;
        public string Priority         { get; set; } = "Medium";
        public int    EstimatedMinutes { get; set; } = 60;
        public bool   IncludeInPlan    { get; set; } = true;
        public int    MaterialId       { get; set; }
    }
}
