package th.itasset.report;

import java.util.TimeZone;

/** Reports use the same business time zone as the API, whatever the container's own zone is. */
public final class ReportTimeZone {
    public static final String ID = "Asia/Bangkok";

    private ReportTimeZone() {}

    /** Sets the JVM default (JasperReports formats dates with it). Database sessions get it from DataSourceConfig. */
    public static void apply() {
        TimeZone.setDefault(TimeZone.getTimeZone(ID));
    }
}
