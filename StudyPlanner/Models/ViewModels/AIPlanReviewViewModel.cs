using StudyPlanner.Models;
using System.Collections.Generic;

namespace StudyPlanner.ViewModels
{
    public class AIPlanReviewViewModel
    {
        public Syllabus? Syllabus { get; set; }

        public List<string> GeneratedPlan { get; set; } = new List<string>();
    }
}