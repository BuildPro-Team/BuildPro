using BuildPro.Application.MaterialRequests;
using BuildPro.Domain.MaterialRequests;
using BuildPro.Domain.Materials;

namespace BuildPro.UnitTests.MaterialRequests;

public sealed class RequestedQuantityTests
{
    [Theory]
    [InlineData("1", "1")]
    [InlineData("0.001", "0.001")]
    [InlineData("250.500", "250.500")]
    [InlineData("10.0", "10.0")]
    [InlineData("999999999999999.999", "999999999999999.999")]
    public void Valid_spellings_round_trip_exactly(string text, string expected)
    {
        Assert.True(RequestedQuantity.TryParse(text, out var quantity));
        Assert.Equal(expected, quantity.ToString());
    }

    [Theory]
    [InlineData(null)] [InlineData("")] [InlineData("0")] [InlineData("0.000")] [InlineData("00.5")] [InlineData("01")]
    [InlineData(".5")] [InlineData("5.")] [InlineData("1.0001")] [InlineData("1e2")] [InlineData("-1")] [InlineData("+1")]
    [InlineData("1000000000000000")] [InlineData(" 1")] [InlineData("1 ")] [InlineData("1,0")] [InlineData("٣")] [InlineData("１")]
    public void Invalid_spellings_are_rejected(string? text) => Assert.False(RequestedQuantity.TryParse(text, out _));

    [Fact]
    public void Stored_values_outside_the_contract_fail_closed()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => RequestedQuantity.FromStored(0m));
        Assert.Throws<ArgumentOutOfRangeException>(() => RequestedQuantity.FromStored(1.0001m));
        Assert.Throws<ArgumentOutOfRangeException>(() => RequestedQuantity.FromStored(-1m));
        Assert.Throws<ArgumentOutOfRangeException>(() => RequestedQuantity.FromStored(1_000_000_000_000_000m));
        Assert.Equal("2.50", RequestedQuantity.FromStored(2.50m).ToString());
        Assert.Equal("999999999999999.999", RequestedQuantity.FromStored(999_999_999_999_999.999m).ToString());
    }

    // F54-01: numerically equal but over-scaled values (1.0000 == 1.000) must still be rejected.
    [Theory]
    [InlineData("1.0000")] [InlineData("2.5000")] [InlineData("0.0010")] [InlineData("999999999999999.9990")]
    public void Stored_values_with_more_than_three_fractional_digits_fail_closed_even_when_numerically_exact(string stored)
    {
        var value = decimal.Parse(stored, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(decimal.Round(value, 3), value);                 // the old equality test would have passed
        Assert.Throws<ArgumentOutOfRangeException>(() => RequestedQuantity.FromStored(value));
    }

    [Theory]
    [InlineData("1")] [InlineData("1.5")] [InlineData("1.234")] [InlineData("1.000")] [InlineData("0.001")]
    public void Stored_values_within_three_fractional_digits_keep_their_scale(string stored) =>
        Assert.Equal(stored, RequestedQuantity.FromStored(decimal.Parse(stored, System.Globalization.CultureInfo.InvariantCulture)).ToString());
}

public sealed class MaterialRequestDomainTests
{
    private static readonly Material Cement = Material.Create(Guid.NewGuid(), "Cement", "bag", null);
    private static readonly Material Steel = Material.Create(Guid.NewGuid(), "Steel", "ton", null);
    private static RequestedQuantity Q(string text) { Assert.True(RequestedQuantity.TryParse(text, out var q)); return q; }

    private static MaterialRequest Draft() => MaterialRequest.Create(Guid.NewGuid(), Guid.NewGuid(), null, TimeProvider.System);

    [Fact]
    public void New_requests_are_empty_drafts_with_utc_microsecond_timestamps()
    {
        var request = Draft();
        Assert.Equal(MaterialRequestStatus.Draft, request.Status);
        Assert.Empty(request.Items);
        Assert.Equal(DateTimeKind.Utc, request.CreatedAt.Kind);
        Assert.Equal(0, request.CreatedAt.Ticks % 10);
        Assert.Equal(7, request.Id.Version);
    }

