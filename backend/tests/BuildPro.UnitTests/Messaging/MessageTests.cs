using BuildPro.Domain.Messaging;

namespace BuildPro.UnitTests.Messaging;

public sealed class MessageTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \r\n\t ")]
    [InlineData("plain\0text")]
    [InlineData("plain\u0081text")]
    public void Empty_or_control_only_content_is_rejected(string? value) =>
        Assert.False(Message.TryNormalize(value, out _));

    [Fact]
    public void Plain_text_and_server_sender_metadata_are_preserved()
    {
        var creator = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var created = Conversation.Create(Guid.NewGuid(), ConversationContext.Project, null, creator, [creator, Guid.NewGuid()], now);
        var sender = created.Participants.Single(x => x.UserId == creator);
        var stored = Message.Send(sender, "  <b>literal</b>\nSecond line\t!  ", now);
        Assert.Equal("<b>literal</b>\nSecond line\t!", stored.Content);
        Assert.Equal(created.Conversation.Id, stored.ConversationId);
        Assert.Equal(creator, stored.SenderUserId);
        Assert.Equal(now, stored.SentAt);
        Assert.True(Message.TryNormalize(new string('x', 2000), out _));
        Assert.False(Message.TryNormalize(new string('x', 2001), out _));
    }

    [Fact]
    public void Conversation_requires_context_shape_creator_and_unique_members()
    {
        var creator = Guid.NewGuid();
        var project = Guid.NewGuid();
        var now = DateTime.UtcNow;
        Assert.Throws<ArgumentException>(() => Conversation.Create(project, ConversationContext.Rfq, null, creator, [creator, Guid.NewGuid()], now));
        Assert.Throws<ArgumentException>(() => Conversation.Create(project, ConversationContext.Project, null, creator, [creator, creator], now));
        Assert.Throws<ArgumentException>(() => Conversation.Create(project, ConversationContext.Project, null, creator,
            [Guid.NewGuid(), Guid.NewGuid()], now));
    }
}
