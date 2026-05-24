using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using StudyPlanner.Data;
using StudyPlanner.Models;
using System.IO;
using System.Security.Claims;

namespace StudyPlanner.Controllers
{
    public class SettingsController : AppController
    {
        private readonly ApplicationDbContext _context;
        private readonly IWebHostEnvironment  _env;
        private readonly IConfiguration       _config;

        public SettingsController(
            ApplicationDbContext context,
            IWebHostEnvironment  env,
            IConfiguration       config)
        {
            _context = context;
            _env     = env;
            _config  = config;
        }

        // ── Helpers ──────────────────────────────────────────────────────────────

        private UserSettings LoadOrCreateSettings(int userId)
        {
            var s = _context.UserSettings.FirstOrDefault(x => x.UserId == userId);
            if (s != null) return s;
            s = new UserSettings { UserId = userId };
            _context.UserSettings.Add(s);
            _context.SaveChanges();
            return s;
        }

        // ── GET Index ─────────────────────────────────────────────────────────────

        public IActionResult Index()
        {
            var userId   = CurrentUserId;
            var user     = _context.Users.FirstOrDefault(u => u.UserId == userId);
            var settings = LoadOrCreateSettings(userId);
            var calToken = _context.GoogleCalendarTokens.FirstOrDefault(t => t.UserId == userId);
            var interval = _config.GetValue<int>("CalendarConflictChecker:IntervalMinutes", 5);

            ViewBag.UserFullName       = user?.FullName ?? "";
            ViewBag.UserEmail          = user?.Email ?? "";
            ViewBag.ProfilePicturePath = user?.ProfilePicturePath;
            ViewBag.LastLoginAt        = user?.LastLoginAt;
            ViewBag.CreatedAt          = user?.CreatedAt;
            ViewBag.Settings           = settings;
            ViewBag.CalendarConnected  = calToken != null;
            ViewBag.AutoReschedule     = calToken?.AutoRescheduleEnabled ?? false;
            ViewBag.AutoConflictCheck  = calToken?.AutoConflictCheckEnabled ?? true;
            ViewBag.ConflictInterval   = interval;

            return View();
        }

        // ── Profile ──────────────────────────────────────────────────────────────

