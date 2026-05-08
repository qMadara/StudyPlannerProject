using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace StudyPlanner.Services
{
    public static class LocalTopicExtractor
    {
        // Entry point: try strategies in order, always return at least some topics
        public static List<ParsedTopic> Extract(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return FallbackTopics();

            var all = new List<ParsedTopic>();

            // Always run material-section pass first — handles === [TYPE] Title === markers
            all.AddRange(ExtractFromMaterialSections(text));

            // For the remaining non-assignment content use slide/heading strategies
            var studyTopics = ExtractFromSlides(text);
            if (studyTopics.Count < 3) studyTopics = ExtractFromHeadings(text);
            if (studyTopics.Count < 3) studyTopics = ExtractFromParagraphs(text);
            if (studyTopics.Count < 2) studyTopics = ExtractFromChunks(text);

            // Merge: keep assignment topics, add study topics that aren't already represented
            all.AddRange(studyTopics);
            return Deduplicate(all);
        }

        // --- Strategy 0: === [TYPE] Title === section markers --------------------
        private static List<ParsedTopic> ExtractFromMaterialSections(string text)
        {
            var topics   = new List<ParsedTopic>();
            var sectionRx = new Regex(@"===\s*\[([^\]]+)\]\s*(.+?)\s*===", RegexOptions.IgnoreCase);
            var matches   = sectionRx.Matches(text);
            if (matches.Count == 0) return topics;

            for (int i = 0; i < matches.Count; i++)
            {
                var materialType = matches[i].Groups[1].Value.Trim().ToUpperInvariant();
                var materialTitle = matches[i].Groups[2].Value.Trim();

                int bodyStart = matches[i].Index + matches[i].Length;
                int bodyEnd   = i + 1 < matches.Count ? matches[i + 1].Index : text.Length;
                var body      = text.Substring(bodyStart, Math.Min(bodyEnd - bodyStart, 2000)).Trim();

                bool isAssignment = materialType.Contains("ASSIGNMENT");
                bool isExercise   = materialType.Contains("EXERCISE");

                if (isAssignment)
                {
                    // Extract assignment requirements from the body
                    var reqLines = body.Split('\n')
                                       .Select(l => l.Trim())
                                       .Where(l => l.Length > 10)
                                       .Take(6)
                                       .ToList();
                    var content = reqLines.Any()
                        ? string.Join(" ", reqLines)
                        : $"Complete and submit the assignment: {materialTitle}.";
                    if (content.Length > 400) content = content.Substring(0, 397) + "...";

                    topics.Add(new ParsedTopic
                    {
                        Title         = $"Assignment: {materialTitle}",
                        Content       = content,
                        EstimatedHours = "10"
                    });
                }
                else if (isExercise)
                {
                    var content = $"Work through the exercises in {materialTitle} and check your answers.";
                    topics.Add(new ParsedTopic
                    {
                        Title         = $"Practice: {materialTitle}",
                        Content       = content,
                        EstimatedHours = "3"
                    });
                }
                // Lecture/Slides/Notes sections are left for the slide/heading strategies below
            }

            return topics;
        }

        // Returns a condensed version of the raw text containing only key lines.
        // This is sent to the AI instead of the full 60k chars.
        public static string BuildCondensedText(string rawText)
        {
            if (string.IsNullOrWhiteSpace(rawText)) return "";

            var lines = SplitLines(rawText);
            var key = new List<string>();

            for (int i = 0; i < lines.Count; i++)
            {
                var l = lines[i];

                // Always keep material-type section headers (=== [TYPE] Title ===)
                if (Regex.IsMatch(l, @"^===\s*\[", RegexOptions.IgnoreCase))
                {
                    key.Add(l);
                    continue;
                }

                // Always include slide markers and the slide title line that follows
                if (Regex.IsMatch(l, @"^---\s*Slide\s+\d+", RegexOptions.IgnoreCase))
                {
                    key.Add(l);
                    if (i + 1 < lines.Count) key.Add(lines[i + 1]);
                    continue;
                }

                if (Score(l) >= 5) key.Add(l);
            }

            // If key lines are too few, take the first 120 lines of the raw text
            if (key.Count < 15)
                key = lines.Take(120).ToList();

            // Cap at ~5,000 chars to stay well inside token limits
            var joined = string.Join("\n", key);
            if (joined.Length > 5000) joined = joined.Substring(0, 5000);
            return joined;
        }

        // --- Strategy 1: PowerPoint slide markers ---------------------------------
        private static List<ParsedTopic> ExtractFromSlides(string text)
        {
            var topics = new List<ParsedTopic>();
            var slideRx = new Regex(@"---\s*Slide\s+\d+\s*---", RegexOptions.IgnoreCase);
            var matches = slideRx.Matches(text);
            if (matches.Count < 2) return topics;

            for (int i = 0; i < matches.Count; i++)
            {
                int start = matches[i].Index + matches[i].Length;
                int end   = i + 1 < matches.Count ? matches[i + 1].Index : text.Length;
                var body  = text.Substring(start, end - start).Trim();
                if (body.Length < 5) continue;

                var slideLines = body.Split('\n')
                                     .Select(l => l.Trim())
                                     .Where(l => l.Length > 2)
                                     .ToList();
                if (!slideLines.Any()) continue;

                var title   = CleanTitle(slideLines[0]);
                if (string.IsNullOrWhiteSpace(title) || title.Length < 3) continue;

                // Skip slides that are just a number or very generic
                if (Regex.IsMatch(title, @"^\d+$")) continue;

                var content = slideLines.Count > 1
                    ? string.Join(" ", slideLines.Skip(1).Take(4))
                    : $"Key concepts: {title}";

                if (content.Length > 350) content = content.Substring(0, 347) + "...";

                topics.Add(new ParsedTopic
                {
                    Title         = title.Length > 80 ? title.Substring(0, 77) + "..." : title,
                    Content       = content,
                    EstimatedHours = "2"
                });

                if (topics.Count >= 16) break;
            }

            return topics;
        }

        // --- Strategy 2: Heading-scored lines ------------------------------------
        private static List<ParsedTopic> ExtractFromHeadings(string text)
        {
            var topics  = new List<ParsedTopic>();
            var lines   = SplitLines(text);
            var headings = new List<(int idx, string line)>();

            for (int i = 0; i < lines.Count; i++)
                if (Score(lines[i]) >= 6)
                    headings.Add((i, lines[i]));

            if (headings.Count < 2) return topics;

            foreach (var (idx, heading) in headings.Take(15))
            {
                var title = CleanTitle(heading);
                if (string.IsNullOrWhiteSpace(title) || title.Length < 3) continue;

                var bodyParts = new List<string>();
                for (int j = idx + 1; j < Math.Min(idx + 8, lines.Count); j++)
                {
                    if (Score(lines[j]) >= 6) break;
                    if (lines[j].Length > 8) bodyParts.Add(lines[j]);
                    if (bodyParts.Count >= 4) break;
                }

                var content = bodyParts.Any()
                    ? string.Join(" ", bodyParts)
                    : $"Study and understand the concepts covered in: {title}";

                if (content.Length > 350) content = content.Substring(0, 347) + "...";

                topics.Add(new ParsedTopic
                {
                    Title         = title.Length > 80 ? title.Substring(0, 77) + "..." : title,
                    Content       = content,
                    EstimatedHours = "2"
                });
            }

            return topics;
        }

        // --- Strategy 3: Paragraph breaks ----------------------------------------
        private static List<ParsedTopic> ExtractFromParagraphs(string text)
        {
            var topics = new List<ParsedTopic>();
            var paras  = text.Split(new[] { "\n\n", "\r\n\r\n" }, StringSplitOptions.RemoveEmptyEntries)
                             .Select(p => p.Trim())
                             .Where(p => p.Length > 60)
                             .ToList();

            foreach (var para in paras.Take(10))
            {
                var firstLine = para.Split('\n')[0].Trim();
                var title     = firstLine.Length <= 80 ? firstLine : "Study Section " + (topics.Count + 1);
                var content   = para.Length > 350 ? para.Substring(0, 347) + "..." : para;

                topics.Add(new ParsedTopic
                {
                    Title         = CleanTitle(title),
                    Content       = content,
                    EstimatedHours = "2"
                });
            }

            return topics;
        }

        // --- Strategy 4: Fixed-size chunks (last resort) -------------------------
        private static List<ParsedTopic> ExtractFromChunks(string text)
        {
            var topics    = new List<ParsedTopic>();
            const int chunkChars = 700;

            for (int i = 0; i < text.Length && topics.Count < 10; i += chunkChars)
            {
                var chunk = text.Substring(i, Math.Min(chunkChars, text.Length - i)).Trim();
                if (chunk.Length < 40) continue;

                var firstLine = chunk.Split('\n')[0].Trim();
                var title     = firstLine.Length is >= 5 and <= 80 ? firstLine : $"Study Section {topics.Count + 1}";
                var content   = chunk.Length > 350 ? chunk.Substring(0, 347) + "..." : chunk;

                topics.Add(new ParsedTopic
                {
                    Title         = CleanTitle(title),
                    Content       = content,
                    EstimatedHours = "2"
                });
            }

            return topics.Any() ? topics : FallbackTopics();
        }

        // --- Helpers -------------------------------------------------------------

        private static int Score(string line)
        {
            if (string.IsNullOrWhiteSpace(line) || line.Length < 3 || line.Length > 120) return 0;

            int score = 0;

            // Explicit academic section keywords
            if (Regex.IsMatch(line, @"^(Week|Chapter|Unit|Topic|Module|Lecture|Lab|Session|Part|Section|Introduction|Overview|Summary|Assessment|Assignment|Learning Outcome)\b",
                              RegexOptions.IgnoreCase))
                return 15;

            // Numbered heading: "1. Title" or "1.2 Title"
            if (Regex.IsMatch(line, @"^\d+[\.\)]\s+[A-Z\w]")) score += 10;
            if (Regex.IsMatch(line, @"^\d+\.\d+[\s\.]+[A-Z\w]")) score += 8;

            // ALL CAPS heading (min 4 uppercase letters)
            if (line == line.ToUpper() && Regex.IsMatch(line, @"[A-Z]{4,}")) score += 7;

            // Title Case: most words start with capital, no trailing period, short
            var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length is >= 2 and <= 12 && !line.EndsWith('.'))
            {
                int caps = words.Count(w => w.Length > 0 && char.IsUpper(w[0]));
                if (caps >= words.Length * 0.65) score += 5;
            }

            // Short line, no trailing punctuation (looks like a heading)
            if (line.Length < 60 && !line.EndsWith('.') && !line.EndsWith(',')
                && !line.StartsWith('-') && !line.StartsWith('•') && !line.StartsWith('*'))
                score += 2;

            return score;
        }

        private static string CleanTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return title;
            title = Regex.Replace(title, @"^---.*?---\s*", "").Trim();
            title = Regex.Replace(title, @"^\d+[\.\)]\s+", "").Trim();
            title = title.Trim(':', '-', '•', '*', '–', '—');
            return title.Trim();
        }

        private static List<string> SplitLines(string text) =>
            text.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim())
                .Where(l => l.Length > 2)
                .ToList();

        private static List<ParsedTopic> Deduplicate(List<ParsedTopic> topics)
        {
            var seen   = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new List<ParsedTopic>();
            foreach (var t in topics)
            {
                var key = Regex.Replace(t.Title.ToLower(), @"[^a-z0-9]", "");
                if (key.Length < 2 || seen.Contains(key)) continue;
                seen.Add(key);
                result.Add(t);
            }
            return result;
        }

        public static List<ParsedTopic> FallbackTopics() => new List<ParsedTopic>
        {
            new ParsedTopic { Title = "Core Concepts & Definitions",      Content = "Review and understand the fundamental definitions and core concepts from the uploaded materials.", EstimatedHours = "2" },
            new ParsedTopic { Title = "Key Theories & Frameworks",        Content = "Study the main theoretical frameworks and models discussed in the course materials.",              EstimatedHours = "2" },
            new ParsedTopic { Title = "Practical Applications & Methods", Content = "Examine how the core concepts are applied in practice, including methods and case studies.",       EstimatedHours = "3" },
            new ParsedTopic { Title = "Review & Assessment Preparation",  Content = "Consolidate learning by reviewing key points and preparing for assessments.",                     EstimatedHours = "2" },
        };
    }
}
