using System.Collections.Generic;
using System.Threading.Tasks;

namespace StudyPlanner.Services
{
    public class ParsedTopic
    {
        public string Title { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public string EstimatedHours { get; set; } = string.Empty;
    }

    public class StudyPlanItem
    {
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public int TopicIndex { get; set; }
        public int WeekNumber { get; set; }
        public int EstimatedMinutes { get; set; }
    }

    public class GeneratedQuestion
    {
        public string Question { get; set; } = string.Empty;
        public string OptionA { get; set; } = string.Empty;
        public string OptionB { get; set; } = string.Empty;
        public string OptionC { get; set; } = string.Empty;
        public string OptionD { get; set; } = string.Empty;
        public string CorrectAnswer { get; set; } = string.Empty;
        public string Feedback { get; set; } = string.Empty;
    }

    public class ModuleTopicGroup
    {
        public int ModuleId { get; set; }
        public string ModuleName { get; set; } = string.Empty;
        public List<ParsedTopic> Topics { get; set; } = new();
    }

    public class SemesterScheduleItem
    {
        public int ModuleId { get; set; }
        public string ModuleName { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public int TopicIndex { get; set; }
        public int WeekNumber { get; set; }
        public int EstimatedMinutes { get; set; }
        public string Priority { get; set; } = string.Empty;
    }

    public class ChatHistoryMessage
    {
        public string Role { get; set; } = string.Empty;    // "user" or "assistant"
        public string Content { get; set; } = string.Empty;
    }

    public interface IAIService
    {
        Task<List<ParsedTopic>> ParseSyllabusAsync(string syllabusText);

        Task<List<StudyPlanItem>> GenerateStudyPlanAsync(
            List<ParsedTopic> topics,
            int weeklyHours,
            string planningStyle,
            string studyPeriod);

        Task<List<GeneratedQuestion>> GenerateQuizAsync(
            string topicTitle,
            string topicContent,
            int questionCount = 5);

        Task<string> ChatAsync(string userMessage);

        Task<string> ChatWithHistoryAsync(List<ChatHistoryMessage> history);

        Task<List<SemesterScheduleItem>> GenerateSemesterScheduleAsync(
            List<ModuleTopicGroup> moduleGroups,
            int semesterWeeks,
            int weeklyHoursPerModule,
            string planningStyle);

        Task<string> GenerateAssignmentGuidanceAsync(string assignmentTitle, string briefContent);

        Task<string> GeneratePracticeExerciseAsync(string materialTitle, string materialContent);
    }
}