    [Fact]
    public void Items_snapshot_the_unit_reject_duplicates_and_submit_requires_a_line()
    {
        var request = Draft();
        Assert.Throws<EmptyMaterialRequestException>(request.Submit);
        var item = request.AddItem(Cement, Q("2.5"), "  fine  ");
        Assert.Equal("bag", item.Unit);
        Assert.Equal("fine", item.Specification);
        Assert.Throws<DuplicateMaterialRequestItemException>(() => request.AddItem(Cement, Q("1"), null));
        Assert.False(request.ChangeItem(item.Id, Q("2.500"), false, null));   // numerically equal => no-op
        Assert.True(request.ChangeItem(item.Id, null, true, null));
        Assert.Null(item.Specification);
        request.Submit();
        Assert.Equal(MaterialRequestStatus.PendingApproval, request.Status);
    }

    [Fact]
    public void Only_draft_and_modification_requested_are_editable()
    {
        var request = Draft();
        request.AddItem(Cement, Q("1"), null);
        request.Submit();
        Assert.False(request.IsEditable);
        Assert.Throws<MaterialRequestStateException>(() => request.AddItem(Steel, Q("1"), null));
        Assert.Throws<MaterialRequestStateException>(() => request.ChangeRequiredDate(new DateOnly(2027, 1, 1)));
        Assert.Throws<MaterialRequestStateException>(() => request.RemoveItem(request.Items.Single().Id));
        Assert.Throws<MaterialRequestStateException>(request.Submit);
    }

    [Theory]
    [InlineData(MaterialRequestDecisionKind.Approved, MaterialRequestStatus.Approved)]
    [InlineData(MaterialRequestDecisionKind.Rejected, MaterialRequestStatus.Rejected)]
    public void Terminal_decisions_freeze_content_and_record_the_manager_and_time(
        MaterialRequestDecisionKind kind, MaterialRequestStatus expected)
    {
        var request = Draft();
        var item = request.AddItem(Cement, Q("2"), "Grade A");
        request.Submit();
        var manager = Guid.NewGuid();
        var time = new DateTimeOffset(2026, 11, 20, 14, 0, 0, TimeSpan.FromHours(2)).AddTicks(19);
        var decision = request.RecordDecision(kind, manager, "Reviewed", new DecisionClock(time));

        Assert.Equal(expected, request.Status);
        Assert.Equal(7, decision.Id.Version);
        Assert.Equal(request.Id, decision.MaterialRequestId);
        Assert.Equal(manager, decision.DecidedByUserId);
        Assert.Equal(kind, decision.Kind);
        Assert.Equal("Reviewed", decision.Comments);
        Assert.Equal(time.UtcDateTime.AddTicks(-9), decision.DecidedAt);
        Assert.Equal(DateTimeKind.Utc, decision.DecidedAt.Kind);
        Assert.False(request.IsEditable);
        Assert.Throws<MaterialRequestStateException>(() => request.ChangeRequiredDate(new DateOnly(2027, 1, 1)));
        Assert.Throws<MaterialRequestStateException>(() => request.ChangeItem(item.Id, Q("3"), false, null));
        Assert.Throws<MaterialRequestStateException>(() => request.AddItem(Steel, Q("1"), null));
        Assert.Throws<MaterialRequestStateException>(() => request.RemoveItem(item.Id));
        Assert.Throws<MaterialRequestStateException>(() => request.RecordDecision(kind, manager, null, TimeProvider.System));
        Assert.Throws<MaterialRequestStateException>(request.Submit);
        Assert.Same(item, Assert.Single(request.Items));
    }

