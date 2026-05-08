using System.Text.RegularExpressions;
using StudyPlanner.Models;

namespace StudyPlanner.Services
{
    public class MaterialTaskResult
    {
        public string Title            { get; set; } = string.Empty;
        public string Description      { get; set; } = string.Empty;
        public string Priority         { get; set; } = "Medium";
        public int    DueDays          { get; set; } = 7;
        public int    EstimatedMinutes { get; set; } = 60;
    }

    public static class MaterialTaskGenerator
    {
        public static MaterialTaskResult Generate(ModuleMaterial material)
        {
            var name     = CleanName(material.Title);
            var type     = (material.MaterialType ?? "Other").ToUpperInvariant();
            var category = DetectCategory(material); // "Assignment", "Exercise", or "Study"
            bool isDocx  = IsDocxFile(material);
            bool isSlide = IsSlideFile(material);

            string prefix, priority;
            int dueDays, estMinutes;

            if (category == "Assignment")
            {
                prefix = "Assignment:"; priority = "High"; dueDays = 14; estMinutes = 120;
            }
            else if (category == "Exercise")
            {
                prefix = "Practice:"; priority = "Medium"; dueDays = 7; estMinutes = 90;
            }
            else if (type.Contains("SYLLABUS"))
            {
                prefix = "Review:"; priority = "Low"; dueDays = 3; estMinutes = 30;
            }
            else
            {
                prefix = "Study:"; priority = "Medium"; dueDays = 7; estMinutes = 60;
            }

            return new MaterialTaskResult
            {
                Title            = $"{prefix} {name}",
                Description      = BuildDescription(category, name, material.RawText ?? "", isDocx, isSlide, type),
                Priority         = priority,
                DueDays          = dueDays,
                EstimatedMinutes = estMinutes
            };
        }

        // ── Category detection (mirrors TaskController.DetectMaterialCategory) ──

        private static string DetectCategory(ModuleMaterial material)
        {
            var type      = (material.MaterialType ?? "").ToLowerInvariant();
            var fileName  = (material.FileName     ?? "").ToLowerInvariant();
            var title     = (material.Title        ?? "").ToLowerInvariant();
            var nameTitle = (fileName + " " + title).Trim();
            var content   = (material.RawText      ?? "").ToLowerInvariant();

            // 1. Assignment (highest priority)
            if (new[] { "assignment", "assessment", "brief", "submission", "rubric", "marking" }
                    .Any(k => type.Contains(k))) return "Assignment";
            if (new[] { "assignment", "assessment", "brief", "marking criteria",
                        "submission", "rubric", "deliverable", "report template" }
                    .Any(k => nameTitle.Contains(k))) return "Assignment";
            if (new[] { "assignment brief", "assessment brief", "marking criteria",
                        "turnitin", "moodle submission", "word count", "weighting",
                        "submission deadline", "coursework brief", "assessment criteria",
                        "grade boundary", "learning outcomes" }
                    .Count(k => content.Contains(k)) >= 3) return "Assignment";

            // 2. Exercise (second priority)
            if (new[] { "exercise", "lab", "worksheet", "practice", "tutorial", "example", "activity" }
                    .Any(k => type.Contains(k))) return "Exercise";
            if (new[] { "exercise", "worksheet", "worked example", "cost benefit",
                        "practice sheet", "lab sheet", "activity sheet", "calculation example",
                        "example sheet", "task sheet" }
                    .Any(k => nameTitle.Contains(k))) return "Exercise";
            if (Regex.IsMatch(nameTitle, @"\bexample\b")) return "Exercise";
            if (new[] { "exercise 1", "exercise 2", "exercise 3", "worked example",
                        "cost benefit analysis", "payback period",
                        "complete the following exercise", "try the following",
                        "calculate the total cost", "calculate the payback", "your tasks:" }
                    .Count(k => content.Contains(k)) >= 2) return "Exercise";

            return "Study";
        }

        // ── Description builder — no raw content copying ──────────────────────

