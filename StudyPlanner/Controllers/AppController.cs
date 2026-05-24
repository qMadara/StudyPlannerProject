using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using StudyPlanner.Data;
using System.Security.Claims;

namespace StudyPlanner.Controllers
{
    [Authorize]
    public abstract class AppController : Controller
    {
        protected int CurrentUserId =>
            int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        // Runs after every action that returns a view. Loads the current user's
        // profile picture path into ViewBag so the shared layout can render it
        // in the sidebar on every page without touching individual views.
        public override void OnActionExecuted(ActionExecutedContext context)
        {
            base.OnActionExecuted(context);

            if (context.Result is not ViewResult && context.Result is not PartialViewResult) return;

            // SettingsController already loads ProfilePicturePath — reuse it.
            if (ViewBag.ProfilePicturePath is string alreadySet)
            {
                ViewBag.SidebarProfilePicturePath = alreadySet;
                return;
            }

            try
            {
                var db = HttpContext.RequestServices.GetService(typeof(ApplicationDbContext))
                         as ApplicationDbContext;
                var user = db?.Users.Find(CurrentUserId);
                if (!string.IsNullOrEmpty(user?.ProfilePicturePath))
                    ViewBag.SidebarProfilePicturePath = user.ProfilePicturePath;
            }
            catch { /* best-effort — never interrupt a page load */ }
        }
    }
}
