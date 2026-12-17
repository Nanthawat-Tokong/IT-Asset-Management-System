package th.itasset.report;

import org.springframework.boot.SpringApplication;
import org.springframework.boot.autoconfigure.SpringBootApplication;
import org.springframework.boot.autoconfigure.jdbc.DataSourceAutoConfiguration;

@SpringBootApplication(exclude = DataSourceAutoConfiguration.class)
public class ReportServiceApplication {
    public static void main(String[] args) {
        ReportTimeZone.apply();
        SpringApplication.run(ReportServiceApplication.class, args);
    }
}
