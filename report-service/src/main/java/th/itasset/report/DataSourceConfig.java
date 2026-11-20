package th.itasset.report;

import javax.sql.DataSource;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.boot.autoconfigure.condition.ConditionalOnExpression;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.jdbc.datasource.DriverManagerDataSource;

/** Read-only access: the database role has SELECT only, and every connection is also marked read-only. */
@Configuration
public class DataSourceConfig {
    @Bean
    @ConditionalOnExpression("'${report.db.url:}' != ''")
    public DataSource reportDataSource(
            @Value("${report.db.url}") String url,
            @Value("${report.db.username}") String user,
            @Value("${report.db.password}") String password) {
        // The PostgreSQL driver opens every session in the JVM default time zone (it overrides any `options`),
        // so the default must be Bangkok before the first connection: current_date and ::date then match the API.
        ReportTimeZone.apply();
        DriverManagerDataSource ds = new DriverManagerDataSource(url, user, password);
        java.util.Properties props = new java.util.Properties();
        props.setProperty("options", "-c default_transaction_read_only=on");
        ds.setConnectionProperties(props);
        return ds;
    }
}
