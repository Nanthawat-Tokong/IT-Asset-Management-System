package th.itasset.report;

import static org.assertj.core.api.Assertions.assertThat;

import java.util.Map;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;

class StockCountReportTest extends ReportDbTestBase {
    static final String COUNT = "cccccccc-0000-0000-0000-000000000001";
    static final String LOC2 = "22222222-2222-2222-2222-333333333333";
    static final String A1 = "aaaaaaaa-0000-0000-0000-000000000001";
    static final String A2 = "aaaaaaaa-0000-0000-0000-000000000002";
    static final String A3 = "aaaaaaaa-0000-0000-0000-000000000003";
    static final String A4 = "aaaaaaaa-0000-0000-0000-000000000004";

    @BeforeEach
    void data() throws Exception {
        baseData();
        exec("INSERT INTO locations (id,code,name,is_active,created_at,updated_at) VALUES (?::uuid,'L2','ห้องประชุม',true,now(),now())", LOC2);
        asset(A1, "IT-000001", CAT, "IN_USE", "2025-10-01", 30001);
        asset(A2, "IT-000002", CAT, "SPARE", "2025-10-01", 30001);
        asset(A3, "IT-000003", CAT, "SPARE", "2025-10-01", 30001);
        asset(A4, "IT-000004", CAT, "SPARE", "2025-10-01", 30001);
        exec("INSERT INTO stock_counts (id,name,fiscal_year,status,opened_by,opened_at,closed_at,created_at,updated_at) VALUES (?::uuid,'ตรวจนับประจำปี 2569',2569,'CLOSED',?::uuid,now(),now(),now(),now())", COUNT, USR);
        item(A1, "FOUND", LOC);
        item(A2, "MISPLACED", LOC2);
        item(A3, "MISSING", null);
        item(A4, "FOUND", LOC);
    }

    private static void item(String asset, String result, String foundLoc) throws Exception {
        exec("INSERT INTO stock_count_items (id,stock_count_id,asset_id,expected_location_id,result,found_location_id,created_at,updated_at) VALUES (gen_random_uuid(),?::uuid,?::uuid,?::uuid,?,?::uuid,now(),now())",
                COUNT, asset, LOC, result, foundLoc);
    }

    @Test
    void summarisesEveryResultAndListsOnlyTheMissingAndMisplacedAssets() throws Exception {
        String text = withoutThaiMarks(pdfText("stock-count-result", Map.of("stockCountId", COUNT)));

        assertThat(text).contains(
                withoutThaiMarks("ตรวจนับประจำปี 2569"), "พบ 2", withoutThaiMarks("ผิดที่ 1"), withoutThaiMarks("ไม่พบ 1"));
        assertThat(text).contains("IT-000002", "IT-000003", withoutThaiMarks("ห้องประชุม"))
                .doesNotContain("IT-000001").doesNotContain("IT-000004");
    }

    @Test
    void misplacedAssetsComeBeforeMissingOnesAsInTheSummaryLine() throws Exception {
        exec("UPDATE stock_count_items SET result = 'MISSING' WHERE asset_id = ?::uuid", A2);
        exec("UPDATE stock_count_items SET result = 'MISPLACED', found_location_id = ?::uuid WHERE asset_id = ?::uuid", LOC2, A3);
        exec("UPDATE assets SET asset_code = 'IT-000009' WHERE id = ?::uuid", A3);

        String text = pdfText("stock-count-result", Map.of("stockCountId", COUNT));

        assertThat(text.indexOf("IT-000009")).isLessThan(text.indexOf("IT-000002"));
    }

    @Test
    void xlsxHasTheSameRows() throws Exception {
        String sheet = xlsxText("stock-count-result", Map.of("stockCountId", COUNT));

        assertThat(sheet).contains("IT-000002", "IT-000003").doesNotContain("IT-000001");
    }

    @Test
    void foundItemsTakeNoSpaceInTheList() throws Exception {
        addFoundItems(80);
        byte[] pdf = render("stock-count-result", "pdf", Map.of("stockCountId", COUNT));
        try (org.apache.pdfbox.pdmodel.PDDocument doc = org.apache.pdfbox.pdmodel.PDDocument.load(pdf)) {
            assertThat(doc.getNumberOfPages()).isEqualTo(1);
        }
    }

    @Test
    void foundItemsTakeNoRowsInTheSpreadsheet() throws Exception {
        int before = lastRowOfSpreadsheet();
        addFoundItems(80);

        assertThat(lastRowOfSpreadsheet()).isEqualTo(before);
    }

    private int lastRowOfSpreadsheet() throws Exception {
        byte[] xlsx = render("stock-count-result", "xlsx", Map.of("stockCountId", COUNT));
        try (var wb = new org.apache.poi.xssf.usermodel.XSSFWorkbook(new java.io.ByteArrayInputStream(xlsx))) {
            return wb.getSheetAt(0).getLastRowNum();
        }
    }

    private static void addFoundItems(int count) throws Exception {
        for (int i = 0; i < count; i++) {
            String id = String.format("bbbbbbbb-0000-0000-0000-%012d", i);
            asset(id, String.format("IT-9%05d", i), CAT, "SPARE", "2025-10-01", 30001);
            item(id, "FOUND", LOC);
        }
    }
}
