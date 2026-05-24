using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace StudyPlanner.Services
{
    public class GeminiAIService : IAIService
    {
        private readonly HttpClient _httpClient;
        private readonly string _apiKey;
        private readonly ILogger<GeminiAIService> _logger;
        private readonly IConfiguration _configuration;

        public GeminiAIService(HttpClient httpClient, IConfiguration configuration, ILogger<GeminiAIService> logger)
        {
            _httpClient = httpClient;
            _apiKey = configuration["Gemini:ApiKey"] ?? "";
            _logger = logger;
            _configuration = configuration;
        }

        public async Task<List<ParsedTopic>> ParseSyllabusAsync(string syllabusText)
        {
            _logger.LogInformation("ParseSyllabusAsync called with {Length} characters of text", syllabusText?.Length ?? 0);

            if (string.IsNullOrWhiteSpace(syllabusText))
                return LocalTopicExtractor.FallbackTopics();

            // Step 1: Condense raw text to heading/key lines only (~3-5k chars) so the AI
            // processes a manageable prompt rather than the full 60k characters.
            var condensed = LocalTopicExtractor.BuildCondensedText(syllabusText);
            _logger.LogInformation("Condensed text for AI: {Length} characters", condensed.Length);

            var prompt = @"You are an academic study planner AI. The text below contains headings and key lines from university course materials. Each section is labelled with its type in === [TYPE] Title === markers.

Material types and how to handle them:
- [ASSIGNMENT] or [ASSIGNMENT BRIEF]: Extract the assignment task as a topic. Title must start with ""Assignment:"". Describe what needs to be submitted.
- [SLIDES], [NOTES], [HANDOUT], [LECTURE NOTES], [LECTURE SLIDES]: Extract distinct study topics from the content.
- [SYLLABUS]: Extract weekly topics or learning outcomes.
- [EXERCISES] or [EXERCISE SHEET]: Create ""Practice:"" topics for each exercise set.
- [OTHER]: Extract whatever study-relevant topics you can find.

Rules:
- Return 6-15 topics total covering all material types present.
- Assignment topics must start with ""Assignment:"" — e.g. ""Assignment: System Design Report"".
- Practice topics start with ""Practice:"" — e.g. ""Practice: Normalisation Exercises"".
- All other topics start with their subject name.
- estimatedHours must be an integer (2 or 3 for study topics, 8-15 for assignments).

Return ONLY a raw JSON array — no markdown, no explanation:
[{""title"":""..."",""content"":""..."",""estimatedHours"":2}, ...]

EXTRACTED CONTENT:
" + condensed;

            var result = await CallGeminiAsync(prompt);
            _logger.LogInformation("AI raw response (first 600 chars): {Preview}", result?.Length > 600 ? result.Substring(0, 600) : result);

            // Step 2: Try to use AI result
            if (!string.IsNullOrWhiteSpace(result) && result != "[]" && !result.StartsWith("__ERROR__"))
            {
                try
                {
                    var aiTopics = JsonSerializer.Deserialize<List<ParsedTopic>>(result, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });
                    if (aiTopics != null && aiTopics.Count > 0)
                    {
                        _logger.LogInformation("AI extracted {Count} topics", aiTopics.Count);
                        return aiTopics;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "AI JSON parse failed. Response preview: {Preview}",
                        result?.Length > 300 ? result.Substring(0, 300) : result);
                }
            }

            // Step 3: AI failed or returned empty — extract locally from the full raw text
            _logger.LogWarning("AI returned no topics (result={Result}), falling back to local extractor", result);
            var local = LocalTopicExtractor.Extract(syllabusText);
            _logger.LogInformation("Local extractor found {Count} topics", local.Count);
            return local;
        }

        public async Task<List<StudyPlanItem>> GenerateStudyPlanAsync(
            List<ParsedTopic> topics, int weeklyHours, string planningStyle, string studyPeriod)
        {
            if (topics == null || topics.Count == 0)
                return LocalStudyPlanGenerator.Generate(topics ?? new List<ParsedTopic>(), weeklyHours, planningStyle, studyPeriod);

            // Send only topic index + title to Gemini — keeps the prompt short and reliable.
            // Full content is not needed for scheduling.
            var compactTopics = topics.Select((t, i) => new { index = i, title = t.Title }).ToList();
            var topicsJson    = JsonSerializer.Serialize(compactTopics);

            var prompt = $@"You are an academic study planner. Create a study plan for these {topics.Count} topics.

TOPICS (0-indexed):
{topicsJson}

PARAMETERS:
- Study period: {studyPeriod}
- Weekly study hours: {weeklyHours}
- Planning style: {planningStyle}

Create 1-2 study sessions per topic spread evenly across the study period.
For each session provide exactly these fields:
- title: session title starting with ""Study:"" or ""Review:""
- description: one sentence on what to do
- topicIndex: integer index from the topics list above
- weekNumber: integer, 1-based week within the study period
- estimatedMinutes: integer, e.g. 60 or 90

Return ONLY a raw JSON array — no markdown, no explanation:
[{{""title"":""Study: Topic Name"",""description"":""..."",""topicIndex"":0,""weekNumber"":1,""estimatedMinutes"":90}}]";

            _logger.LogInformation("GenerateStudyPlanAsync sending {TopicCount} topics to Gemini", topics.Count);
            var result = await CallGeminiAsync(prompt);
            _logger.LogInformation("GenerateStudyPlanAsync AI response preview: {Preview}",
                result?.Length > 400 ? result.Substring(0, 400) : result);

            if (!string.IsNullOrWhiteSpace(result) && result != "[]" && !result.StartsWith("__ERROR__"))
            {
                try
                {
                    var aiItems = JsonSerializer.Deserialize<List<StudyPlanItem>>(result, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });
                    if (aiItems != null && aiItems.Count > 0)
                    {
                        _logger.LogInformation("AI generated {Count} study sessions", aiItems.Count);
                        return aiItems;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to parse study plan AI response: {Preview}",
                        result?.Length > 200 ? result.Substring(0, 200) : result);
                }
            }

            // Fallback: build the plan locally — always produces at least 1 session per topic
            _logger.LogWarning("AI returned no sessions (result={Result}), using local plan generator", result);
            var local = LocalStudyPlanGenerator.Generate(topics, weeklyHours, planningStyle, studyPeriod);
            _logger.LogInformation("Local plan generator created {Count} sessions", local.Count);
            return local;
        }

        public async Task<List<GeneratedQuestion>> GenerateQuizAsync(
            string topicTitle, string topicContent, int questionCount = 7)
        {
            var trimmedContent = topicContent.Length > 5000
                ? topicContent.Substring(0, 5000)
                : topicContent;

            var prompt = BuildQuizPrompt(topicTitle, trimmedContent, questionCount);

            // ── 1. Try Groq first (primary provider — avoids Gemini rate limits) ──
            var groqKey = _configuration["Groq:ApiKey"] ?? "";
            if (!string.IsNullOrEmpty(groqKey))
            {
                _logger.LogInformation("[Quiz][Groq] Calling Groq — title: {Title}, {Chars} chars", topicTitle, trimmedContent.Length);
                var groqRaw = await CallGroqQuizAsync(groqKey, prompt);
                _logger.LogInformation("[Quiz][Groq] Raw response — length={Len}, preview={Preview}",
                    groqRaw?.Length ?? 0,
                    groqRaw == null ? "(null)" : groqRaw.Length > 1000 ? groqRaw.Substring(0, 1000) : groqRaw);

                if (!string.IsNullOrWhiteSpace(groqRaw) && !groqRaw.StartsWith("__ERROR__") && groqRaw != "[]")
                {
                    var groqQuestions = ParseQuizResponse(groqRaw, "Groq");
                    if (groqQuestions.Count > 0)
                    {
                        _logger.LogInformation("[Quiz][Groq] Success — {Count} questions.", groqQuestions.Count);
                        return groqQuestions;
                    }
                }
                _logger.LogWarning("[Quiz][Groq] Groq returned no usable questions — falling back to Gemini.");
            }
            else
            {
                _logger.LogWarning("[Quiz] Groq API key not configured — skipping Groq.");
            }

            // ── 2. Fall back to Gemini ──────────────────────────────────────────
            if (string.IsNullOrEmpty(_apiKey))
            {
                _logger.LogError("[Quiz] Neither Groq nor Gemini key configured — cannot generate quiz.");
                return new List<GeneratedQuestion>();
            }

            _logger.LogInformation("[Quiz][Gemini] Calling Gemini fallback — title: {Title}", topicTitle);
            var geminiRaw = await CallGeminiAsync(prompt);
            _logger.LogInformation("[Quiz][Gemini] Raw response — length={Len}, preview={Preview}",
                geminiRaw?.Length ?? 0,
                geminiRaw == null ? "(null)" : geminiRaw.Length > 1000 ? geminiRaw.Substring(0, 1000) : geminiRaw);

            if (geminiRaw == "__ERROR__429")
            {
                _logger.LogError("[Quiz][Gemini] Rate limited (429). Both Groq and Gemini are unavailable.");
                return new List<GeneratedQuestion>();
            }

            if (geminiRaw != null && geminiRaw.StartsWith("__ERROR__"))
            {
                _logger.LogError("[Quiz][Gemini] API error: {Error}", geminiRaw);
                return new List<GeneratedQuestion>();
            }

            if (string.IsNullOrWhiteSpace(geminiRaw) || geminiRaw == "[]")
            {
                _logger.LogWarning("[Quiz][Gemini] Empty response.");
                return new List<GeneratedQuestion>();
            }

            var geminiQuestions = ParseQuizResponse(geminiRaw, "Gemini");
            _logger.LogInformation("[Quiz][Gemini] {Count} questions parsed.", geminiQuestions.Count);
            return geminiQuestions;
        }

        private static string BuildQuizPrompt(string topicTitle, string topicContent, int questionCount) =>
            $@"You are a quiz question writer. Generate multiple-choice questions that test understanding of the study material provided below.

