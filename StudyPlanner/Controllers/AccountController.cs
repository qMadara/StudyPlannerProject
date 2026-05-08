using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using StudyPlanner.Data;
using StudyPlanner.Models;
using StudyPlanner.Models.ViewModels;
using System.Security.Claims;

namespace StudyPlanner.Controllers
{
    public class AccountController : Controller
    {
        private readonly ApplicationDbContext _context;

        public AccountController(ApplicationDbContext context)
        {
            _context = context;
        }

        public IActionResult Register() => View();

        [HttpPost]
        public IActionResult Register(RegisterViewModel model)
        {
            if (!ModelState.IsValid) return View(model);

            if (_context.Users.Any(u => u.Email == model.Email))
            {
                ModelState.AddModelError("", "An account with this email already exists.");
                return View(model);
            }

            _context.Users.Add(new User
            {
                FullName = model.FullName,
                Email = model.Email,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(model.Password),
                CreatedAt = DateTime.Now
            });
            _context.SaveChanges();

            return RedirectToAction("Login");
        }

        public IActionResult Login() => View();

        [HttpPost]
        public async Task<IActionResult> Login(LoginViewModel model)
        {
            if (!ModelState.IsValid) return View(model);

            var user = _context.Users.FirstOrDefault(u => u.Email == model.Email);
            if (user != null)
            {
                bool valid = false;

                // Try BCrypt hash verification first
                try { valid = BCrypt.Net.BCrypt.Verify(model.Password, user.PasswordHash); } catch { }

                // Fallback: plaintext match for accounts created before hashing was added
                // Auto-migrate the password to a hash on successful login
                if (!valid && user.PasswordHash == model.Password)
                {
                    user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(model.Password);
                    _context.SaveChanges();
                    valid = true;
                }

                if (valid)
                {
                    bool isFirstLogin = user.LastLoginAt == null;
                    user.LastLoginAt = DateTime.Now;
                    _context.SaveChanges();

                    TempData["IsFirstLogin"] = isFirstLogin ? "true" : "false";

                    var claims = new List<Claim>
                    {
                        new Claim(ClaimTypes.NameIdentifier, user.UserId.ToString()),
                        new Claim(ClaimTypes.Name, user.FullName),
                        new Claim(ClaimTypes.Email, user.Email)
                    };
                    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
                    await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
                    return RedirectToAction("Index", "Home");
                }
            }

            ModelState.AddModelError("", "Invalid email or password.");
            return View(model);
        }

        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction("Login");
        }
    }
}
