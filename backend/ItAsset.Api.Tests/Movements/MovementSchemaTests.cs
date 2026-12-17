using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.Movements;

[Collection(ApiCollection.Name)]
public class MovementSchemaTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private Task<List<string>> ColumnsOfAsync(string table) => factory.QueryAsync(db =>
        db.Database.SqlQuery<string>(
                $"SELECT column_name AS \"Value\" FROM information_schema.columns WHERE table_schema = 'public' AND table_name = {table}")
            .ToList());

    [Theory]
    [InlineData("asset_movements", "asset_id", "type", "from_holder_id", "to_holder_id", "from_location_id", "to_location_id", "from_department_id", "to_department_id", "loan_request_id", "performed_by", "performed_at", "note")]
    [InlineData("loan_requests", "requester_id", "category_id", "asset_id", "purpose", "start_date", "due_date", "status", "decided_by", "decided_at", "decision_note", "returned_at")]
    [InlineData("maintenance_records", "asset_id", "kind", "symptom", "status", "reported_by", "assigned_to", "vendor_ticket_no", "cost", "resolution", "reported_at", "resolved_at")]
    public async Task New_tables_exist_with_the_specified_columns(string table, params string[] columns)
    {
        (await ColumnsOfAsync(table)).Should().Contain(columns);
    }

    [Fact]
    public async Task Existing_asset_columns_are_untouched()
    {
        (await ColumnsOfAsync("assets")).Should().Contain(
            ["asset_code", "status", "status_before_repair", "holder_user_id", "location_id", "department_id", "license_key", "license_key_encrypted", "next_maintenance_date", "qr_raw"]);
    }
}
