using BuildPro.Application.Rfqs;
using BuildPro.Domain.Rfqs;

namespace BuildPro.UnitTests.Rfqs;

public sealed class RfqTests
{
    private static readonly DateTime Now = new(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Issue_activates_invitations_and_freezes_terms_then_cancel_revokes()
    {
        var rfq = Rfq.Create(Guid.NewGuid(), Guid.NewGuid(), new("Cement", "ILS", Now.AddDays(1)), Now);
        var item = new RfqItem(rfq.Id, Guid.NewGuid(), 2.5m, "bag", null, null);
        var invite = new RfqInvitation(rfq.Id, Guid.NewGuid(), Now);

        Assert.Throws<InvalidOperationException>(() => rfq.Issue(Now, [item], []));
        Assert.Equal(RfqInvitationStatus.Pending, invite.Status);
        rfq.Issue(Now.AddHours(1), [item], [invite]);
        Assert.Equal(RfqStatus.Issued, rfq.Status);
        Assert.Equal(Now.AddHours(1), invite.InvitedAt);
        Assert.Equal(RfqInvitationStatus.Invited, invite.Status);
        Assert.Throws<InvalidOperationException>(() => rfq.UpdateDraft(new("Cement", "USD", Now.AddDays(2)), Now));
        Assert.Equal("ILS", rfq.CurrencyCode);

        rfq.Cancel([invite]);
        Assert.Equal(RfqStatus.Cancelled, rfq.Status);
        Assert.Equal(RfqInvitationStatus.Revoked, invite.Status);
        Assert.Throws<InvalidOperationException>(() => rfq.Issue(Now, [item], [invite]));
        Assert.Throws<InvalidOperationException>(() => rfq.Cancel([invite]));
    }

    [Theory]
    [InlineData("0.000")]
    [InlineData("1.0000")]
    [InlineData("01")]
    [InlineData("1e1")]
    public void Draft_rejects_invalid_source_quantity(string value)
    {
        var error = Assert.Throws<RfqError>(() => RfqDraftValidation.Parse("Cement", "JOD", "2026-12-01T13:00:00Z",
            [new(Guid.NewGuid(), value)], []));
        Assert.Equal("sources", error.Field);
    }

    [Fact]
    public void Deadline_requires_explicit_offset_and_currency_requires_a_current_code()
    {
        Assert.Equal("submissionDeadline", Assert.Throws<RfqError>(() =>
            RfqDraftValidation.Parse("Cement", "ILS", "2026-12-01T13:00:00", [], [])).Field);
        Assert.Equal("currencyCode", Assert.Throws<RfqError>(() =>
            RfqDraftValidation.Parse("Cement", "ZZZ", "2026-12-01T13:00:00Z", [], [])).Field);
        var result = RfqDraftValidation.Parse("Cement", "ILS", "2026-12-01T13:00:00.1234567+02:00", [], []);
        Assert.Equal(new DateTime(2026, 12, 1, 11, 0, 0, DateTimeKind.Utc).AddMicroseconds(123456), result.Terms.SubmissionDeadline);
    }
}
