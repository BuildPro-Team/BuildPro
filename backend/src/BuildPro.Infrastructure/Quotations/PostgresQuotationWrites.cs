using BuildPro.Application.Notifications;
using BuildPro.Domain.Notifications;
using BuildPro.Infrastructure.Notifications;
using System.Data;
using BuildPro.Application.Quotations;
using BuildPro.Application.Rfqs;
using BuildPro.Domain.Quotations;
using BuildPro.Domain.Rfqs;
using BuildPro.Infrastructure.Persistence;
using BuildPro.Infrastructure.Rfqs;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BuildPro.Infrastructure.Quotations;

public sealed partial class PostgresQuotationStore
{
    public async Task<VersionedQuotation> CreateAsync(RfqActor actor, Guid rfqId, QuotationDraftInput draft, CancellationToken ct)
    {
        try
        {
            return await InTransactionAsync(IsolationLevel.ReadCommitted, async db =>
            {
                var supplierId = await ResolveSupplierAsync(db, actor, ct);
                var rfq = await LockInvitationAsync(db, actor, supplierId, rfqId, ct);
                var now = UtcNow();
                RequireTime(rfq, now);
                if (await db.Quotations.AnyAsync(q => q.RfqId == rfq.Id && q.SupplierId == supplierId, ct))
                    throw QuotationError.Conflict("QUOTATION_ALREADY_EXISTS");

                var quotation = Quotation.Create(rfq.Id, supplierId, now);
                db.Quotations.Add(quotation);
                await ReplaceTermsAsync(db, rfq, quotation, draft, ct);
                return await SaveAsync(db, rfq, quotation, now, ct);
            }, ct);
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ux_quotations_rfq_supplier" })
        {
            throw QuotationError.Conflict("QUOTATION_ALREADY_EXISTS");
        }
    }

    public Task<VersionedQuotation> ReplaceAsync(RfqActor actor, Guid quotationId, string? ifMatch, QuotationDraftInput draft, CancellationToken ct) =>
        ChangeAsync(actor, quotationId, ifMatch, (db, rfq, quotation, _) => ReplaceTermsAsync(db, rfq, quotation, draft, ct), ct);

    public Task<VersionedQuotation> SubmitAsync(RfqActor actor, Guid quotationId, string? ifMatch, CancellationToken ct) =>
        ChangeAsync(actor, quotationId, ifMatch, async (db, rfq, quotation, now) =>
        {
            var existing = await db.QuotationItems.AsNoTracking().Where(i => i.QuotationId == quotation.Id).ToArrayAsync(ct);
            if (existing.Length == 0) throw QuotationError.Conflict("QUOTATION_EMPTY");
            var requested = await RequestedAsync(db, rfq.Id, ct);
            if (existing.Any(i => !requested.TryGetValue(i.RfqItemId, out var max) || i.OfferedQuantity > max))
                throw QuotationError.Invalid("items");
            quotation.Submit(existing.Length, now);
            await NotificationWriter.StageAsync(db,
                NotificationWriter.Buyers(db, rfq.ProjectId, managers: false, procurement: true, engineers: false),
                actor.UserId, NotificationType.QuotationSubmitted, quotation.Id.ToString("D"),
                new(NotificationResource.Quotation, quotation.Id), now, ct);
        }, ct);

    private Task<VersionedQuotation> ChangeAsync(RfqActor actor, Guid quotationId, string? ifMatch,
        Func<BuildProDbContext, Rfq, Quotation, DateTime, Task> change, CancellationToken ct) =>
        InTransactionAsync(IsolationLevel.ReadCommitted, async db =>
        {
            var supplierId = await ResolveSupplierAsync(db, actor, ct);
            var rfqId = await ResolveOwnRfqIdAsync(db, supplierId, quotationId, ct);
            var rfq = await LockInvitationAsync(db, actor, supplierId, rfqId, ct);
            var quote = await db.Quotations.SingleOrDefaultAsync(q => q.Id == quotationId && q.RfqId == rfq.Id && q.SupplierId == supplierId, ct)
                ?? throw QuotationError.Missing();

            var now = UtcNow();
            // Scope and the clock are authoritative even for a previously valid client revision.
            RequireTime(rfq, now);
            var view = await SupplierViewAsync(db, rfq, quote, db.Entry(quote).Property<uint>("xmin").CurrentValue, now, ct);
            QuotationRevision.Require(ifMatch, view.Revision);
            if (quote.Status != QuotationStatus.Draft) throw QuotationError.Conflict("QUOTATION_IMMUTABLE");
            await change(db, rfq, quote, now);
            return await SaveAsync(db, rfq, quote, now, ct);
        }, ct);

    private static async Task<Rfq> LockInvitationAsync(BuildProDbContext db, RfqActor actor, Guid supplierId, Guid rfqId, CancellationToken ct)
    {
        await InvitedAsync(db, supplierId, rfqId, ct);
        await PostgresRfqRowLock.AcquireAsync(db, rfqId, ct);

        // RFQ issue also takes Supplier organization and profile locks after the RFQ lock.
        // Identity/profile mutations take their own locks and do not acquire an RFQ lock.
        await db.Database.SqlQuery<Guid>($"""
            SELECT organization_id AS "Value" FROM public.organizations WHERE organization_id = {actor.OrganizationId} FOR SHARE
            """).ToListAsync(ct);
        await db.Database.SqlQuery<Guid>($"""
            SELECT user_id AS "Value" FROM public.users WHERE user_id = {actor.UserId} AND organization_id = {actor.OrganizationId} FOR SHARE
            """).ToListAsync(ct);
        await db.Database.SqlQuery<Guid>($"""
            SELECT supplier_id AS "Value" FROM public.suppliers WHERE supplier_id = {supplierId} FOR SHARE
            """).ToListAsync(ct);

        if (await ResolveSupplierAsync(db, actor, ct) != supplierId) throw QuotationError.Missing();
        return await InvitedAsync(db, supplierId, rfqId, ct);
    }

    private static async Task ReplaceTermsAsync(BuildProDbContext db, Rfq rfq, Quotation quote, QuotationDraftInput draft, CancellationToken ct)
    {
        var terms = QuotationDraft.Parse(draft, rfq.CurrencyCode, await RequestedAsync(db, rfq.Id, ct));
        var existing = await db.QuotationItems.Where(i => i.QuotationId == quote.Id).ToDictionaryAsync(i => i.RfqItemId, ct);

        quote.SetPaymentTerms(terms.PaymentTerms);
        if (db.Entry(quote).State != EntityState.Added)
            db.Entry(quote).Property(q => q.PaymentTerms).IsModified = true;

        db.QuotationItems.RemoveRange(existing.Where(i => !terms.Lines.ContainsKey(i.Key)).Select(i => i.Value));
        foreach (var (rfqItemId, lineTerms) in terms.Lines)
        {
            var current = existing.GetValueOrDefault(rfqItemId);
            var item = quote.SetItem(rfqItemId, lineTerms, current);
            if (current is null) db.QuotationItems.Add(item);
        }
    }

    private static Task<Dictionary<Guid, decimal>> RequestedAsync(BuildProDbContext db, Guid rfqId, CancellationToken ct) =>
        db.RfqItems.AsNoTracking().Where(i => i.RfqId == rfqId).ToDictionaryAsync(i => i.Id, i => i.RequestedQuantity, ct);

    private static async Task<VersionedQuotation> SaveAsync(BuildProDbContext db, Rfq rfq, Quotation quote, DateTime now, CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
        return await SupplierViewAsync(db, rfq, quote, db.Entry(quote).Property<uint>("xmin").CurrentValue, now, ct);
    }

    private static void RequireTime(Rfq rfq, DateTime now)
    {
        if (now >= rfq.SubmissionDeadline) throw QuotationError.Conflict("QUOTATION_DEADLINE_PASSED");
    }
}
