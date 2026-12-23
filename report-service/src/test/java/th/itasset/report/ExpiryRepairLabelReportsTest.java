package th.itasset.report;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

import java.util.Map;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;

class ExpiryRepairLabelReportsTest extends ReportDbTestBase {
    static final String A1 = "aaaaaaaa-0000-0000-0000-000000000001";
    static final String A2 = "aaaaaaaa-0000-0000-0000-000000000002";
    static final String A3 = "aaaaaaaa-0000-0000-0000-000000000003";

    @BeforeEach
    void data() throws Exception {
        baseData();
        asset(A1, "IT-000001", CAT, "IN_USE", "2025-10-01", 30001);
        asset(A2, "IT-000002", CAT2, "SPARE", "2026-04-01", 45000);
        asset(A3, "IT-000003", CAT, "DISPOSED", "2024-01-15", 20001);
        exec("UPDATE assets SET warranty_end = current_date + 10 WHERE id = ?::uuid", A1);
        exec("UPDATE assets SET license_expiry = current_date + 40, license_key = 'SECRET-LICENSE-KEY-123' WHERE id = ?::uuid", A2);
        exec("UPDATE assets SET warranty_end = current_date + 5 WHERE id = ?::uuid", A3);
        exec("INSERT INTO maintenance_records (id,asset_id,kind,symptom,status,reported_by,reported_at,resolved_at,cost,created_at,updated_at) VALUES (gen_random_uuid(),?::uuid,'REPAIR','จอดับ','RESOLVED',?::uuid,'2026-05-01T03:00:00Z','2026-05-03T03:00:00Z',1500.50,now(),now())", A1, USR);
        exec("INSERT INTO maintenance_records (id,asset_id,kind,symptom,status,reported_by,reported_at,resolved_at,cost,created_at,updated_at) VALUES (gen_random_uuid(),?::uuid,'REPAIR','คีย์บอร์ดเสีย','RESOLVED',?::uuid,'2026-06-01T03:00:00Z','2026-06-02T03:00:00Z',499.50,now(),now())", A2, USR);
    }

    @Test
    void expiringListsOnlyActiveAssetsInsideTheWindowAndNeverTheLicenceKey() throws Exception {
        String within30 = pdfText("expiring", Map.of("days", "30"));
        assertThat(within30).contains("IT-000001", "ประกัน").doesNotContain("IT-000002").doesNotContain("IT-000003");

        String within60 = pdfText("expiring", Map.of("days", "60"));
        assertThat(within60).contains("IT-000001", "IT-000002", "ไลเซนส์").doesNotContain("SECRET-LICENSE-KEY-123");
        assertThat(xlsxText("expiring", Map.of("days", "60"))).doesNotContain("SECRET-LICENSE-KEY-123");
    }

    @Test
    void repairHistoryShowsCostsAndATotalAndFilters() throws Exception {
        String all = pdfText("repair-history", Map.of());
        assertThat(all).contains("จอดับ", "คีย์บอร์ดเสีย", "1,500.50", "ค่าใช้จ่ายรวม 2,000.00");

        String june = pdfText("repair-history", Map.of("fromDate", "2026-06-01", "toDate", "2026-06-30"));
        assertThat(june).contains("คีย์บอร์ดเสีย").doesNotContain("จอดับ");
        assertThat(pdfText("repair-history", Map.of("categoryId", CAT))).contains("จอดับ").doesNotContain("คีย์บอร์ดเสีย");
    }

    @Test
    void qrLabelsListOnlyTheSelectedAssetsAndAreNotAvailableAsXlsx() throws Exception {
        String text = pdfText("qr-labels", Map.of("assetIds", A1 + "," + A2, "baseUrl", "https://assets.example.test"));

        assertThat(text).contains("IT-000001", "IT-000002");
        assertThat(pdfText("qr-labels", Map.of("assetIds", A1, "baseUrl", "https://assets.example.test"))).doesNotContain("IT-000002");
        assertThatThrownBy(() -> render("qr-labels", "xlsx", Map.of("assetIds", A1, "baseUrl", "https://x")))
                .hasMessageContaining("400");
    }

    /** For a label printer: one 50 x 30 mm label per page, so each page comes out as one sticker. */
    @Test
    void rollLabelsPutOneLabelOnEachSmallPage() throws Exception {
        byte[] pdf = render("qr-label-roll", "pdf", Map.of("assetIds", A1 + "," + A2, "baseUrl", "https://assets.example.test"));
        try (var doc = org.apache.pdfbox.pdmodel.PDDocument.load(pdf)) {
            assertThat(doc.getNumberOfPages()).isEqualTo(2);
            var size = doc.getPage(0).getMediaBox();
            assertThat(size.getWidth()).isCloseTo(141.7f, org.assertj.core.data.Offset.offset(1f));   // 50 mm
            assertThat(size.getHeight()).isCloseTo(85.0f, org.assertj.core.data.Offset.offset(1f));   // 30 mm
            var stripper = new org.apache.pdfbox.text.PDFTextStripper();
            stripper.setStartPage(1);
            stripper.setEndPage(1);
            assertThat(stripper.getText(doc)).contains("IT-000001").doesNotContain("IT-000002");
        }
        assertThatThrownBy(() -> render("qr-label-roll", "xlsx", Map.of("assetIds", A1, "baseUrl", "https://x")))
                .hasMessageContaining("400");
    }

    @Test
    void qrLabelsDoNotCarryTheLicenceKey() throws Exception {
        String text = pdfText("qr-labels", Map.of("assetIds", A2, "baseUrl", "https://assets.example.test"));

        assertThat(text).doesNotContain("SECRET-LICENSE-KEY-123");
    }
}
