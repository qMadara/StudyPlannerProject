using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using StudyPlanner.Data;
using StudyPlanner.Services;

var builder = WebApplication.CreateBuilder(args);

// Add MVC services
builder.Services.AddControllersWithViews();

// Cookie-based authentication
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Logout";
        options.ExpireTimeSpan = TimeSpan.FromDays(7);
        options.SlidingExpiration = true;
    });

// Add AI service — 25s timeout so requests don't hang indefinitely
builder.Services.AddHttpClient<IAIService, GeminiAIService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(25);
});

// Slide image conversion (LibreOffice headless)
builder.Services.AddScoped<ISlideImageService, SlideImageService>();

// Google Calendar sync
builder.Services.AddHttpClient();
builder.Services.AddScoped<StudyPlanner.Services.GoogleCalendarService>();
builder.Services.AddScoped<StudyPlanner.Services.CalendarAvailabilityService>();
builder.Services.AddHostedService<StudyPlanner.Services.CalendarConflictBackgroundService>();

// Add database connection
string? connectionString = builder.Configuration.GetConnectionString("DefaultConnection");

if (string.IsNullOrEmpty(connectionString))
{
    throw new Exception("Database connection string was not found.");
}

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseMySql(connectionString, ServerVersion.AutoDetect(connectionString))
);

var app = builder.Build();

// Handle errors when not in development
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

// API controllers (attribute-routed, e.g. ChatController)
app.MapControllers();

// Default route
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();