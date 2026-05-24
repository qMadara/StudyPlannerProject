using System;

namespace StudyPlanner.Models
{
    public class ChatMessage
    {
        public int ChatMessageId { get; set; }
        public int ChatConversationId { get; set; }
        public string Role { get; set; } = string.Empty;  // "user" or "assistant"
        public string Content { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
