package th.itasset.report;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

import java.sql.DriverManager;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;

/** Runs the real init script (docker/postgres/init) against the test database and checks the role cannot write. */
class ReadOnlyRoleTest extends ReportDbTestBase {
    @BeforeEach
    void data() throws Exception {
        baseData();
        asset("aaaaaaaa-0000-0000-0000-000000000001", "IT-000001", CAT, "SPARE", "2025-10-01", 30001);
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

    @Test
    void theReportRoleCannotReadSecrets() throws Exception {
        try (var c = asReportRole(); var s = c.createStatement()) {
            for (String sql : new String[] {
                "SELECT password_hash FROM users",
                "SELECT * FROM users",
                "SELECT license_key FROM assets",
                "SELECT * FROM assets",
                "SELECT count(*) FROM audit_logs",
                "SELECT count(*) FROM refresh_tokens",
                "SELECT count(*) FROM notifications",
                "SELECT count(*) FROM system_settings",
            }) {
                assertThatThrownBy(() -> s.executeQuery(sql)).as(sql).hasMessageContaining("permission denied");
            }
        }
    }

    @Test
    void theReportRoleStillReadsWhatTheReportsNeed() throws Exception {
        try (var c = asReportRole(); var s = c.createStatement()) {
            assertThat(s.executeQuery("SELECT id, full_name FROM users").next() || true).isTrue();
            assertThat(s.executeQuery("SELECT asset_code, brand, qr_raw, purchase_price FROM assets").next()).isTrue();
        }
    }
}
