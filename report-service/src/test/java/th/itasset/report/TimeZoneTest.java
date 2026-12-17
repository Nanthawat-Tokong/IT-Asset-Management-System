package th.itasset.report;

import static org.assertj.core.api.Assertions.assertThat;

import java.util.TimeZone;
import javax.sql.DataSource;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;

/** The API works in Asia/Bangkok (alerts, "today"); reports must cut days at the same boundary. */
class TimeZoneTest extends ReportDbTestBase {
    @Autowired
    DataSource dataSource;

    @Test
    void databaseSessionsOpenedByTheServiceUseBangkokTime() throws Exception {
        try (var c = dataSource.getConnection(); var s = c.createStatement()) {
            var rs = s.executeQuery("SHOW TimeZone");
            rs.next();
            assertThat(rs.getString(1)).isEqualTo("Asia/Bangkok");
            // 18:30 UTC is already the next calendar day in Bangkok.
            rs = s.executeQuery("SELECT (timestamptz '2026-03-01 18:30:00+00')::date");
            rs.next();
            assertThat(rs.getString(1)).isEqualTo("2026-03-02");
        }
    }

    @Test
    void theJvmDefaultTimeZoneIsBangkokOnceApplied() {
        TimeZone before = TimeZone.getDefault();
        try {
            TimeZone.setDefault(TimeZone.getTimeZone("UTC"));
            ReportTimeZone.apply();
            assertThat(TimeZone.getDefault().getID()).isEqualTo("Asia/Bangkok");
        } finally {
            TimeZone.setDefault(before);
        }
    }
}
