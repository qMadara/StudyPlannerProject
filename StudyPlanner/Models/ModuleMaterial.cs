using System;
using System.ComponentModel.DataAnnotations;

namespace StudyPlanner.Models
{
    public class ModuleMaterial
    {
        [Key]
        public int MaterialId { get; set; }

        [Required]
        public int ModuleId { get; set; }

        public int UserId { get; set; }

        [Required]
        [StringLength(100)]
        public string Title { get; set; } = string.Empty;

        public string? FileName { get; set; }

        [Required]
        public string MaterialType { get; set; } = "Other"; // Syllabus, Slide, Handout, Note, etc.

        public string RawText { get; set; } = string.Empty;

        // Path to the saved original file (e.g. "/uploads/materials/abc123.pptx")
        // Null for materials uploaded before this feature was added.
        public string? FilePath { get; set; }

        public DateTime UploadDate { get; set; } = DateTime.Now;
    }
}
