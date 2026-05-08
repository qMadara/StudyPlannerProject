using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace StudyPlanner.Services
{
    public static class LocalStudyPlanGenerator
    {
        public static List<StudyPlanItem> Generate(
            List<ParsedTopic> topics,
            int weeklyHours,
            string planningStyle,
            string studyPeriod)
        {
            var sessions = new List<StudyPlanItem>();
            if (topics == null || topics.Count == 0) return sessions;

            int weeks       = ParseWeeks(studyPeriod);
            if (weeklyHours < 1) weeklyHours = 10;

            // Decide sessions-per-topic based on available weeks vs topic count
            int totalTargetSessions = weeks * Math.Max(1, weeklyHours / 2);
            int sessionsPerTopic    = Math.Max(1, Math.Min(3, totalTargetSessions / topics.Count));

            // Distribute topics evenly across weeks
            double step = (double)weeks / topics.Count;

            for (int i = 0; i < topics.Count; i++)
            {
                var topic    = topics[i];
                int baseWeek = Math.Min(weeks, (int)(i * step) + 1);
                int mins     = ParseMinutes(topic.EstimatedHours);
                var title    = topic.Title ?? "";

                if (title.StartsWith("Assignment:", StringComparison.OrdinalIgnoreCase))
                {
                    // Assignment workflow: Read Brief → Research → Draft → Submit
                    var name = title.Substring("Assignment:".Length).Trim();
                    sessions.Add(new StudyPlanItem { Title = $"Read Brief: {name}",    Description = $"Read the assignment brief carefully and note all requirements, word count, and submission deadline for {name}.", TopicIndex = i, WeekNumber = Math.Min(weeks, baseWeek),     EstimatedMinutes = 30  });
                    sessions.Add(new StudyPlanItem { Title = $"Research: {name}",      Description = $"Gather sources and research the key topics needed to complete {name}.",                                             TopicIndex = i, WeekNumber = Math.Min(weeks, baseWeek),     EstimatedMinutes = 120 });
                    sessions.Add(new StudyPlanItem { Title = $"Draft: {name}",         Description = $"Write a first draft of {name} based on your research and the assignment requirements.",                            TopicIndex = i, WeekNumber = Math.Min(weeks, baseWeek + 1), EstimatedMinutes = 180 });
                    sessions.Add(new StudyPlanItem { Title = $"Finalise & Submit: {name}", Description = $"Review and proofread your work, then submit {name} before the deadline.",                                      TopicIndex = i, WeekNumber = Math.Min(weeks, baseWeek + 2), EstimatedMinutes = 90  });
                }
                else if (title.StartsWith("Practice:", StringComparison.OrdinalIgnoreCase))
                {
                    // Exercise workflow: Attempt → Review answers
                    var name = title.Substring("Practice:".Length).Trim();
                    sessions.Add(new StudyPlanItem { Title = $"Attempt: {name}",       Description = $"Work through the exercises in {name} independently.",    TopicIndex = i, WeekNumber = Math.Min(weeks, baseWeek),     EstimatedMinutes = 90 });
                    sessions.Add(new StudyPlanItem { Title = $"Review Answers: {name}", Description = $"Check your answers and note any areas that need further study.", TopicIndex = i, WeekNumber = Math.Min(weeks, baseWeek + 1), EstimatedMinutes = 45 });
                }
                else
                {
                    // Standard study topic
                    sessions.Add(new StudyPlanItem
                    {
                        Title            = $"Study: {title}",
                        Description      = BuildDesc(topic.Content, title, "study"),
                        TopicIndex       = i,
                        WeekNumber       = baseWeek,
                        EstimatedMinutes = mins
                    });

                    if (sessionsPerTopic >= 2)
                    {
                        sessions.Add(new StudyPlanItem
                        {
                            Title            = $"Practice: {title}",
                            Description      = BuildDesc(topic.Content, title, "practice"),
                            TopicIndex       = i,
                            WeekNumber       = Math.Min(weeks, baseWeek + 1),
                            EstimatedMinutes = Math.Max(30, mins / 2)
                        });
                    }

                    if (sessionsPerTopic >= 3)
                    {
                        sessions.Add(new StudyPlanItem
                        {
                            Title            = $"Review: {title}",
                            Description      = $"Consolidate your understanding of {title} — review notes and self-test on key concepts.",
                            TopicIndex       = i,
                            WeekNumber       = Math.Min(weeks, baseWeek + 2),
                            EstimatedMinutes = Math.Max(20, mins / 3)
                        });
                    }
                }
            }

            return sessions.OrderBy(s => s.WeekNumber).ThenBy(s => s.TopicIndex).ToList();
        }

        // ── helpers ────────────────────────────────────────────────────────────

        private static string BuildDesc(string content, string title, string mode)
        {
            var first = string.IsNullOrWhiteSpace(content)
                ? $"Cover the key concepts related to {title}."
                : content.Split('.')[0].Trim() + ".";

            return mode == "practice"
                ? $"Work through exercises and examples for {title}. {first}"
                : $"Read and take structured notes on {title}. {first}";
        }

        private static int ParseWeeks(string studyPeriod)
        {
            if (string.IsNullOrWhiteSpace(studyPeriod)) return 4;
            var m = Regex.Match(studyPeriod, @"\d+");
            return m.Success && int.TryParse(m.Value, out int n) && n > 0 ? n : 4;
        }

        private static int ParseMinutes(string estimatedHours)
        {
            if (string.IsNullOrWhiteSpace(estimatedHours)) return 90;
            // handles "2", "2-3", "2.5"
            var m = Regex.Match(estimatedHours, @"\d+");
            return m.Success && int.TryParse(m.Value, out int h) ? Math.Max(30, h * 60) : 90;
        }
    }
}
