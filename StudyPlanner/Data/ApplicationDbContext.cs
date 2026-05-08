using Microsoft.EntityFrameworkCore;
using StudyPlanner.Models;

namespace StudyPlanner.Data
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        public DbSet<User> Users { get; set; }
        public DbSet<Module> Modules { get; set; }
        public DbSet<TaskItem> Tasks { get; set; }
        public DbSet<Reminder> Reminders { get; set; }
        public DbSet<Syllabus> Syllabi { get; set; }
        public DbSet<SyllabusTopic> SyllabusTopics { get; set; }
        public DbSet<QuizQuestion> QuizQuestions { get; set; }
        public DbSet<QuizAttempt> QuizAttempts { get; set; }
        public DbSet<ModuleMaterial> ModuleMaterials { get; set; }
        public DbSet<TaskQuizQuestion> TaskQuizQuestions { get; set; }
        public DbSet<TaskQuizAttempt> TaskQuizAttempts { get; set; }
        public DbSet<TaskGuidance> TaskGuidances { get; set; }
    }
}