MATERIAL TITLE: {topicTitle}

MATERIAL TEXT:
{topicContent}

GUIDELINES:
1. Each question must test a concept, fact, or idea that is present in the MATERIAL TEXT above.
2. You may paraphrase and rephrase ideas — questions do not need to be word-for-word from the text.
3. Do not ask about topics that are entirely absent from the material.
4. Focus on the most important ideas in the material.
5. If the material has limited content, generate fewer questions rather than inventing unrelated content.
6. If the MATERIAL TEXT is insufficient for even 1 question, return an empty JSON array: []

Generate up to {questionCount} multiple-choice questions. For each question provide ALL of these JSON fields:
- question: A clear question (at least 15 words) testing understanding of the material
- optionA, optionB, optionC, optionD: Four distinct answer options
- correctAnswer: Exactly ""A"", ""B"", ""C"", or ""D""
- feedback: One sentence explaining why the correct answer is right

Return ONLY a valid JSON array — no markdown, no explanation, no commentary:
[{{""question"":""..."",""optionA"":""..."",""optionB"":""..."",""optionC"":""..."",""optionD"":""..."",""correctAnswer"":""B"",""feedback"":""...""}}]";

        private List<GeneratedQuestion> ParseQuizResponse(string result, string provider)
        {
            try
            {
                var aiQuestions = JsonSerializer.Deserialize<List<GeneratedQuestion>>(result, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
                if (aiQuestions != null && aiQuestions.Count > 0)
                {
                    _logger.LogInformation("[Quiz][{Provider}] Parsed {Count} questions.", provider, aiQuestions.Count);
                    return aiQuestions;
                }
                _logger.LogWarning("[Quiz][{Provider}] JSON parsed but 0 questions. Response: {Resp}",
                    provider, result.Length > 400 ? result.Substring(0, 400) : result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[Quiz][{Provider}] JSON parse failed. Response: {Resp}",
                    provider, result.Length > 400 ? result.Substring(0, 400) : result);
            }
            return new List<GeneratedQuestion>();
        }

        private async Task<string> CallGroqQuizAsync(string apiKey, string prompt)
        {
            const string url = "https://api.groq.com/openai/v1/chat/completions";

            var requestBody = new
            {
                model = "llama-3.1-8b-instant",
                messages = new[]
                {
                    new { role = "user", content = prompt }
                },
                temperature = 0.7,
                max_tokens = 4096
            };

            var json = JsonSerializer.Serialize(requestBody);

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, url);
                request.Headers.Add("Authorization", $"Bearer {apiKey}");
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await _httpClient.SendAsync(request);
                var responseText = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("[Quiz][Groq] HTTP {StatusCode}: {Body}",
                        (int)response.StatusCode,
                        responseText.Length > 300 ? responseText.Substring(0, 300) : responseText);
                    return $"__ERROR__{(int)response.StatusCode}";
                }

                using var doc = JsonDocument.Parse(responseText);
                var text = doc.RootElement
                    .GetProperty("choices")[0]
                    .GetProperty("message")
                    .GetProperty("content")
                    .GetString() ?? "[]";

                text = text.Trim();
                if (text.StartsWith("```json"))
                    text = text.Substring(7);
                else if (text.StartsWith("```"))
                    text = text.Substring(3);
                if (text.EndsWith("```"))
                    text = text.Substring(0, text.Length - 3);

                return text.Trim();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[Quiz][Groq] Request exception.");
                return "__ERROR__GROQ_EXCEPTION";
            }
        }

        public async Task<string> GeneratePracticeExerciseAsync(string materialTitle, string materialContent)
        {
            var trimmed = materialContent.Length > 5000
                ? materialContent.Substring(0, 5000)
                : materialContent;

            var prompt = $@"You are a university-level tutor creating practice exercises for a student.
Based on the material below, generate EXACTLY 3 practice exercises the student can work through independently.

MATERIAL TITLE: {materialTitle}

MATERIAL CONTENT:
{trimmed}

For each exercise use EXACTLY this format:

## EXERCISE 1
**Scenario:**
[Write a realistic 3-5 sentence scenario. Invent NEW values, names, and context — do NOT copy from the material. If the material contains calculations, tables, or numerical examples, create a new scenario with completely different numbers.]

**Your Tasks:**
1. [First task — specific and actionable]
2. [Second task]
3. [Third task]
4. [Fourth task]
5. [Fifth task — can be evaluative or reflective]

**Hint:** [One helpful tip that guides thinking without giving away the answer]

[ANSWER]
**Model Answer:**
[Full step-by-step worked solution. Show all working for calculations. Be detailed enough that a student can check every step of their own answer.]
[/ANSWER]

## EXERCISE 2
[Repeat identical format with a different scenario and different numbers/context]

## EXERCISE 3
[Repeat identical format with a different scenario and different numbers/context]

RULES:
- Each exercise must use a different organisation, scenario, and set of numbers
- If the material covers calculations (cost-benefit, payback, totals, percentages) — every exercise must include calculation tasks
- The [ANSWER] section must be a complete, detailed, worked solution — not a summary
- Do NOT number exercises differently from ## EXERCISE 1, ## EXERCISE 2, ## EXERCISE 3
- Do NOT include any introduction or closing text — start immediately with ## EXERCISE 1";

            _logger.LogInformation("[PracticeExercise] Calling Gemini for: {Title}", materialTitle);
            var result = await CallGeminiAsync(prompt);

            if (string.IsNullOrWhiteSpace(result) || result.StartsWith("__ERROR__") || result == "[]"
                || !result.Contains("## EXERCISE"))
            {
                _logger.LogWarning("[PracticeExercise] AI returned unusable response, using local fallback");
                return BuildLocalPracticeExerciseFallback(materialTitle);
            }

            return result.Trim();
        }

        private static string BuildLocalPracticeExerciseFallback(string title)
        {
            return $@"## EXERCISE 1
**Scenario:**
A business is reviewing its current processes related to {title}. The management team has asked a junior analyst to produce a short analysis to support a decision about whether to make changes.

**Your Tasks:**
1. Describe the main purpose or function of {title} in your own words (2–3 sentences).
2. Identify two situations where this concept would be applied in a real organisation.
3. List two advantages and two disadvantages of the approach described in your material.
4. Explain how a manager would decide whether to use this approach.
5. Write one recommendation, with a brief justification based on your analysis.

**Hint:** Focus on the practical purpose first — why would someone need this? Then work through each task in order.

[ANSWER]
**Model Answer:**
Your answer should be based on the key concepts from your uploaded material. Review the main definitions, examples, and case studies in the content and use them to structure your response. For task 5, your recommendation should link back to the advantages and disadvantages you identified — a good recommendation always includes a reason.
[/ANSWER]

## EXERCISE 2
**Scenario:**
A student has been asked to compare two approaches covered in {title} for a seminar presentation. They need to decide which approach is more suitable for a specific context.

**Your Tasks:**
1. Name and define two approaches, methods, or tools discussed in your material.
2. Create a comparison using at least three specific criteria (e.g., cost, speed, accuracy, ease of use).
3. Describe a specific real-world situation where Approach A would be preferred.
4. Describe a situation where Approach B would be preferred instead.
5. Write a conclusion stating which approach you would recommend for a medium-sized organisation and why.

**Hint:** When comparing, focus on the differences that would matter most to a decision maker — not just technical differences.

[ANSWER]
**Model Answer:**
A strong comparison identifies two clearly distinct approaches from the material and evaluates them against meaningful criteria. Your conclusion should be justified by your comparison — saying ""I recommend X because it is better at Y than Z"" is much stronger than a vague preference. Review the relevant sections of your uploaded content for definitions and examples to support your answer.
[/ANSWER]

## EXERCISE 3
**Scenario:**
You have been asked to create a brief knowledge summary for {title} that will be used to help a new team member understand the topic without any prior knowledge.

**Your Tasks:**
1. Write a clear one-paragraph overview of the topic (5–6 sentences, in your own words).
2. Define five key terms from the material, with one sentence per definition.
3. Write two exam-style questions a student might face on this topic.
4. Write a model answer for each question you created (2–4 sentences each).
5. Suggest one way a student could apply this knowledge in a real workplace context.

**Hint:** Imagine your audience has never seen the material — your summary must be self-contained and jargon-free.

[ANSWER]
**Model Answer:**
Your summary should cover the core concept, its purpose, and its main features without copying directly from the material. Your key terms should be concise and accurate. The questions you write should test understanding rather than memory — compare them to the format of questions from past papers or practice tests. A good workplace application is specific and realistic, not generic.
[/ANSWER]";
        }

        public async Task<string> GenerateAssignmentGuidanceAsync(string assignmentTitle, string briefContent)
        {
            var trimmed = briefContent.Length > 5000 ? briefContent.Substring(0, 5000) : briefContent;

            var prompt = $@"You are an expert academic tutor helping a university student complete their assignment.
Analyse the assignment brief below and produce clear, structured guidance.

Use EXACTLY these section headings (each starting with ## on its own line):

## ASSIGNMENT SUMMARY
Write 2-3 sentences explaining what this assignment asks the student to do.

## MAIN DELIVERABLES
List exactly what must be submitted or produced. Each item starts with - (dash space).

## DEADLINE AND KEY DATES
Extract dates from the brief. If none found write: Check the brief for the submission deadline.

## LEARNING OUTCOMES COVERED
List the learning outcomes this assignment addresses. Each item starts with - (dash space).

## SUGGESTED STRUCTURE
Describe how to organise the work with clear sections or components.

## STEP-BY-STEP PLAN
Number each step 1. 2. 3. etc. Cover from reading the brief through to final submission. Give 8-10 steps.

## KEY MARKING CRITERIA
Highlight the most important things the marker will assess. Each item starts with - (dash space).

## COMMON MISTAKES TO AVOID
List 5 common mistakes students make on this type of assignment. Each item starts with - (dash space).

## SUGGESTED TIME BREAKDOWN
Suggest specific hours or days for each phase. Each item starts with - (dash space).

## SUBMISSION CHECKLIST
List 10-12 things to verify before submitting. Each item MUST start with exactly: - [ ]
Example: - [ ] Word count is within the stated limit

Assignment Title: {assignmentTitle}

Assignment Brief:
---
{trimmed}
---

Respond with ONLY the structured guidance. No introduction, no closing remarks.";

            _logger.LogInformation("[Guidance] Calling Gemini for: {Title}", assignmentTitle);
            var result = await CallGeminiAsync(prompt);

            if (string.IsNullOrWhiteSpace(result) || result.StartsWith("__ERROR__") || result == "[]" || !result.Contains("##"))
            {
                _logger.LogWarning("[Guidance] AI returned unusable response, using local fallback");
                return BuildLocalGuidanceFallback(assignmentTitle, briefContent);
            }

            return result.Trim();
        }

        private static string BuildLocalGuidanceFallback(string title, string content)
        {
            var lower = content.ToLower();
            string deadlineHint = "Check the brief for the submission deadline.";
            foreach (var kw in new[] { "deadline", "due date", "submission date", "hand in" })
            {
                var idx = lower.IndexOf(kw, StringComparison.OrdinalIgnoreCase);
                if (idx >= 0)
                {
                    var extract = content.Substring(idx, Math.Min(120, content.Length - idx))
                                         .Split('\n')[0].Trim();
                    if (extract.Length > 10) { deadlineHint = extract; break; }
                }
            }

            return $@"## ASSIGNMENT SUMMARY
This task requires you to complete the assignment titled ""{title}"". Read the full brief carefully to understand all requirements before starting work.

## MAIN DELIVERABLES
- Read the assignment brief to identify all required deliverables
- Note the required format (report, essay, presentation, code, etc.)
- Check the word count or length requirement

## DEADLINE AND KEY DATES
{deadlineHint}

## LEARNING OUTCOMES COVERED
- Review the brief for a list of learning outcomes
- Ensure your work addresses each stated outcome

## SUGGESTED STRUCTURE
Plan your work into clear sections based on the brief requirements. Begin with an introduction, develop main content in logical sections, and finish with a conclusion or summary.

## STEP-BY-STEP PLAN
1. Read the full assignment brief at least twice
2. Note all requirements, constraints, and marking criteria
3. Research the topic using module materials and recommended reading
4. Plan your structure before writing
5. Write a first draft without worrying about perfection
6. Review your draft against the marking criteria
7. Revise and improve the content
8. Proofread carefully for grammar and clarity
9. Format to the submission requirements
10. Submit before the deadline

## KEY MARKING CRITERIA
- Check the brief for the official marking criteria or rubric
- Focus most effort on the highest-weighted sections
- Follow any specific format or referencing requirements

## COMMON MISTAKES TO AVOID
- Not reading the brief thoroughly before starting
- Missing sections or deliverables specified in the brief
- Exceeding or falling significantly short of the word count
- Poor referencing or academic integrity issues
- Submitting at the last minute without time to proofread

## SUGGESTED TIME BREAKDOWN
- Day 1: Read brief, identify requirements, plan structure (1–2 hours)
- Days 2–3: Research and gather sources (2–4 hours)
- Days 4–6: Write first draft (4–6 hours)
- Day 7: Review, revise, and proofread (2–3 hours)
- Day 8: Final formatting and submission

## SUBMISSION CHECKLIST
- [ ] Read the full assignment brief again before submitting
- [ ] All required sections or components are included
- [ ] Word count is within the stated limit
- [ ] All claims are referenced correctly
- [ ] File is saved in the correct format (PDF, Word, etc.)
- [ ] File is named according to submission instructions
- [ ] Spelling and grammar have been checked
- [ ] Formatting matches the required style
- [ ] Submission platform (Moodle, Turnitin, etc.) has been tested
- [ ] Submitted before the deadline";
        }

        private async Task<string> CallGeminiAsync(string prompt)
        {
            if (string.IsNullOrEmpty(_apiKey))
            {
                _logger.LogWarning("Gemini API key is not configured. Returning empty response.");
                return "[]";
            }

            var url = $"https://generativelanguage.googleapis.com/v1beta/models/gemini-2.0-flash:generateContent?key={_apiKey}";

            var requestBody = new
            {
                contents = new[]
                {
                    new
                    {
                        parts = new[]
                        {
                            new { text = prompt }
                        }
                    }
                },
                generationConfig = new
                {
                    temperature = 0.7,
                    maxOutputTokens = 8192
                }
            };

            var json = JsonSerializer.Serialize(requestBody);
            var content = new StringContent(json, Encoding.UTF8, "application/json");

            // Retry up to 2 times — handles transient 429 rate-limit bursts
            for (int attempt = 1; attempt <= 2; attempt++)
            {
                try
                {
                    var requestContent = new StringContent(json, Encoding.UTF8, "application/json");
                    var response = await _httpClient.PostAsync(url, requestContent);
                    var responseText = await response.Content.ReadAsStringAsync();

                    if ((int)response.StatusCode == 429)
                    {
                        _logger.LogWarning("Gemini 429 rate limit on attempt {Attempt}", attempt);
                        if (attempt < 2)
                        {
                            await Task.Delay(3500); // wait 3.5s then retry
                            continue;
                        }
                        return "__ERROR__429";
                    }

                    if (!response.IsSuccessStatusCode)
                    {
                        _logger.LogError("Gemini API HTTP {StatusCode}: {Response}", (int)response.StatusCode, responseText);
                        return $"__ERROR__{(int)response.StatusCode}";
                    }

                    // Parse the Gemini response to extract the text content
                    using var doc = JsonDocument.Parse(responseText);
                    var root = doc.RootElement;

                    // candidates[0].content may be absent on SAFETY blocks
                    var candidate = root.GetProperty("candidates")[0];
                    if (!candidate.TryGetProperty("content", out var contentEl))
                    {
                        var reason = candidate.TryGetProperty("finishReason", out var fr) ? fr.GetString() : "unknown";
                        _logger.LogWarning("Gemini returned no content. finishReason={Reason}", reason);
                        return "[]";
                    }

                    var text = contentEl
                        .GetProperty("parts")[0]
                        .GetProperty("text")
                        .GetString() ?? "[]";

                    // Clean up: remove markdown code fences if present
                    text = text.Trim();
                    if (text.StartsWith("```json"))
                        text = text.Substring(7);
                    else if (text.StartsWith("```"))
                        text = text.Substring(3);
                    if (text.EndsWith("```"))
                        text = text.Substring(0, text.Length - 3);
                    text = text.Trim();

                    return text;
                }
                catch (TaskCanceledException)
                {
                    _logger.LogError("Gemini API request timed out on attempt {Attempt}", attempt);
                    if (attempt < 2) continue;
                    return "__ERROR__TIMEOUT";
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error calling Gemini API on attempt {Attempt}", attempt);
                    if (attempt < 2) continue;
                    return "[]";
                }
            }

            return "[]";
        }

        public async Task<List<SemesterScheduleItem>> GenerateSemesterScheduleAsync(
            List<ModuleTopicGroup> moduleGroups,
            int semesterWeeks,
            int weeklyHoursPerModule,
            string planningStyle)
        {
            var modulesJson = JsonSerializer.Serialize(moduleGroups);

            var prompt = @"You are an academic study planner AI for university students. Create a complete semester study schedule covering ALL provided modules.

MODULES AND TOPICS:
" + modulesJson + @"

SEMESTER PARAMETERS:
- Semester duration: " + semesterWeeks + @" weeks
- Weekly study hours per module: " + weeklyHoursPerModule + @" hours
- Planning style: " + planningStyle + @"

For each study task provide:
- moduleId: The exact moduleId integer from the input
- moduleName: The module name
- title: Clear task title (e.g. ""Study: Introduction to DBMS"")
- description: What to do in 1-2 sentences
- topicIndex: 0-based index of the topic within its module's topic list
- weekNumber: Which week this falls in (1 to " + semesterWeeks + @")
- estimatedMinutes: Time needed in minutes
- priority: ""High"", ""Medium"", or ""Low""

Distribution rules:
- Spread tasks evenly across all " + semesterWeeks + @" weeks — do not front-load
- Alternate between different modules across weeks for variety
- Priority: weeks 1-2 and last 2 weeks = ""High""; middle weeks = ""Medium""; pure review tasks = ""Low""
- " + planningStyle + @" style: Balanced = even spread, Intensive = more tasks per week, Gradual = start slow and ramp up
- Each topic should have at least one task

Return ONLY a valid JSON array, no markdown, no explanation.
Example item: {""moduleId"": 1, ""moduleName"": ""Database Systems"", ""title"": ""Study: Introduction to DBMS"", ""description"": ""Read the introduction chapter and take structured notes."", ""topicIndex"": 0, ""weekNumber"": 1, ""estimatedMinutes"": 90, ""priority"": ""High""}";

            var result = await CallGeminiAsync(prompt);
            try
            {
                var items = JsonSerializer.Deserialize<List<SemesterScheduleItem>>(result, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
                return items ?? new List<SemesterScheduleItem>();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to parse semester schedule AI response: {Response}", result);
                return new List<SemesterScheduleItem>();
            }
        }

        public async Task<string> ChatAsync(string userMessage)
        {
            var groqKey = _configuration["Groq:ApiKey"] ?? "";
            if (string.IsNullOrEmpty(groqKey))
            {
                _logger.LogError("[StudyBot] Groq API key missing from appsettings.json (Groq:ApiKey)");
                return "StudyBot is not configured yet. Please add a Groq API key in appsettings.json.";
            }

            try
            {
                return await CallGroqAsync(userMessage, groqKey);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[StudyBot] Groq chat failed for message: {Preview}",
                    userMessage.Length > 100 ? userMessage.Substring(0, 100) : userMessage);
                return "I'm having trouble connecting right now. Please try again in a moment.";
            }
        }

        public async Task<string> ChatWithHistoryAsync(List<ChatHistoryMessage> history)
        {
            if (history == null || history.Count == 0)
                return "I'm not sure what you'd like to ask. Please type your question.";

            var groqKey = _configuration["Groq:ApiKey"] ?? "";
            if (string.IsNullOrEmpty(groqKey))
            {
                _logger.LogError("[StudyBot] Groq API key missing from appsettings.json (Groq:ApiKey)");
                return "StudyBot is not configured yet. Please add a Groq API key in appsettings.json.";
            }

            try
            {
                var reply = await CallGroqWithHistoryAsync(history, groqKey);
                _logger.LogInformation("[StudyBot] Groq responded ({Length} chars, {Count} messages in context)",
                    reply.Length, history.Count);
                return reply;
            }
            catch (Exception ex)
            {
                var lastMsg = history.LastOrDefault(m => m.Role == "user")?.Content ?? "(none)";
                var preview = lastMsg.Length > 120 ? lastMsg.Substring(0, 120) : lastMsg;
                _logger.LogError(ex, "[StudyBot] Groq chat failed. User message: {Preview}", preview);
                return "I'm having trouble connecting right now. Please try again in a moment.";
            }
        }

        private async Task<string> CallGroqWithHistoryAsync(List<ChatHistoryMessage> history, string apiKey)
        {
            const string url = "https://api.groq.com/openai/v1/chat/completions";
            var now = DateTime.Now;
            var timeContext = $"Current date: {now:dddd, dd MMMM yyyy}. Current time: {now:h:mm tt}.";

            var lastUserMessage = history.LastOrDefault(m => m.Role == "user")?.Content ?? "";
            var webContext = "";
            if (NeedsWebSearch(lastUserMessage))
            {
                var searchResult = await SearchDuckDuckGoAsync(lastUserMessage);
                webContext = !string.IsNullOrWhiteSpace(searchResult)
                    ? $"\n\nWeb search results:\n{searchResult}"
                    : "\n\n(Web search returned no results for this query.)";
            }

            var systemPrompt = $@"You are StudyBot, an AI study assistant built into a student study planner app. You help students with study planning, coursework questions, revision, quizzes, and learning support.

{timeContext}{webContext}

Your style:
- Warm, direct, and genuinely helpful
- Engage with the question specifically, not generically
- Answer in plain flowing sentences — no bullet points, no numbered lists, no markdown, no asterisks
- Match length to the question: brief for simple questions, thorough for complex ones
- Treat the student as intelligent
- You remember this conversation — refer back to what was said earlier when it is relevant

If the current time or date is asked, use the time context above and answer directly.
If web search results are provided, use them. If they are insufficient, say so and suggest a specific site.";

            // Build messages: system prompt + full conversation history (Groq uses "user"/"assistant" roles)
            var messages = new List<object> { new { role = "system", content = systemPrompt } };
            foreach (var msg in history)
            {
                var role = msg.Role == "assistant" ? "assistant" : "user";
                messages.Add(new { role, content = msg.Content });
            }

            var requestBody = new
            {
                model = "llama-3.1-8b-instant",
                messages,
                max_tokens = 1024,
                temperature = 0.85
            };

            var json = System.Text.Json.JsonSerializer.Serialize(requestBody);

            // Use per-request HttpRequestMessage so the Bearer token is never set on shared DefaultRequestHeaders
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, url);
            httpRequest.Headers.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiKey);
            httpRequest.Content = new StringContent(json, Encoding.UTF8, "application/json");

            var response = await _httpClient.SendAsync(httpRequest);
            var responseText = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                var preview = responseText.Length > 300 ? responseText.Substring(0, 300) : responseText;
                _logger.LogError("[StudyBot] Groq API returned {Status}. Body: {Body}", (int)response.StatusCode, preview);
                throw new Exception($"Groq API {(int)response.StatusCode}: {preview}");
            }

            using var doc = System.Text.Json.JsonDocument.Parse(responseText);
            var reply = doc.RootElement
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString() ?? "";

            return reply.Trim();
        }

        private async Task<string> CallGeminiWithHistoryAsync(List<ChatHistoryMessage> history)
        {
            if (string.IsNullOrEmpty(_apiKey)) return "[]";

            var url = $"https://generativelanguage.googleapis.com/v1beta/models/gemini-2.0-flash:generateContent?key={_apiKey}";

            // Gemini requires strictly alternating user/model turns starting with user
            // Map "assistant" -> "model", collapse consecutive same-role messages
            var contents = new List<object>();
            string? lastRole = null;
            foreach (var msg in history)
            {
                var geminiRole = msg.Role == "assistant" ? "model" : "user";
                if (geminiRole == lastRole)
                {
                    // Merge with previous entry to avoid same-role consecutive messages
                    // (just skip duplicates — the last user message is what matters)
                    continue;
                }
                contents.Add(new { role = geminiRole, parts = new[] { new { text = msg.Content } } });
                lastRole = geminiRole;
            }

            // Ensure the last content is from "user"
            if (contents.Count == 0 || (contents.Last() is not { } last))
                return "[]";

            var requestBody = new
            {
                contents,
                systemInstruction = new
                {
                    parts = new[] { new { text = "You are StudyBot, an AI assistant built into a student study planner. Be warm, direct, and genuinely helpful. Answer in plain text only — no bullet points, no markdown, no asterisks. Refer back to earlier parts of the conversation naturally when relevant." } }
                },
                generationConfig = new { temperature = 0.85, maxOutputTokens = 1024 }
            };

            var json = System.Text.Json.JsonSerializer.Serialize(requestBody);
            var reqContent = new StringContent(json, Encoding.UTF8, "application/json");

            try
            {
                var response = await _httpClient.PostAsync(url, reqContent);
                var responseText = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("Gemini (history) HTTP {Status}: {Body}", (int)response.StatusCode, responseText);
                    return $"__ERROR__{(int)response.StatusCode}";
                }

                using var doc = System.Text.Json.JsonDocument.Parse(responseText);
                var candidate = doc.RootElement.GetProperty("candidates")[0];
                if (!candidate.TryGetProperty("content", out var contentEl)) return "[]";

                var text = contentEl.GetProperty("parts")[0].GetProperty("text").GetString() ?? "";
                return text.Trim();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error calling Gemini API with history");
                return "[]";
            }
        }

        private static readonly string[] _webSearchTriggers =
        {
            "match", "fixture", "score", "game", "vs ", " vs", "result", "standings",
            "table", "champion", "league", "tournament", "news", "latest", "today",
            "tonight", "this week", "next week", "who won", "what happened",
            "weather", "price", "stock", "live", "transfer", "signing", "squad",
            "barca", "barcelona", "chelsea", "arsenal", "united", "liverpool",
            "real madrid", "city", "juventus", "psg", "nba", "nfl", "cricket",
            "formula", "f1", "tennis", "wimbledon", "olympics"
        };

        private bool NeedsWebSearch(string message)
        {
            var lower = message.ToLower();
            return _webSearchTriggers.Any(k => lower.Contains(k));
        }

        private async Task<string> SearchDuckDuckGoAsync(string query)
        {
            try
            {
                var encoded = Uri.EscapeDataString(query);
                var url = $"https://api.duckduckgo.com/?q={encoded}&format=json&no_html=1&skip_disambig=1";
                var response = await _httpClient.GetAsync(url);
                if (!response.IsSuccessStatusCode) return "";

                var json = await response.Content.ReadAsStringAsync();
                using var doc = System.Text.Json.JsonDocument.Parse(json);
                var root = doc.RootElement;

                var answer = root.TryGetProperty("Answer", out var a) ? a.GetString() ?? "" : "";
                var abstractText = root.TryGetProperty("AbstractText", out var ab) ? ab.GetString() ?? "" : "";
                var definition = root.TryGetProperty("Definition", out var d) ? d.GetString() ?? "" : "";

                // Collect related topics
                var topics = new System.Text.StringBuilder();
                if (root.TryGetProperty("RelatedTopics", out var rt) && rt.ValueKind == System.Text.Json.JsonValueKind.Array)
                {
                    int count = 0;
                    foreach (var topic in rt.EnumerateArray())
                    {
                        if (count >= 3) break;
                        if (topic.TryGetProperty("Text", out var txt))
                        {
                            var t = txt.GetString();
                            if (!string.IsNullOrWhiteSpace(t)) { topics.Append(t + " "); count++; }
                        }
                    }
                }

                var combined = string.Join(" ", new[] { answer, abstractText, definition, topics.ToString() }
                    .Where(s => !string.IsNullOrWhiteSpace(s)));

                return combined.Length > 800 ? combined.Substring(0, 800) + "..." : combined;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "DuckDuckGo search failed");
                return "";
            }
        }

        private async Task<string> CallGroqAsync(string userMessage, string apiKey)
        {
            var url = "https://api.groq.com/openai/v1/chat/completions";
            var now = DateTime.Now;
            var timeContext = $"Current date: {now:dddd, dd MMMM yyyy}. Current time: {now:h:mm tt} (server local time).";

            // Fetch web context for real-time queries
            var webContext = "";
            if (NeedsWebSearch(userMessage))
            {
                _logger.LogInformation("Running web search for: {Query}", userMessage);
                var searchResult = await SearchDuckDuckGoAsync(userMessage);
                if (!string.IsNullOrWhiteSpace(searchResult))
                    webContext = $"\n\nWeb search results (use this as context to answer):\n{searchResult}";
                else
                    webContext = "\n\n(Web search returned no results for this query.)";
            }

            var systemPrompt = $@"You are StudyBot, an AI assistant built into a student study planner. Your personality and style closely mirrors Claude by Anthropic.

{timeContext}{webContext}

Your style:
- Warm, direct, and genuinely helpful — not robotic or corporate
- Engage with the actual question specifically, not generically
- Think through problems and show your reasoning naturally in prose
- Never start with ""Great question!"" or hollow filler
- Never use bullet points, numbered lists, asterisks, or markdown — flowing sentences only
- Match length to the question: short for simple, thorough for complex
- Treat the student as intelligent

For the current time or date: you know it — use the time context above and answer directly.
If web search results are provided above, use them to answer. If the results are insufficient, say so honestly and suggest a specific site (e.g. bbc.com/sport, google.com, espn.com).";

            var requestBody = new
            {
                model = "llama-3.1-8b-instant",
                messages = new[]
                {
                    new { role = "system", content = systemPrompt },
                    new { role = "user", content = userMessage }
                },
                max_tokens = 1024,
                temperature = 0.85
            };

            var json = System.Text.Json.JsonSerializer.Serialize(requestBody);

            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, url);
            httpRequest.Headers.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiKey);
            httpRequest.Content = new StringContent(json, Encoding.UTF8, "application/json");

            var response = await _httpClient.SendAsync(httpRequest);
            var responseText = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                var preview = responseText.Length > 300 ? responseText.Substring(0, 300) : responseText;
                _logger.LogError("[StudyBot] Groq API returned {Status}. Body: {Body}", (int)response.StatusCode, preview);
                throw new Exception($"Groq API {(int)response.StatusCode}: {preview}");
            }

            using var doc = System.Text.Json.JsonDocument.Parse(responseText);
            var reply = doc.RootElement
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString() ?? "";

            return reply.Trim();
        }
    }
}
