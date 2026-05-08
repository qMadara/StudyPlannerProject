using System.ComponentModel.DataAnnotations;

namespace StudyPlanner.Models
{
    public class SyllabusTopic
    {
        public int SyllabusTopicId { get; set; }

        public int SyllabusId { get; set; }

        public int OrderIndex { get; set; }

        [Required]
        public string TopicTitle { get; set; } = string.Empty;

        public string TopicContent { get; set; } = string.Empty;

        public string EstimatedHours { get; set; } = string.Empty;

        public bool IsCompleted { get; set; }

        public Syllabus? Syllabus { get; set; }
    }
}