        private static string BuildDescription(
            string category, string name, string rawContent,
            bool isDocx, bool isSlide, string typeUpper)
        {
            string content = rawContent.ToLowerInvariant();

            switch (category)
            {
                case "Assignment":
                {
                    string deadline  = ExtractDeadline(rawContent);
                    string wordCount = ExtractWordCount(rawContent);
                    string weighting = ExtractWeighting(rawContent);

                    var sb = new System.Text.StringBuilder();
                    sb.Append($"Complete the {(isDocx ? "Word document " : "")}assignment \"{name}\".");

                    if (!string.IsNullOrEmpty(deadline))
                        sb.Append($" Submission deadline: {deadline}.");
                    if (!string.IsNullOrEmpty(wordCount))
                        sb.Append($" Word count: {wordCount}.");
                    if (!string.IsNullOrEmpty(weighting))
                        sb.Append($" Worth {weighting} of the module grade.");

                    // Always end with action guidance
                    sb.Append(" Read the brief carefully, identify all marking criteria, and plan your work before starting.");
                    return sb.ToString();
                }

                case "Exercise":
                {
                    string skill = InferExerciseSkill(name, content);
                    return $"Work through the practice exercises in \"{name}\". " +
                           $"{skill} " +
                           $"Attempt each problem independently before reviewing any model answers.";
                }

                default: // Study
                {
                    if (typeUpper.Contains("SYLLABUS"))
                        return $"Review the module guide \"{name}\". Note the learning outcomes, " +
                               $"weekly topic schedule, and assessment breakdown so you can plan your study sessions.";

                    string topic = InferStudyTopic(name, content);

                    if (isDocx)
                        return $"Read and annotate \"{name}\". {topic} " +
                               $"Summarise the key points and terminology for later revision.";

                    if (isSlide)
                        return $"Study the lecture slides for \"{name}\". {topic} " +
                               $"Take structured notes on key definitions, diagrams, and examples.";

                    return $"Study \"{name}\" and take structured notes on the key concepts. " +
                           $"{topic} " +
                           $"Review these ideas before assessments and exercises.";
                }
            }
        }

        // ── Skill / topic inference from file name ────────────────────────────

        private static string InferExerciseSkill(string name, string lowerContent)
        {
            var n = name.ToLowerInvariant();

            if (n.Contains("cost benefit") || lowerContent.Contains("cost benefit"))
                return "Focus on identifying total costs, total benefits, and calculating the payback period.";
            if (n.Contains("database") || n.Contains("sql") || n.Contains("normalisation") || n.Contains("normalization"))
                return "Focus on query construction, table design, and normalisation steps.";
            if (n.Contains("algorithm") || n.Contains("pseudocode") || n.Contains("flowchart"))
                return "Trace through each algorithm step carefully and practise writing your own pseudocode.";
            if (n.Contains("network") || n.Contains("diagram") || n.Contains("topology"))
                return "Draw and label each network component and practise identifying suitable topologies.";
            if (n.Contains("financial") || n.Contains("finance") || n.Contains("budget") || lowerContent.Contains("total cost"))
                return "Show all workings for each calculation and check your totals carefully.";
            if (n.Contains("system") || n.Contains("analysis") || n.Contains("design"))
                return "Apply the relevant analysis methods and justify your design decisions clearly.";
            if (n.Contains("security") || lowerContent.Contains("encryption"))
                return "Apply the security concepts from your notes to each practical scenario.";

            return "Work through each question methodically and show your reasoning clearly.";
        }