    [Fact]
    public void A_return_allows_edits_and_resubmission_without_mutating_earlier_decisions()
    {
        var request = Draft();
        var item = request.AddItem(Cement, Q("1"), null);
        var manager = Guid.NewGuid();
        var clock = TimeProvider.System;
        Assert.Throws<MaterialRequestStateException>(() => request.RecordDecision(MaterialRequestDecisionKind.Approved, manager, null, clock));

        request.Submit();
        var returned = request.RecordDecision(MaterialRequestDecisionKind.ModificationRequested, manager, "Check quantity", clock);
        Assert.Equal(MaterialRequestStatus.ModificationRequested, request.Status);
        Assert.Throws<MaterialRequestStateException>(() => request.RecordDecision(MaterialRequestDecisionKind.Rejected, manager, null, clock));
        request.ChangeItem(item.Id, Q("2"), false, null);
        request.Submit();
        var approved = request.RecordDecision(MaterialRequestDecisionKind.Approved, manager, null, clock);

        Assert.Equal(MaterialRequestDecisionKind.ModificationRequested, returned.Kind);
        Assert.Equal("Check quantity", returned.Comments);
        Assert.NotEqual(returned.Id, approved.Id);
        Assert.Null(approved.Comments);
        Assert.Equal("2", Assert.Single(request.Items).RequestedQuantity.ToString());
        Assert.Equal(MaterialRequestStatus.Approved, request.Status);
    }

    [Fact]
    public void An_invalid_decision_does_not_transition_a_pending_request()
    {
        var request = Draft();
        request.AddItem(Cement, Q("1"), null);
        request.Submit();

        Assert.Throws<ArgumentException>(() => request.RecordDecision(MaterialRequestDecisionKind.Approved, Guid.Empty, null, TimeProvider.System));
        Assert.Throws<ArgumentOutOfRangeException>(() => request.RecordDecision((MaterialRequestDecisionKind)(-1), Guid.NewGuid(), null, TimeProvider.System));
        Assert.Equal(MaterialRequestStatus.PendingApproval, request.Status);
    }

    private sealed class DecisionClock(DateTimeOffset time) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => time;
    }

    [Fact]
    public void Removing_frees_the_material_and_missing_lines_are_reported()
    {
        var request = Draft();
        var item = request.AddItem(Cement, Q("1"), null);
        request.RemoveItem(item.Id);
        Assert.Empty(request.Items);
        request.AddItem(Cement, Q("3"), null);
        Assert.Throws<ArgumentException>(() => request.RemoveItem(Guid.NewGuid()));
    }

    [Fact]
    public void Status_codes_round_trip_and_unknown_codes_fail_closed()
    {
        foreach (var code in MaterialRequestStatusCodes.All)
            Assert.Equal(code, MaterialRequestStatusCodes.ToCode(MaterialRequestStatusCodes.FromCode(code)));
        Assert.ThrowsAny<Exception>(() => MaterialRequestStatusCodes.FromCode("CLOSED"));
    }
}

public sealed class MaterialRequestServiceTests
{
    private static readonly MaterialRequestActor Actor = new(Guid.NewGuid(), Guid.NewGuid());
    private const string Tag = "mr-v1.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";

    [Theory]
    [InlineData("2026-1-01")] [InlineData("2026-02-29")] [InlineData("2026-12-01T00:00")] [InlineData(" 2026-12-01")] [InlineData("")]
    public async Task Invalid_dates_and_task_links_never_reach_the_store(string date)
    {
        var store = new Probe(); var service = new MaterialRequestService(store, store);
        Assert.Equal("requiredDate", (await service.CreateAsync(Actor, Guid.NewGuid(), date, null, default)).Error!.Field);
        Assert.Equal("requiredDate", (await service.UpdateHeaderAsync(Actor, Guid.NewGuid(), Tag, date, default)).Error!.Field);
        Assert.Equal("taskId", (await service.CreateAsync(Actor, Guid.NewGuid(), null, "invalid-task", default)).Error!.Field);
        Assert.Equal(0, store.Calls);
    }

