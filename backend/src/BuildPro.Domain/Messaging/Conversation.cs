namespace BuildPro.Domain.Messaging;

public static class ConversationContext
{
    public const string Project = "PROJECT";
    public const string Rfq = "RFQ";
    public const string PurchaseOrder = "PO";
    public const string Delivery = "DELIVERY";

    public static bool Supported(string? value) => value is Project or Rfq or PurchaseOrder or Delivery;
}

public sealed class Conversation
{
    public const int MaxParticipants = 8;

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public string ContextType { get; private set; } = null!;
    public Guid? ContextId { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private Conversation() { }

    public static (Conversation Conversation, ConversationParticipant[] Participants) Create(Guid projectId, string contextType,
        Guid? contextId, Guid creatorId, IReadOnlyCollection<Guid> users, DateTime now)
    {
        if (projectId == Guid.Empty || creatorId == Guid.Empty || !ConversationContext.Supported(contextType) ||
            (contextType == ConversationContext.Project ? contextId is not null : contextId is null || contextId == Guid.Empty) ||
            users.Count is < 2 or > MaxParticipants || !users.Contains(creatorId) || users.Contains(Guid.Empty) ||
            users.Distinct().Count() != users.Count || now.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Invalid conversation or participant list.");

        var thread = new Conversation
        {
            Id = Guid.CreateVersion7(), ProjectId = projectId, CreatedByUserId = creatorId,
            ContextType = contextType, ContextId = contextId, CreatedAt = now
        };
        return (thread, users.Select(id => new ConversationParticipant(thread.Id, id, now)).ToArray());
    }
}

public sealed class ConversationParticipant
{
    public Guid ConversationId { get; private set; }
    public Guid UserId { get; private set; }
    public DateTime JoinedAt { get; private set; }

    private ConversationParticipant() { }

    internal ConversationParticipant(Guid conversationId, Guid userId, DateTime joinedAt)
    {
        ConversationId = conversationId;
        UserId = userId;
        JoinedAt = joinedAt;
    }
}

public sealed class Message
{
    public const int MaxContentLength = 2000;

    public Guid Id { get; private set; }
    public Guid ConversationId { get; private set; }
    public Guid SenderUserId { get; private set; }
    public string Content { get; private set; } = null!;
    public DateTime SentAt { get; private set; }
    public Guid? ClientMessageId { get; private set; }

    private Message() { }

    public static bool TryNormalize(string? value, out string content)
    {
        content = string.Empty;
        if (value is null || value.Length > MaxContentLength ||
            value.Any(ch => char.IsControl(ch) && ch is not ('\r' or '\n' or '\t'))) return false;
        content = value.Trim();
        return content.Length != 0;
    }

    public static Message Send(ConversationParticipant sender, string content, DateTime now, Guid? clientMessageId = null)
    {
        if (!TryNormalize(content, out var normalized) || now.Kind != DateTimeKind.Utc || now < sender.JoinedAt || clientMessageId == Guid.Empty)
            throw new ArgumentException("Invalid message content or timestamp.");
        return new Message
        {
            Id = Guid.CreateVersion7(), ConversationId = sender.ConversationId,
            SenderUserId = sender.UserId, Content = normalized, SentAt = now, ClientMessageId = clientMessageId
        };
    }
}
