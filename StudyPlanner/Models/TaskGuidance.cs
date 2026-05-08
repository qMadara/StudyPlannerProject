using System.ComponentModel.DataAnnotations;

namespace StudyPlanner.Models
{
    public class TaskGuidance
    {
        [Key]
        public int TaskGuidanceId { get; set; }

        [Required]
        public int TaskItemId { get; set; }

        [Required]
        public int UserId { get; set; }

        [Required]
        public string GuidanceText { get; set; } = string.Empty;

        public DateTime GeneratedAt { get; set; }
    }
}
