package th.itasset.report;

import java.io.ByteArrayInputStream;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.sql.Connection;
import java.sql.DriverManager;
import java.sql.PreparedStatement;
import java.sql.Statement;
import java.util.Map;
import org.apache.pdfbox.pdmodel.PDDocument;
import org.apache.pdfbox.text.PDFTextStripper;
import org.apache.poi.ss.usermodel.DataFormatter;
import org.apache.poi.xssf.usermodel.XSSFWorkbook;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.client.TestRestTemplate;
import org.springframework.http.HttpEntity;
import org.springframework.http.HttpHeaders;
import org.springframework.http.HttpMethod;
import org.springframework.http.MediaType;
import org.springframework.test.context.DynamicPropertyRegistry;
import org.springframework.test.context.DynamicPropertySource;
import org.testcontainers.containers.PostgreSQLContainer;

/** Real PostgreSQL with the schema generated from the API's EF migrations, so reports are tested against what production has. */
@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT, properties = "report.token=test-token")
abstract class ReportDbTestBase {
    static final PostgreSQLContainer<?> DB = new PostgreSQLContainer<>("postgres:16-alpine");

    static {
        DB.start();
        try (Connection c = DriverManager.getConnection(DB.getJdbcUrl(), DB.getUsername(), DB.getPassword());
             Statement s = c.createStatement()) {
            String schema = Files.readString(Path.of("src/test/resources/schema.sql"), StandardCharsets.UTF_8);
            s.execute(schema);
            // The service runs as the real read-only role: the init script creates it, and the least-privilege
            // grants (a migration section that is skipped while the role does not exist) are applied after it.
            s.execute(Files.readString(Path.of("../docker/postgres/init/01-report-role.sql"))
                    .replace("DATABASE itasset", "DATABASE " + DB.getDatabaseName())
                    .replace("ROLE itasset", "ROLE " + DB.getUsername()));
            s.execute(reportRoleGrants(schema));
        } catch (Exception e) {
            throw new IllegalStateException(e);
        }
    }

    /** The report_ro grants section of the migration script, between its BEGIN/END markers. */
    static String reportRoleGrants(String schema) {
        int from = schema.indexOf("-- BEGIN report_ro grants");
        int to = schema.indexOf("-- END report_ro grants");
        if (from < 0 || to < from) throw new IllegalStateException("schema.sql has no report_ro grants section");
        return schema.substring(from, to);
    }

    @DynamicPropertySource
    static void database(DynamicPropertyRegistry registry) {
        registry.add("report.db.url", DB::getJdbcUrl);
        registry.add("report.db.username", () -> "report_ro");
        registry.add("report.db.password", () -> "report_ro_dev");
    }

    @Autowired
    TestRestTemplate http;

    static Connection connection() throws Exception {
        return DriverManager.getConnection(DB.getJdbcUrl(), DB.getUsername(), DB.getPassword());
    }

    static void exec(String sql, Object... args) throws Exception {
        try (Connection c = connection(); PreparedStatement p = c.prepareStatement(sql)) {
            for (int i = 0; i < args.length; i++) p.setObject(i + 1, args[i]);
            p.execute();
        }
    }

    static void clean() throws Exception {
        exec("TRUNCATE disposals, maintenance_records, loan_requests, asset_movements, notifications, assets, asset_categories, locations, departments, vendors, contracts, users RESTART IDENTITY CASCADE");
    }

    byte[] render(String report, String format, Map<String, Object> params) {
        HttpHeaders headers = new HttpHeaders();
        headers.setContentType(MediaType.APPLICATION_JSON);
        headers.set("X-Report-Token", "test-token");
        var response = http.exchange("/render", HttpMethod.POST,
                new HttpEntity<>(Map.of("report", report, "format", format, "params", params), headers), byte[].class);
        if (!response.getStatusCode().is2xxSuccessful()) {
            throw new AssertionError("render " + report + " " + format + " -> " + response.getStatusCode());
        }
        return response.getBody();
    }

    String pdfText(String report, Map<String, Object> params) throws Exception {
        try (PDDocument doc = PDDocument.load(render(report, "pdf", params))) {
            return new PDFTextStripper().getText(doc);
        }
    }

    /**
     * Thai text with the marks above and below the line removed (and SARA AM as SARA AA). PDFs draw Thai through
     * the glyph renderer, which keeps the real text as ActualText for copy and search; PDFBox's text extraction
     * ignores ActualText and drops some marks, so tests compare Thai PDF text in this form.
     */
    static String withoutThaiMarks(String text) {
        return text.replace('\u0E33', '\u0E32').replaceAll("[\u0E31\u0E34-\u0E3A\u0E47-\u0E4E]", "");
    }

    String xlsxText(String report, Map<String, Object> params) throws Exception {
        var sb = new StringBuilder();
        var fmt = new DataFormatter();
        try (var wb = new XSSFWorkbook(new ByteArrayInputStream(render(report, "xlsx", params)))) {
            wb.getSheetAt(0).forEach(row -> row.forEach(cell -> sb.append(fmt.formatCellValue(cell)).append('|')));
        }
        return sb.toString();
    }

    // --- fixtures -----------------------------------------------------------------------------------------

    static final String CAT = "11111111-1111-1111-1111-111111111111";
    static final String CAT2 = "11111111-1111-1111-1111-222222222222";
    static final String LOC = "22222222-2222-2222-2222-222222222222";
    static final String USR = "33333333-3333-3333-3333-333333333333";

    static void baseData() throws Exception {
        clean();
        String ts = "now()";
        exec("INSERT INTO asset_categories (id,code,name,kind,gov_code_prefix,useful_life_years,is_active,created_at,updated_at) VALUES (?::uuid,'PC','คอมพิวเตอร์','HARDWARE','7440-001',3,true,now(),now())", CAT);
        exec("INSERT INTO asset_categories (id,code,name,kind,gov_code_prefix,useful_life_years,is_active,created_at,updated_at) VALUES (?::uuid,'NB','โน้ตบุ๊ก','HARDWARE','7440-002',3,true,now(),now())", CAT2);
        exec("INSERT INTO locations (id,code,name,is_active,created_at,updated_at) VALUES (?::uuid,'L1','ห้องไอที',true,now(),now())", LOC);
        exec("INSERT INTO users (id,username,password_hash,full_name,role,is_active,must_change_password,failed_login_count,auth_provider,created_at,updated_at) VALUES (?::uuid,'u1','x','สมชาย ใจดี','STAFF',true,false,0,'LOCAL',now(),now())", USR);
    }

    static void asset(String id, String code, String category, String status, String purchaseDate, double price) throws Exception {
        exec("INSERT INTO assets (id,asset_code,category_id,brand,model,location_id,status,purchase_date,purchase_price,created_at,updated_at) VALUES (?::uuid,?,?::uuid,'HP','ProDesk 400 G9',?::uuid,?,?::date,?,now(),now())",
                id, code, category, LOC, status, purchaseDate, price);
    }
}
