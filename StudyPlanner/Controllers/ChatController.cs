using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using StudyPlanner.Data;
using StudyPlanner.Models;
using StudyPlanner.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace StudyPlanner.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ChatController : AppController
    {
        private readonly IAIService _aiService;
        private readonly ApplicationDbContext _context;
        private readonly ILogger<ChatController> _logger;

        public ChatController(IAIService aiService, ApplicationDbContext context, ILogger<ChatController> logger)
        {
            _aiService = aiService;
            _context = context;
            _logger = logger;
        }

        [HttpPost]
        public async Task<IActionResult> Send([FromBody] ChatRequest request)
        {
            if (string.IsNullOrWhiteSpace(request?.Message))
                return BadRequest(new { reply = "Please type a message." });

            try
            {
                var userId = CurrentUserId;

                // Get existing conversation or create a new one
                ChatConversation? conversation = null;
                if (request.ConversationId.HasValue)
                {
                    conversation = await _context.ChatConversations
                        .FirstOrDefaultAsync(c => c.ChatConversationId == request.ConversationId.Value && c.UserId == userId);
                }

                if (conversation == null)
                {
                    conversation = new ChatConversation { UserId = userId };
                    _context.ChatConversations.Add(conversation);
                    await _context.SaveChangesAsync();
                }

                // Save the user's message
                _context.ChatMessages.Add(new ChatMessage
                {
                    ChatConversationId = conversation.ChatConversationId,
                    Role = "user",
                    Content = request.Message
                });
                await _context.SaveChangesAsync();

                // Load the last 20 messages in chronological order.
                // TakeLast is not supported by EF Core LINQ-to-SQL; use OrderByDescending+Take then reverse.
                var recentMessages = (await _context.ChatMessages
                    .Where(m => m.ChatConversationId == conversation.ChatConversationId)
                    .OrderByDescending(m => m.CreatedAt)
                    .Take(20)
                    .Select(m => new ChatHistoryMessage { Role = m.Role, Content = m.Content })
                    .ToListAsync())
                    .AsEnumerable()
                    .Reverse()
                    .ToList();

                // Call Groq with the full conversation history
                var reply = await _aiService.ChatWithHistoryAsync(recentMessages);

                // Save the AI reply
                _context.ChatMessages.Add(new ChatMessage
                {
                    ChatConversationId = conversation.ChatConversationId,
                    Role = "assistant",
                    Content = reply
                });
                conversation.UpdatedAt = DateTime.UtcNow;
                await _context.SaveChangesAsync();

                return Ok(new { reply, conversationId = conversation.ChatConversationId });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[ChatController] Unhandled error for message: {Preview}",
                    request.Message.Length > 80 ? request.Message.Substring(0, 80) : request.Message);
                return Ok(new { reply = "I'm having trouble right now. Please try again in a moment." });
            }
        }
    }

    public class ChatRequest
    {
        public string Message { get; set; } = string.Empty;
        public int? ConversationId { get; set; }
    }
}
