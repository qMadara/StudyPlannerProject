using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StudyPlanner.Data;

namespace StudyPlanner.Services
{
    public class CalendarConflictBackgroundService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<CalendarConflictBackgroundService> _logger;
        private readonly TimeSpan _checkInterval;

        public CalendarConflictBackgroundService(
            IServiceScopeFactory scopeFactory,
            ILogger<CalendarConflictBackgroundService> logger,
            IConfiguration configuration)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
            var minutes = configuration.GetValue<int>("CalendarConflictChecker:IntervalMinutes", 5);
            _checkInterval = TimeSpan.FromMinutes(minutes);
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // Let the app fully start up before the first check
            await Task.Delay(TimeSpan.FromMinutes(2), stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                await RunConflictCheckForAllUsersAsync(stoppingToken);
                await Task.Delay(_checkInterval, stoppingToken);
            }
        }

        private async Task RunConflictCheckForAllUsersAsync(CancellationToken stoppingToken)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var context             = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var availabilityService = scope.ServiceProvider.GetRequiredService<CalendarAvailabilityService>();

                // Only check users who have Google Calendar connected AND have auto-conflict-check enabled
                var eligibleUserIds = await context.GoogleCalendarTokens
                    .Where(t => t.AutoConflictCheckEnabled)
                    .Select(t => t.UserId)
                    .ToListAsync(stoppingToken);

                if (eligibleUserIds.Count == 0)
                {
                    _logger.LogDebug("[ConflictBg] No users have automatic conflict checking enabled.");
                    return;
                }

                _logger.LogInformation("[ConflictBg] Running conflict check for {Count} user(s).", eligibleUserIds.Count);

                foreach (var userId in eligibleUserIds)
                {
                    if (stoppingToken.IsCancellationRequested) break;
                    try
                    {
                        var count = await availabilityService.DetectScheduleConflictsAsync(userId);
                        if (count > 0)
                            _logger.LogInformation("[ConflictBg] Found {Count} new conflict(s) for user {UserId}.", count, userId);
                    }
                    catch (Exception ex)
                    {
                        // Log and continue — one user's failure must not stop the whole loop
                        _logger.LogError(ex, "[ConflictBg] Error checking conflicts for user {UserId}.", userId);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[ConflictBg] Unhandled error in conflict check loop.");
            }
        }
    }
}
