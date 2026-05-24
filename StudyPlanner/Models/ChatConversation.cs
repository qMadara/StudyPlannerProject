using System;
using System.Collections.Generic;

namespace StudyPlanner.Models
{
    public class ChatConversation
    {
        public int ChatConversationId { get; set; }
        public int UserId { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        public List<ChatMessage> Messages { get; set; } = new();
    }
}
