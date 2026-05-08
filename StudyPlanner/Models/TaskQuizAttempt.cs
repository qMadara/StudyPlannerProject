using System;

namespace StudyPlanner.Models
{
    public class TaskQuizAttempt
    {
        public int TaskQuizAttemptId { get; set; }

        public int UserId { get; set; }

        public int TaskItemId { get; set; }

        public int TotalQuestions { get; set; }

        public int CorrectAnswers { get; set; }

        public double ScorePercentage { get; set; }

        public bool Passed { get; set; }

        public DateTime AttemptDate { get; set; }
    }
}
