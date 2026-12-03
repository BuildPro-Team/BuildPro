using BuildPro.Domain.Notifications;

namespace BuildPro.UnitTests.Notifications;

public sealed class NotificationTests
{
    [Fact]
    public void Notification_starts_unread_and_marking_twice_preserves_identity_and_creation()
    {
        var time = DateTime.UnixEpoch;
        var recipient = Guid.NewGuid();
        var row = Notification.Create(recipient, NotificationType.NewMessage, time);
        Assert.Equal(recipient, row.RecipientUserId);
        Assert.Equal(NotificationType.NewMessage, row.Type);
        Assert.Equal("You received a new message.", row.Content);
        Assert.Equal(7, row.Id.Version);
        Assert.False(row.IsRead);
        row.MarkRead();
        row.MarkRead();
        Assert.True(row.IsRead);
        Assert.Equal(time, row.CreatedAt);
        Assert.Throws<ArgumentException>(() => Notification.Create(Guid.Empty, NotificationType.NewMessage, time));
    }
}
