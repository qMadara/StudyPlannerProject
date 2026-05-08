using System.ComponentModel.DataAnnotations;

namespace StudyPlanner.Models
{
    public class QuizQuestion
    {
        public int QuizQuestionId { get; set; }

        public int SyllabusTopicId { get; set; }

        [Required]
        public string QuestionText { get; set; } = string.Empty;

        public string OptionA { get; set; } = string.Empty;

        public string OptionB { get; set; } = string.Empty;

        public string OptionC { get; set; } = string.Empty;

        public string OptionD { get; set; } = string.Empty;

        public string CorrectAnswer { get; set; } = string.Empty;

        public SyllabusTopic? SyllabusTopic { get; set; }
    }
}
