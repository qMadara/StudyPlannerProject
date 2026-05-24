using Microsoft.AspNetCore.Mvc;
using StudyPlanner.Data;
using StudyPlanner.Models;
using StudyPlanner.Services;
using System;
using System.Collections.Generic;
using System.Linq;

namespace StudyPlanner.Controllers
{
    public class QuizController : AppController
    {
        private readonly ApplicationDbContext _context;
        private readonly IAIService _aiService;

        public QuizController(ApplicationDbContext context, IAIService aiService)
        {
            _context = context;
            _aiService = aiService;
        }

        public async Task<IActionResult> Start(int topicId)
        {
            var topic = _context.SyllabusTopics.FirstOrDefault(t => t.SyllabusTopicId == topicId);
            if (topic == null) return NotFound();
            if (!_context.Syllabi.Any(s => s.SyllabusId == topic.SyllabusId && s.UserId == CurrentUserId))
                return Forbid();

            // Check if we already have questions for this topic
            var existingQuestions = _context.QuizQuestions
                .Where(q => q.SyllabusTopicId == topicId)
                .ToList();

            if (existingQuestions.Count == 0)
            {
                // Generate new questions via AI
                var generated = await _aiService.GenerateQuizAsync(topic.TopicTitle, topic.TopicContent, 5);

                foreach (var q in generated)
                {
                    var question = new QuizQuestion
                    {
                        SyllabusTopicId = topicId,
                        QuestionText = q.Question,
                        OptionA = q.OptionA,
                        OptionB = q.OptionB,
                        OptionC = q.OptionC,
                        OptionD = q.OptionD,
                        CorrectAnswer = q.CorrectAnswer
                    };
                    _context.QuizQuestions.Add(question);
                }
                _context.SaveChanges();

                existingQuestions = _context.QuizQuestions
                    .Where(q => q.SyllabusTopicId == topicId)
                    .ToList();
            }

            ViewBag.Topic = topic;
            return View("Take", existingQuestions);
        }

        [HttpPost]
        public IActionResult Submit(int topicId, Dictionary<int, string> answers)
        {
            var topic = _context.SyllabusTopics.FirstOrDefault(t => t.SyllabusTopicId == topicId);
            if (topic == null) return NotFound();
            if (!_context.Syllabi.Any(s => s.SyllabusId == topic.SyllabusId && s.UserId == CurrentUserId))
                return Forbid();

            var questions = _context.QuizQuestions
                .Where(q => q.SyllabusTopicId == topicId)
                .ToList();

            int correct = 0;
            var results = new List<QuizResultItem>();

            foreach (var question in questions)
            {
                string userAnswer = answers.ContainsKey(question.QuizQuestionId)
                    ? answers[question.QuizQuestionId]
                    : "";

                bool isCorrect = userAnswer.Equals(question.CorrectAnswer, StringComparison.OrdinalIgnoreCase);
                if (isCorrect) correct++;

                results.Add(new QuizResultItem
                {
                    Question = question,
                    UserAnswer = userAnswer,
                    IsCorrect = isCorrect
                });
            }

            int total = questions.Count;
            double score = total > 0 ? (double)correct / total * 100 : 0;
            bool passed = score >= 70;

            // Save the attempt
            var attempt = new QuizAttempt
            {
                UserId = CurrentUserId,
                SyllabusTopicId = topicId,
                TotalQuestions = total,
                CorrectAnswers = correct,
                ScorePercentage = score,
                AttemptDate = DateTime.Now,
                Passed = passed
            };
            _context.QuizAttempts.Add(attempt);

            // Mark topic as completed if passed
            if (passed && !topic.IsCompleted)
            {
                topic.IsCompleted = true;
            }

            _context.SaveChanges();

            ViewBag.Topic = topic;
            ViewBag.Attempt = attempt;
            ViewBag.Results = results;

            return View("Results");
        }

        [HttpPost]
        public IActionResult Regenerate(int topicId)
        {
            var topic = _context.SyllabusTopics.FirstOrDefault(t => t.SyllabusTopicId == topicId);
            if (topic == null) return NotFound();
            if (!_context.Syllabi.Any(s => s.SyllabusId == topic.SyllabusId && s.UserId == CurrentUserId))
                return Forbid();

            // Delete existing questions to force regeneration
            var existing = _context.QuizQuestions
                .Where(q => q.SyllabusTopicId == topicId)
                .ToList();
            _context.QuizQuestions.RemoveRange(existing);
            _context.SaveChanges();

            return RedirectToAction("Start", new { topicId });
        }
    }

    public class QuizResultItem
    {
        public QuizQuestion Question { get; set; } = null!;
        public string UserAnswer { get; set; } = string.Empty;
        public bool IsCorrect { get; set; }
    }
}