        [HttpPost]
        public async Task<IActionResult> UpdateProfile(string fullName, string email)
        {
            if (string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(email))
            {
                TempData["ProfileError"] = "Name and email are required.";
                return RedirectToAction("Index", "Settings", null, "profile");
            }

            var user = _context.Users.FirstOrDefault(u => u.UserId == CurrentUserId);
            if (user == null) return NotFound();

            user.FullName = fullName.Trim();
            user.Email    = email.Trim();
            _context.SaveChanges();

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.UserId.ToString()),
                new Claim(ClaimTypes.Name,  user.FullName),
                new Claim(ClaimTypes.Email, user.Email)
            };
            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));

            TempData["ProfileMessage"] = "Profile updated successfully.";
            return RedirectToAction("Index", "Settings", null, "profile");
        }

        [HttpPost]
        public async Task<IActionResult> UploadProfilePicture(IFormFile profilePicture)
        {
            if (profilePicture == null || profilePicture.Length == 0)
            {
                TempData["ProfileError"] = "Please select a photo to upload.";
                return RedirectToAction("Index", "Settings", null, "profile");
            }

            var ext = Path.GetExtension(profilePicture.FileName).ToLowerInvariant();
            if (ext != ".jpg" && ext != ".jpeg" && ext != ".png")
            {
                TempData["ProfileError"] = "Only JPG and PNG images are supported.";
                return RedirectToAction("Index", "Settings", null, "profile");
            }

            if (profilePicture.Length > 2 * 1024 * 1024)
            {
                TempData["ProfileError"] = "Photo must be under 2 MB.";
                return RedirectToAction("Index", "Settings", null, "profile");
            }

            var user = _context.Users.FirstOrDefault(u => u.UserId == CurrentUserId);
            if (user == null) return NotFound();

            if (!string.IsNullOrEmpty(user.ProfilePicturePath))
            {
                var oldFull = Path.Combine(_env.WebRootPath,
                    user.ProfilePicturePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
                if (System.IO.File.Exists(oldFull))
                    System.IO.File.Delete(oldFull);
            }

            var folder   = Path.Combine(_env.WebRootPath, "images", "profiles");
            Directory.CreateDirectory(folder);

            var fileName = $"{CurrentUserId}_{Guid.NewGuid():N}{ext}";
            var fullPath = Path.Combine(folder, fileName);

            using (var stream = new FileStream(fullPath, FileMode.Create))
                await profilePicture.CopyToAsync(stream);

            user.ProfilePicturePath = $"/images/profiles/{fileName}";
            _context.SaveChanges();

            TempData["ProfileMessage"] = "Profile picture updated.";
            return RedirectToAction("Index", "Settings", null, "profile");
        }

        [HttpPost]
        public IActionResult RemoveProfilePicture()
        {
            var user = _context.Users.FirstOrDefault(u => u.UserId == CurrentUserId);
            if (user == null) return NotFound();

            if (!string.IsNullOrEmpty(user.ProfilePicturePath))
            {
                var fullPath = Path.Combine(_env.WebRootPath,
                    user.ProfilePicturePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
                if (System.IO.File.Exists(fullPath))
                    System.IO.File.Delete(fullPath);

                user.ProfilePicturePath = null;
                _context.SaveChanges();
            }

            TempData["ProfileMessage"] = "Profile picture removed.";
            return RedirectToAction("Index", "Settings", null, "profile");
        }

        // ── Password ─────────────────────────────────────────────────────────────

        [HttpPost]
        public IActionResult ChangePassword(string currentPassword, string newPassword, string confirmPassword)
        {
            var user = _context.Users.FirstOrDefault(u => u.UserId == CurrentUserId);
            if (user == null) return NotFound();

            bool currentValid = false;
            try { currentValid = BCrypt.Net.BCrypt.Verify(currentPassword, user.PasswordHash); } catch { }
            if (!currentValid) currentValid = user.PasswordHash == currentPassword;

            if (!currentValid)
            {
                TempData["PasswordError"] = "Current password is incorrect.";
                return RedirectToAction("Index", "Settings", null, "security");
            }

            if (newPassword != confirmPassword)
            {
                TempData["PasswordError"] = "New passwords do not match.";
                return RedirectToAction("Index", "Settings", null, "security");
            }

            if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
            {
                TempData["PasswordError"] = "New password must be at least 6 characters.";
                return RedirectToAction("Index", "Settings", null, "security");
            }

            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
            _context.SaveChanges();

            TempData["PasswordMessage"] = "Password changed successfully.";
            return RedirectToAction("Index", "Settings", null, "security");
        }

        // ── Notifications ────────────────────────────────────────────────────────

        [HttpPost]
        public IActionResult SaveNotifications(
            bool reminderNotifications  = false,
            bool emailReminders         = false,
            bool conflictNotifications  = false,
            bool studyPlanNotifications = false)
        {
            var s = LoadOrCreateSettings(CurrentUserId);
            s.ReminderNotifications  = reminderNotifications;
            s.EmailReminders         = emailReminders;
            s.ConflictNotifications  = conflictNotifications;
            s.StudyPlanNotifications = studyPlanNotifications;
            _context.SaveChanges();

            TempData["NotificationsMessage"] = "Notification preferences saved.";
            return RedirectToAction("Index", "Settings", null, "notifications");
        }

        // ── AI Preferences ───────────────────────────────────────────────────────

        [HttpPost]
        public IActionResult SaveAiPreferences(
            bool   aiAssistanceEnabled = false,
            string aiSupportStyle      = "Detailed",
            bool   studyBotMemory      = false)
        {
            var s = LoadOrCreateSettings(CurrentUserId);
            s.AiAssistanceEnabled = aiAssistanceEnabled;
            s.AiSupportStyle      = aiSupportStyle;
            s.StudyBotMemory      = studyBotMemory;
            _context.SaveChanges();

            TempData["AiMessage"] = "AI preferences saved.";
            return RedirectToAction("Index", "Settings", null, "ai");
        }

        [HttpPost]
        public IActionResult ClearChatHistory()
        {
            var userId  = CurrentUserId;
            var convIds = _context.ChatConversations
                .Where(c => c.UserId == userId)
                .Select(c => c.ChatConversationId)
                .ToList();

            _context.ChatMessages.RemoveRange(
                _context.ChatMessages.Where(m => convIds.Contains(m.ChatConversationId)));
            _context.ChatConversations.RemoveRange(
                _context.ChatConversations.Where(c => c.UserId == userId));
            _context.SaveChanges();

            TempData["AiMessage"] = "StudyBot conversation history cleared.";
            return RedirectToAction("Index", "Settings", null, "ai");
        }

        // ── Appearance ───────────────────────────────────────────────────────────

        [HttpPost]
        public IActionResult SaveAppearance(string theme = "light", bool compactMode = false)
        {
            var s = LoadOrCreateSettings(CurrentUserId);
            s.Theme       = theme;
            s.CompactMode = compactMode;
            _context.SaveChanges();

            TempData["AppearanceMessage"] = "Appearance preferences saved.";
            return RedirectToAction("Index", "Settings", null, "appearance");
        }

        // ── Study Preferences ────────────────────────────────────────────────────

        [HttpPost]
        public IActionResult SaveStudyPreferences(
            List<string>? preferredStudyDays,
            string studyStartTime       = "09:00",
            string studyEndTime         = "17:00",
            int    dailyStudyLimitHours = 4,
            int    weeklyStudyHoursGoal = 12,
            bool   breakReminderEnabled = false,
            bool   avoidLateNight       = false,
            string planningStyle        = "Balanced",
            string sessionLength        = "Medium (60-90 minutes)")
        {
            var s = LoadOrCreateSettings(CurrentUserId);
            s.PreferredStudyDays   = string.Join(",", preferredStudyDays ?? new List<string>());
            s.StudyStartTime       = studyStartTime;
            s.StudyEndTime         = studyEndTime;
            s.DailyStudyLimitHours = Math.Clamp(dailyStudyLimitHours, 1, 16);
            s.WeeklyStudyHoursGoal = Math.Clamp(weeklyStudyHoursGoal, 1, 100);
            s.BreakReminderEnabled = breakReminderEnabled;
            s.AvoidLateNight       = avoidLateNight;
            s.PlanningStyle        = planningStyle;
            s.SessionLength        = sessionLength;
            _context.SaveChanges();

            TempData["StudyMessage"] = "Study preferences saved.";
            return RedirectToAction("Index", "Settings", null, "study");
        }

        // ── Legacy ───────────────────────────────────────────────────────────────

        [HttpPost]
        public IActionResult SavePreferences()
        {
            TempData["PreferencesMessage"] = "Preferences saved successfully.";
            return RedirectToAction("Index");
        }

        // ── Danger Zone ──────────────────────────────────────────────────────────

        [HttpPost]
        public IActionResult ClearStudyPlans()
        {
            var userId  = CurrentUserId;
            var taskIds = _context.Tasks.Where(t => t.UserId == userId).Select(t => t.TaskItemId).ToList();
            _context.Reminders.RemoveRange(_context.Reminders.Where(r => taskIds.Contains(r.TaskId)));
            _context.Tasks.RemoveRange(_context.Tasks.Where(t => t.UserId == userId));

            var syllabusIds = _context.Syllabi.Where(s => s.UserId == userId).Select(s => s.SyllabusId).ToList();
            var topicIds    = _context.SyllabusTopics.Where(t => syllabusIds.Contains(t.SyllabusId)).Select(t => t.SyllabusTopicId).ToList();
            _context.QuizAttempts.RemoveRange(_context.QuizAttempts.Where(a => topicIds.Contains(a.SyllabusTopicId)));
            _context.QuizQuestions.RemoveRange(_context.QuizQuestions.Where(q => topicIds.Contains(q.SyllabusTopicId)));
            _context.SyllabusTopics.RemoveRange(_context.SyllabusTopics.Where(t => syllabusIds.Contains(t.SyllabusId)));
            _context.Syllabi.RemoveRange(_context.Syllabi.Where(s => s.UserId == userId));
            _context.SaveChanges();

            TempData["DangerMessage"] = "All tasks, study plans, and related data have been deleted.";
            return RedirectToAction("Index", "Settings", null, "danger");
        }

        [HttpPost]
        public IActionResult ClearMaterials()
        {
            var userId    = CurrentUserId;
            var materials = _context.ModuleMaterials.Where(m => m.UserId == userId).ToList();

            foreach (var mat in materials)
            {
                if (!string.IsNullOrEmpty(mat.FilePath))
                {
                    var full = Path.Combine(_env.WebRootPath,
                        mat.FilePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
                    if (System.IO.File.Exists(full)) System.IO.File.Delete(full);
                }
            }

            _context.ModuleMaterials.RemoveRange(materials);
            _context.SaveChanges();

            TempData["DangerMessage"] = "All uploaded materials have been deleted.";
            return RedirectToAction("Index", "Settings", null, "danger");
        }

        [HttpPost]
        public IActionResult ClearCalendarData()
        {
            var userId = CurrentUserId;
            _context.CalendarConflicts.RemoveRange(_context.CalendarConflicts.Where(c => c.UserId == userId));
            var token = _context.GoogleCalendarTokens.FirstOrDefault(t => t.UserId == userId);
            if (token != null) _context.GoogleCalendarTokens.Remove(token);
            _context.SaveChanges();

            TempData["DangerMessage"] = "Calendar sync data cleared. You will need to reconnect Google Calendar.";
            return RedirectToAction("Index", "Settings", null, "danger");
        }

        [HttpPost]
        public IActionResult DeleteAccount()
        {
            var userId  = CurrentUserId;
            var taskIds = _context.Tasks.Where(t => t.UserId == userId).Select(t => t.TaskItemId).ToList();

            _context.Reminders.RemoveRange(_context.Reminders.Where(r => taskIds.Contains(r.TaskId)));

            var syllabusIds = _context.Syllabi.Where(s => s.UserId == userId).Select(s => s.SyllabusId).ToList();
            var topicIds    = _context.SyllabusTopics.Where(t => syllabusIds.Contains(t.SyllabusId)).Select(t => t.SyllabusTopicId).ToList();
            _context.QuizAttempts.RemoveRange(_context.QuizAttempts.Where(a => topicIds.Contains(a.SyllabusTopicId)));
            _context.QuizQuestions.RemoveRange(_context.QuizQuestions.Where(q => topicIds.Contains(q.SyllabusTopicId)));
            _context.SyllabusTopics.RemoveRange(_context.SyllabusTopics.Where(t => syllabusIds.Contains(t.SyllabusId)));
            _context.Syllabi.RemoveRange(_context.Syllabi.Where(s => s.UserId == userId));
            _context.Tasks.RemoveRange(_context.Tasks.Where(t => t.UserId == userId));

            var materials = _context.ModuleMaterials.Where(m => m.UserId == userId).ToList();
            foreach (var mat in materials)
            {
                if (!string.IsNullOrEmpty(mat.FilePath))
                {
                    var full = Path.Combine(_env.WebRootPath,
                        mat.FilePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
                    if (System.IO.File.Exists(full)) System.IO.File.Delete(full);
                }
            }
            _context.ModuleMaterials.RemoveRange(materials);
            _context.Modules.RemoveRange(_context.Modules.Where(m => m.UserId == userId));

            var convIds = _context.ChatConversations.Where(c => c.UserId == userId).Select(c => c.ChatConversationId).ToList();
            _context.ChatMessages.RemoveRange(_context.ChatMessages.Where(m => convIds.Contains(m.ChatConversationId)));
            _context.ChatConversations.RemoveRange(_context.ChatConversations.Where(c => c.UserId == userId));

            _context.CalendarConflicts.RemoveRange(_context.CalendarConflicts.Where(c => c.UserId == userId));
            var calToken = _context.GoogleCalendarTokens.FirstOrDefault(t => t.UserId == userId);
            if (calToken != null) _context.GoogleCalendarTokens.Remove(calToken);

            _context.UserSettings.RemoveRange(_context.UserSettings.Where(s => s.UserId == userId));

            var user = _context.Users.FirstOrDefault(u => u.UserId == userId);
            if (user != null)
            {
                if (!string.IsNullOrEmpty(user.ProfilePicturePath))
                {
                    var full = Path.Combine(_env.WebRootPath,
                        user.ProfilePicturePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
                    if (System.IO.File.Exists(full)) System.IO.File.Delete(full);
                }
                _context.Users.Remove(user);
            }

            _context.SaveChanges();
            return RedirectToAction("Login", "Account");
        }
    }
}
