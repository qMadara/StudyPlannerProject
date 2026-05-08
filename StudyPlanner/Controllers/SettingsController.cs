using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using StudyPlanner.Data;
using System.Security.Claims;

namespace StudyPlanner.Controllers
{
    public class SettingsController : AppController
    {
        private readonly ApplicationDbContext _context;

        public SettingsController(ApplicationDbContext context)
        {
            _context = context;
        }

        public IActionResult Index()
        {
            var user = _context.Users.FirstOrDefault(u => u.UserId == CurrentUserId);
            ViewBag.UserFullName = user?.FullName ?? "";
            ViewBag.UserEmail = user?.Email ?? "";
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> UpdateProfile(string fullName, string email)
        {
            if (string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(email))
            {
                TempData["ProfileError"] = "Name and email are required.";
                return RedirectToAction("Index");
            }

            var user = _context.Users.FirstOrDefault(u => u.UserId == CurrentUserId);
            if (user == null) return NotFound();

            user.FullName = fullName.Trim();
            user.Email = email.Trim();
            _context.SaveChanges();

            // Re-issue the auth cookie so the sidebar name updates immediately
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.UserId.ToString()),
                new Claim(ClaimTypes.Name, user.FullName),
                new Claim(ClaimTypes.Email, user.Email)
            };
            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));

            TempData["ProfileMessage"] = "Profile updated successfully.";
            return RedirectToAction("Index");
        }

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
                return RedirectToAction("Index");
            }

            if (newPassword != confirmPassword)
            {
                TempData["PasswordError"] = "New passwords do not match.";
                return RedirectToAction("Index");
            }

            if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
            {
                TempData["PasswordError"] = "New password must be at least 6 characters.";
                return RedirectToAction("Index");
            }

            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
            _context.SaveChanges();

            TempData["PasswordMessage"] = "Password changed successfully.";
            return RedirectToAction("Index");
        }

        [HttpPost]
        public IActionResult SavePreferences()
        {
            TempData["PreferencesMessage"] = "Preferences saved successfully.";
            return RedirectToAction("Index");
        }

        [HttpPost]
        public IActionResult DeleteAccount()
        {
            var userId = CurrentUserId;

            var taskIds = _context.Tasks
                .Where(t => t.UserId == userId)
                .Select(t => t.TaskItemId)
                .ToList();

            _context.Reminders.RemoveRange(
                _context.Reminders.Where(r => taskIds.Contains(r.TaskId)));

            var syllabusIds = _context.Syllabi
                .Where(s => s.UserId == userId)
                .Select(s => s.SyllabusId)
                .ToList();

            var topicIds = _context.SyllabusTopics
                .Where(t => syllabusIds.Contains(t.SyllabusId))
                .Select(t => t.SyllabusTopicId)
                .ToList();

            _context.QuizAttempts.RemoveRange(
                _context.QuizAttempts.Where(a => topicIds.Contains(a.SyllabusTopicId)));
            _context.QuizQuestions.RemoveRange(
                _context.QuizQuestions.Where(q => topicIds.Contains(q.SyllabusTopicId)));
            _context.SyllabusTopics.RemoveRange(
                _context.SyllabusTopics.Where(t => syllabusIds.Contains(t.SyllabusId)));
            _context.Syllabi.RemoveRange(
                _context.Syllabi.Where(s => s.UserId == userId));

            _context.Tasks.RemoveRange(
                _context.Tasks.Where(t => t.UserId == userId));

            var moduleIds = _context.Modules
                .Where(m => m.UserId == userId)
                .Select(m => m.ModuleId)
                .ToList();

            _context.ModuleMaterials.RemoveRange(
                _context.ModuleMaterials.Where(m => moduleIds.Contains(m.ModuleId)));
            _context.Modules.RemoveRange(
                _context.Modules.Where(m => m.UserId == userId));

            var user = _context.Users.FirstOrDefault(u => u.UserId == userId);
            if (user != null) _context.Users.Remove(user);

            _context.SaveChanges();

            return RedirectToAction("Login", "Account");
        }
    }
}
