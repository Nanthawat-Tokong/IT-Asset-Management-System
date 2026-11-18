package th.itasset.report;

import java.io.ByteArrayOutputStream;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.sql.Connection;
import java.util.HashMap;
import java.util.Map;
import javax.sql.DataSource;
import net.sf.jasperreports.engine.JRException;
import net.sf.jasperreports.engine.JasperFillManager;
import net.sf.jasperreports.engine.JasperPrint;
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

    public RenderController(ReportRegistry registry, ObjectProvider<DataSource> dataSource, @Value("${report.token:}") String token) {
        this.registry = registry;
        this.dataSource = dataSource;
        this.token = token;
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
        boolean pdfOnly = "qr-labels".equals(request.report());
        if (report == null || !(pdf || ("xlsx".equals(request.format()) && !pdfOnly))) {
            return ResponseEntity.badRequest().build();
        }

        Map<String, Object> params = new HashMap<>(request.params() == null ? Map.of() : request.params());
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
