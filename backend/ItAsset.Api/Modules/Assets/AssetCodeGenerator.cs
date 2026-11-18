using ItAsset.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Assets;

public sealed class AssetCodeGenerator(AppDbContext db)
{
    public const string SequenceName = "asset_code_seq";

    public async Task<string> NextAsync(CancellationToken ct)
    {
        var next = await db.Database
            .SqlQuery<long>($"""SELECT nextval('asset_code_seq') AS "Value" """)
            .SingleAsync(ct);
        return $"IT-{next:D6}";
    }
}