    [Theory]
    [InlineData("not-a-guid", "1", null, "materialId")]
    [InlineData("00000000-0000-0000-0000-000000000000", "1", null, "materialId")]
    [InlineData("{6d9f0b5e-9ad5-4b49-8b2f-6a2f1e7f1a10}", "1", null, "materialId")]
    [InlineData("6d9f0b5e-9ad5-4b49-8b2f-6a2f1e7f1a10", "0", null, "requestedQuantity")]
    [InlineData("6d9f0b5e-9ad5-4b49-8b2f-6a2f1e7f1a10", "1", "a\0b", "specification")]
    public async Task Invalid_items_never_reach_the_store(string material, string quantity, string? specification, string field)
    {
        var store = new Probe(); var service = new MaterialRequestService(store, store);
        var result = await service.AddItemAsync(Actor, Guid.NewGuid(), Tag, material, quantity, specification, default);
        Assert.Equal(MaterialRequestErrorKind.Validation, result.Error!.Kind);
        Assert.Equal(field, result.Error.Field);
        Assert.Equal(0, store.Calls);
    }

    [Fact]
    public async Task Item_change_preserves_presence_semantics()
    {
        var store = new Probe(); var service = new MaterialRequestService(store, store);
        await service.ChangeItemAsync(Actor, Guid.NewGuid(), Tag, false, null, true, "  ", default);
        Assert.Equal(new MaterialRequestItemChange(null, true, null), store.LastChange);
        await service.ChangeItemAsync(Actor, Guid.NewGuid(), Tag, true, "4.20", false, null, default);
        Assert.Equal("4.20", store.LastChange!.Quantity!.Value.ToString());
        Assert.False(store.LastChange.ChangeSpecification);
        Assert.Equal("requestedQuantity", (await service.ChangeItemAsync(Actor, Guid.NewGuid(), Tag, true, null, false, null, default)).Error!.Field);
    }

