using System.ComponentModel.DataAnnotations;

namespace StudyPlanner.Models
{
    public class TaskQuizQuestion
    {
        public int TaskQuizQuestionId { get; set; }

        public int TaskItemId { get; set; }

        [Required]
        public string QuestionText { get; set; } = string.Empty;

        public string OptionA { get; set; } = string.Empty;
        public string OptionB { get; set; } = string.Empty;
        public string OptionC { get; set; } = string.Empty;
        public string OptionD { get; set; } = string.Empty;

        public string CorrectAnswer { get; set; } = string.Empty;

        public string? Feedback { get; set; }
    }
}
