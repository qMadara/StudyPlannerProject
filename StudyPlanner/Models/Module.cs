using System.ComponentModel.DataAnnotations;

namespace StudyPlanner.Models
{
    public class Module
    {
        public int ModuleId { get; set; }

        public int UserId { get; set; }

        [Required]
        public string ModuleName { get; set; } = string.Empty;

        public string ModuleCode { get; set; } = string.Empty;
    }
}