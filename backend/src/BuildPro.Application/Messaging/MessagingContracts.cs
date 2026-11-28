using BuildPro.Application.Rfqs;

namespace BuildPro.Application.Messaging;

public sealed record ContextInput(string? ContextType, Guid ResourceId);
public sealed record NewConversationInput(string? ContextType, Guid ResourceId, Guid[]? ParticipantIds);
public sealed record ContextView(string ContextType, Guid ResourceId, string Title);
public sealed record RecipientView(Guid UserId, string FullName, string OrganizationName, Guid? SupplierOrganizationId);
public sealed record RecipientsView(ContextView Context, IReadOnlyList<RecipientView> Data, RfqPageInfo Page);
public sealed record ParticipantView(Guid UserId, string FullName);
public sealed record ConversationView(Guid ConversationId, ContextView Context, DateTime CreatedAt, IReadOnlyList<ParticipantView> Participants);
public sealed record MessageView(Guid MessageId, Guid SenderUserId, string SenderName, string Content, DateTime SentAt);
public sealed record HistoryView(ConversationView Conversation, IReadOnlyList<MessageView> Messages, Guid? BeforeMessageId);

public interface IMessagingStore
{
    Task<RfqPage<ConversationView>> ListAsync(RfqActor actor, int page, int size, CancellationToken ct);
    Task<RecipientsView> RecipientsAsync(RfqActor actor, ContextInput context, int page, int size, CancellationToken ct);
    Task<ConversationView> CreateAsync(RfqActor actor, NewConversationInput input, CancellationToken ct);
    Task<HistoryView> HistoryAsync(RfqActor actor, Guid conversationId, Guid? beforeMessageId, int size, CancellationToken ct);
    Task<MessageView> SendAsync(RfqActor actor, Guid conversationId, string? content, CancellationToken ct, Guid? clientMessageId = null);
}

public sealed class MessagingError(int status, string code, string? field = null) : Exception(code)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public string? Field { get; } = field;

    public static MessagingError Denied() => new(403, "ACCESS_DENIED");
    public static MessagingError Missing() => new(404, "RESOURCE_NOT_FOUND");
    public static MessagingError Invalid(string field) => new(422, "MESSAGING_VALIDATION_FAILED", field);
    public static MessagingError SendConflict() => new(409, "MESSAGE_ID_CONFLICT");
    public static MessagingError InvalidPage() => new(400, "MESSAGING_INVALID_PAGE");
}
