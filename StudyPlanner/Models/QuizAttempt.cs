using System;

namespace StudyPlanner.Models
{
    public class QuizAttempt
    {
        public int QuizAttemptId { get; set; }

        public int UserId { get; set; }

        public int SyllabusTopicId { get; set; }

        public int TotalQuestions { get; set; }

        public int CorrectAnswers { get; set; }

        public double ScorePercentage { get; set; }

        public DateTime AttemptDate { get; set; }

        public bool Passed { get; set; }

        public SyllabusTopic? SyllabusTopic { get; set; }
    }
}
