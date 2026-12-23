package th.itasset.report;

import java.io.ByteArrayOutputStream;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.sql.Connection;
import java.util.HashMap;
import java.util.Map;
import java.util.concurrent.Semaphore;
import java.util.concurrent.TimeUnit;
import javax.sql.DataSource;
import net.sf.jasperreports.engine.JRException;
import net.sf.jasperreports.engine.JasperFillManager;
import net.sf.jasperreports.engine.JasperPrint;
import net.sf.jasperreports.engine.JasperReport;
import net.sf.jasperreports.engine.JREmptyDataSource;
import net.sf.jasperreports.engine.export.JRPdfExporter;
import net.sf.jasperreports.engine.export.ooxml.JRXlsxExporter;
import net.sf.jasperreports.export.SimpleExporterInput;
import net.sf.jasperreports.export.SimpleOutputStreamExporterOutput;
import org.springframework.beans.factory.ObjectProvider;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.http.HttpStatus;
import org.springframework.http.MediaType;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.PostMapping;
import org.springframework.web.bind.annotation.RequestBody;
import org.springframework.web.bind.annotation.RequestHeader;
import org.springframework.web.bind.annotation.RestController;

@RestController
public class RenderController {
    private static final MediaType XLSX = MediaType.parseMediaType("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");

    private final ReportRegistry registry;
    private final ObjectProvider<DataSource> dataSource;
    private final String token;
    // A filled report is held in memory until it is exported, so only a few are built at once.
    // The API gives up after 30 seconds, so a request waits for a slot for less than that.
    private final Semaphore renderSlots;
    private final long queueWaitMs;

    public RenderController(ReportRegistry registry, ObjectProvider<DataSource> dataSource, @Value("${report.token:}") String token,
            @Value("${report.max-concurrent:2}") int maxConcurrent, @Value("${report.queue-wait-ms:20000}") long queueWaitMs) {
        this.registry = registry;
        this.dataSource = dataSource;
        this.token = token;
        this.renderSlots = new Semaphore(maxConcurrent, true);
        this.queueWaitMs = queueWaitMs;
    }

    @PostMapping("/render")
    public ResponseEntity<byte[]> render(
            @RequestHeader(value = "X-Report-Token", required = false) String given, @RequestBody RenderRequest request) throws Exception {
        if (token.isEmpty() || given == null
                || !MessageDigest.isEqual(token.getBytes(StandardCharsets.UTF_8), given.getBytes(StandardCharsets.UTF_8))) {
            return ResponseEntity.status(HttpStatus.UNAUTHORIZED).build();
        }
        var report = request.report() == null ? null : registry.get(request.report());
        boolean pdf = "pdf".equals(request.format());
        // Labels are for printing only (spec section 9).
        boolean pdfOnly = "qr-labels".equals(request.report()) || "qr-label-roll".equals(request.report());
        if (report == null || !(pdf || ("xlsx".equals(request.format()) && !pdfOnly))) {
            return ResponseEntity.badRequest().build();
        }

        if (!renderSlots.tryAcquire(queueWaitMs, TimeUnit.MILLISECONDS)) {
            return ResponseEntity.status(HttpStatus.SERVICE_UNAVAILABLE).build();
        }
        try {
            return render(report, pdf, request.params());
        } finally {
            renderSlots.release();
        }
    }

    private ResponseEntity<byte[]> render(JasperReport report, boolean pdf, Map<String, Object> requestParams) throws Exception {
        Map<String, Object> params = new HashMap<>(requestParams == null ? Map.of() : requestParams);
        JasperPrint print;
        DataSource ds = dataSource.getIfAvailable();
        if (ds == null) {
            print = JasperFillManager.fillReport(report, params, new JREmptyDataSource());
        } else {
            try (Connection connection = ds.getConnection()) {
                connection.setReadOnly(true);
                print = JasperFillManager.fillReport(report, params, connection);
            }
        }

        ByteArrayOutputStream out = new ByteArrayOutputStream();
        if (pdf) {
            var exporter = new JRPdfExporter();
            exporter.setExporterInput(new SimpleExporterInput(print));
            exporter.setExporterOutput(new SimpleOutputStreamExporterOutput(out));
            exporter.exportReport();
        } else {
            var exporter = new JRXlsxExporter();
            exporter.setExporterInput(new SimpleExporterInput(print));
            exporter.setExporterOutput(new SimpleOutputStreamExporterOutput(out));
            exporter.exportReport();
        }
        return ResponseEntity.ok().contentType(pdf ? MediaType.APPLICATION_PDF : XLSX).body(out.toByteArray());
    }

    @org.springframework.web.bind.annotation.ExceptionHandler(JRException.class)
    ResponseEntity<String> failed(JRException e) {
        return ResponseEntity.status(HttpStatus.INTERNAL_SERVER_ERROR).body("render failed");
    }
}
