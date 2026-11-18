package th.itasset.report;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

import java.nio.file.Files;
import java.nio.file.Path;
import java.sql.DriverManager;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;

/** Runs the real init script (docker/postgres/init) against the test database and checks the role cannot write. */
class ReadOnlyRoleTest extends ReportDbTestBase {
    @BeforeEach
    void role() throws Exception {
        baseData();
        asset("aaaaaaaa-0000-0000-0000-000000000001", "IT-000001", CAT, "SPARE", "2025-10-01", 30001);
        String script = Files.readString(Path.of("../docker/postgres/init/01-report-role.sql"))
                .replace("DATABASE itasset", "DATABASE " + DB.getDatabaseName())
                .replace("ROLE itasset", "ROLE " + DB.getUsername());
        try (var c = connection(); var s = c.createStatement()) {
            s.execute("DROP OWNED BY report_ro");
            s.execute("DROP ROLE IF EXISTS report_ro");
        } catch (Exception ignored) {
            // first run: the role does not exist yet
        }
        try (var c = connection(); var s = c.createStatement()) {
            s.execute(script);
            s.execute("GRANT SELECT ON ALL TABLES IN SCHEMA public TO report_ro"); // tables created before the role in this test
        }
    }

    private java.sql.Connection asReportRole() throws Exception {
        return DriverManager.getConnection(DB.getJdbcUrl(), "report_ro", "report_ro_dev");
    }

    @Test
    void theReportRoleCanReadAssetsAndTheDepreciationView() throws Exception {
        try (var c = asReportRole(); var s = c.createStatement()) {
            var rs = s.executeQuery("SELECT count(*) FROM assets");
            rs.next();
            assertThat(rs.getInt(1)).isEqualTo(1);
            assertThat(s.executeQuery("SELECT count(*) FROM v_asset_depreciation").next()).isTrue();
        }
    }

    @Test
    void theReportRoleCannotChangeAnything() throws Exception {
        try (var c = asReportRole(); var s = c.createStatement()) {
            for (String sql : new String[] {
                "UPDATE assets SET brand = 'X'",
                "DELETE FROM assets",
                "INSERT INTO departments (id,code,name,is_active,created_at,updated_at) VALUES (gen_random_uuid(),'D','d',true,now(),now())",
                "TRUNCATE assets CASCADE",
                "CREATE TABLE hacked (id int)",
                "DROP TABLE assets",
            }) {
                assertThatThrownBy(() -> s.execute(sql)).as(sql).hasMessageMatching("(?s).*(permission denied|must be owner).*");
            }
        }
    }
}
