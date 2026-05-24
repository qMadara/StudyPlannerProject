using System;
using System.ComponentModel.DataAnnotations;

namespace StudyPlanner.Models
{
    public class TaskItem
    {
        public int TaskItemId { get; set; }

        public int UserId { get; set; }

        public int ModuleId { get; set; }

        [Required]
        public string Title { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        public DateTime DueDate { get; set; } 

        public string Priority { get; set; } = string.Empty;

        public string Status { get; set; } = string.Empty;

        public int? SyllabusTopicId { get; set; }

        public int? ModuleMaterialId { get; set; }

        public DateTime CreatedAt { get; set; }

        public string? GoogleCalendarEventId { get; set; }
        public bool NeedsRescheduling { get; set; } = false;
    }
}