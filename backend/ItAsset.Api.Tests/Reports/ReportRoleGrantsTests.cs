namespace ItAsset.Api.Tests.Reports;

/// <summary>
/// The report_ro grants live in three places: the migration (what databases get), docker/postgres/report-ro-grants.sql
/// (for a role created by hand) and report-service's test schema.sql (what its JUnit tests run as). They must not drift.
/// </summary>
public class ReportRoleGrantsTests
{
    private const string Begin = "-- BEGIN report_ro grants";
    private const string End = "-- END report_ro grants";

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "global.json")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root (global.json) not found");
    }

    private static string GrantsIn(string relativePath)
    {
        var text = File.ReadAllText(Path.Combine(RepoRoot(), relativePath));
        var from = text.IndexOf(Begin, StringComparison.Ordinal);
        var to = text.IndexOf(End, StringComparison.Ordinal);
        (from >= 0 && to > from).Should().BeTrue($"{relativePath} must contain the {Begin} / {End} section");
        var lines = text[from..to].ReplaceLineEndings("\n").Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.Length > 0);
        return string.Join("\n", lines);
    }

    [Fact]
    public void Every_copy_of_the_report_ro_grants_is_the_same()
    {
        var migration = GrantsIn("backend/ItAsset.Api/Infrastructure/Persistence/Migrations/20261120012802_ReportRoleLeastPrivilege.cs");

        GrantsIn("docker/postgres/report-ro-grants.sql").Should().Be(migration);
        GrantsIn("report-service/src/test/resources/schema.sql").Should().Be(migration);
    }
}