        private static string InferStudyTopic(string name, string lowerContent)
        {
            var n = name.ToLowerInvariant();

            if (n.Contains("introduction") || n.Contains("overview") || n.Contains("intro"))
                return "Pay attention to key definitions and the scope of the subject.";
            if (n.Contains("database") || n.Contains("sql") || lowerContent.Contains("normalisation"))
                return "Focus on data modelling concepts, normal forms, and query syntax.";
            if (n.Contains("network") || lowerContent.Contains("topology") || lowerContent.Contains("protocol"))
                return "Focus on network components, topologies, and communication protocols.";
            if (n.Contains("algorithm") || n.Contains("data structure") || lowerContent.Contains("pseudocode"))
                return "Trace through examples carefully and practise writing your own pseudocode.";
            if (n.Contains("security") || lowerContent.Contains("encryption") || lowerContent.Contains("firewall"))
                return "Focus on threats, countermeasures, and the principles of secure system design.";
            if (n.Contains("system") || n.Contains("analysis") || n.Contains("sdlc"))
                return "Understand the stages of the system lifecycle and the role of each phase.";
            if (n.Contains("methodology") || n.Contains("agile") || n.Contains("waterfall") || n.Contains("scrum"))
                return "Compare the different development methodologies and understand when to apply each.";
            if (n.Contains("programming") || n.Contains("python") || n.Contains("java") || n.Contains("c#") || n.Contains("coding"))
                return "Focus on syntax, control structures, and practise writing short programs.";
            if (n.Contains("oop") || n.Contains("object") || n.Contains("class") || n.Contains("inheritance"))
                return "Focus on class design, inheritance hierarchies, and object interactions.";
            if (n.Contains("web") || n.Contains("html") || n.Contains("css") || n.Contains("javascript"))
                return "Focus on how the technologies work together and practise building small examples.";

            return "Focus on key terminology, core concepts, and any worked examples provided.";
        }

        // ── Metadata extraction for assignment descriptions ───────────────────

        private static string ExtractDeadline(string content)
        {
            var patterns = new[]
            {
                @"(?:deadline|due\s*date|submission\s*date|hand.?in(?:\s*date)?)\s*[:\-]\s*([^\n]{5,60})",
                @"submit\s+by\s+([^\n]{5,60})",
                @"due\s+(?:on|by)\s+([^\n]{5,60})"
            };
            foreach (var pat in patterns)
            {
                var m = Regex.Match(content, pat, RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    var val = m.Groups[1].Value.Trim().Split('\n')[0].Trim();
                    if (val.Length > 3 && val.Length < 60) return val;
                }
            }
            return string.Empty;
        }

        private static string ExtractWordCount(string content)
        {
            var m = Regex.Match(content,
                @"(?:word\s*(?:count|limit)|maximum\s*words?)\s*[:\-]?\s*(\d[\d,\s]*(?:words?)?)",
                RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Trim().Split('\n')[0].Trim() : string.Empty;
        }

        private static string ExtractWeighting(string content)
        {
            var m = Regex.Match(content,
                @"(?:weighting|worth|marks?\s*available|contributes?)\s*[:\-]?\s*(\d+\s*%|\d+\s*marks?)",
                RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Trim().Split('\n')[0].Trim() : string.Empty;
        }

        // ── File type helpers ─────────────────────────────────────────────────

        private static bool IsDocxFile(ModuleMaterial m) =>
            m.FilePath?.EndsWith(".docx", StringComparison.OrdinalIgnoreCase) == true ||
            m.FilePath?.EndsWith(".doc",  StringComparison.OrdinalIgnoreCase) == true ||
            m.FileName?.EndsWith(".docx", StringComparison.OrdinalIgnoreCase) == true ||
            m.FileName?.EndsWith(".doc",  StringComparison.OrdinalIgnoreCase) == true;

        private static bool IsSlideFile(ModuleMaterial m)
        {
            var ext  = (m.FilePath ?? m.FileName ?? "").ToLowerInvariant();
            var type = (m.MaterialType ?? "").ToUpperInvariant();
            return ext.EndsWith(".pptx") || ext.EndsWith(".ppt") ||
                   type.Contains("SLIDE") || type.Contains("PPTX") || type.Contains("PPT") ||
                   (m.Title ?? "").ToLowerInvariant().Contains("slide") ||
                   (m.Title ?? "").ToLowerInvariant().Contains("lecture");
        }

        private static string CleanName(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return "Material";
            return Regex.Replace(title.Trim(), @"\.(pdf|pptx|docx|txt|ppt|doc)$", "", RegexOptions.IgnoreCase).Trim();
        }
    }
}