    [Theory]
    [InlineData(0, 25, null, "page")] [InlineData(1, 0, null, "pageSize")] [InlineData(1, 101, null, "pageSize")]
    [InlineData(int.MaxValue, 100, null, "page")] [InlineData(1, 25, "draft", "status")] [InlineData(1, 25, "OPEN", "status")]
    public async Task Invalid_list_queries_never_reach_the_database(int page, int size, string? status, string field)
    {
        var store = new Probe(); var service = new MaterialRequestService(store, store);
        var result = await service.ListAsync(Actor, Guid.NewGuid(), new(page, size, status), default);
        Assert.Equal(MaterialRequestErrorKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal(field, result.Error.Field);
        Assert.Equal(0, store.Calls);
    }

    private sealed class Probe : IMaterialRequestStore, IMaterialRequestQueries
    {
        public Task<MaterialRequestOutcome<VersionedMaterialRequest>> DecideAsync(MaterialRequestActor actor, Guid requestId,
            string expectedRevision, MaterialRequestDecisionKind kind, string? comments, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<MaterialRequestOutcome<MaterialRequestPage<MaterialRequestDecision>>> HistoryAsync(
            MaterialRequestActor actor, Guid requestId, int page, int pageSize, CancellationToken ct) =>
            throw new NotSupportedException();

        public int Calls { get; private set; }
        public MaterialRequestItemChange? LastChange { get; private set; }
        private Task<MaterialRequestOutcome<T>> Hit<T>() { Calls++; return Task.FromResult(MaterialRequestOutcome<T>.Fail(MaterialRequestErrorKind.NotFound)); }
        public Task<MaterialRequestError?> AuthorizeWriteAsync(MaterialRequestActor a, MaterialRequestWriteTarget t, CancellationToken ct) { Calls++; return Task.FromResult<MaterialRequestError?>(null); }
        public Task<MaterialRequestOutcome<VersionedMaterialRequest>> CreateAsync(MaterialRequestActor a, Guid p, MaterialRequestHeader h, CancellationToken ct) => Hit<VersionedMaterialRequest>();
        public Task<MaterialRequestOutcome<VersionedMaterialRequest>> UpdateHeaderAsync(MaterialRequestActor a, Guid r, string e, MaterialRequestHeader h, CancellationToken ct) => Hit<VersionedMaterialRequest>();
        public Task<MaterialRequestOutcome<VersionedMaterialRequest>> AddItemAsync(MaterialRequestActor a, Guid r, string e, NewMaterialRequestItem i, CancellationToken ct) => Hit<VersionedMaterialRequest>();
        public Task<MaterialRequestOutcome<VersionedMaterialRequest>> ChangeItemAsync(MaterialRequestActor a, Guid i, string e, MaterialRequestItemChange c, CancellationToken ct) { LastChange = c; return Hit<VersionedMaterialRequest>(); }
        public Task<MaterialRequestOutcome<VersionedMaterialRequest>> RemoveItemAsync(MaterialRequestActor a, Guid i, string e, CancellationToken ct) => Hit<VersionedMaterialRequest>();
        public Task<MaterialRequestOutcome<VersionedMaterialRequest>> SubmitAsync(MaterialRequestActor a, Guid r, string e, CancellationToken ct) => Hit<VersionedMaterialRequest>();
        public Task<MaterialRequestOutcome<MaterialRequestPage<MaterialRequestSummaryView>>> ListAsync(MaterialRequestActor a, Guid p, MaterialRequestQuery q, CancellationToken ct) => Hit<MaterialRequestPage<MaterialRequestSummaryView>>();
        public Task<MaterialRequestOutcome<VersionedMaterialRequest>> DetailAsync(MaterialRequestActor a, Guid r, CancellationToken ct) => Hit<VersionedMaterialRequest>();
    }
}

public sealed class MaterialRequestRevisionTests
{
    private static MaterialRequestView View(params MaterialRequestItemView[] items) =>
        new(Guid.Parse("01900000-0000-7000-8000-000000000001"), Guid.Empty, Guid.Empty, "Engineer", "DRAFT", null,
            new DateTime(2026, 11, 19, 0, 0, 0, DateTimeKind.Utc), items);

    private static MaterialRequestItemView Item(string id, string quantity) =>
        new(Guid.Parse(id), Guid.Empty, "Cement", quantity, "bag", null);

    [Fact]
    public void Revision_is_strong_well_formed_order_independent_and_sensitive_to_every_line()
    {
        var a = Item("01900000-0000-7000-8000-00000000000a", "1");
        var b = Item("01900000-0000-7000-8000-00000000000b", "2");
        var tag = MaterialRequestRevision.For(View(a, b), 5, [new(a, 1), new(b, 2)]);
        Assert.True(MaterialRequestRevision.IsWellFormed(tag));
        Assert.StartsWith("mr-v1.", tag, StringComparison.Ordinal);
        Assert.Equal(tag, MaterialRequestRevision.For(View(a, b), 5, [new(b, 2), new(a, 1)]));
        Assert.NotEqual(tag, MaterialRequestRevision.For(View(a, b), 5, [new(a, 1), new(b, 3)]));      // item row version
        Assert.NotEqual(tag, MaterialRequestRevision.For(View(a), 5, [new(a, 1)]));                     // line removed
        Assert.NotEqual(tag, MaterialRequestRevision.For(View(a, b), 6, [new(a, 1), new(b, 2)]));      // header row version
        Assert.NotEqual(tag, MaterialRequestRevision.For(View(a, b with { RequestedQuantity = "2.0" }), 5, [new(a, 1), new(b with { RequestedQuantity = "2.0" }, 2)]));
        Assert.True(MaterialRequestRevision.Matches(tag, tag));
        Assert.False(MaterialRequestRevision.IsWellFormed("p-v1.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"));
        Assert.False(MaterialRequestRevision.IsWellFormed(null));
    }
}
