using System;
using System.ComponentModel.DataAnnotations;

namespace StudyPlanner.Models
{
    public class Syllabus
    {
        public int SyllabusId { get; set; }

        public int UserId { get; set; }

        public int ModuleId { get; set; }

        [Required]
        public string RawText { get; set; } = string.Empty;

        public DateTime UploadDate { get; set; }

        public string StudyPeriod { get; set; } = string.Empty;

        public int WeeklyStudyHours { get; set; }

        public string PlanningStyle { get; set; } = string.Empty;
    }
}