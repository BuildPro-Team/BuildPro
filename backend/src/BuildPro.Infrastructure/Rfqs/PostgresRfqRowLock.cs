using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BuildPro.Infrastructure.Rfqs;

internal static class PostgresRfqRowLock
{
    // Call only after a scoped lookup. Keep this row lock until the transaction commits.
    public static Task<List<Guid>> AcquireAsync(BuildProDbContext db, Guid rfqId, CancellationToken ct) =>
        db.Database.SqlQuery<Guid>($"""
            SELECT rfq_id AS "Value" FROM public.rfqs WHERE rfq_id = {rfqId} FOR UPDATE
            """).ToListAsync(ct);
}
