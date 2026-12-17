package th.itasset.report;

import static org.assertj.core.api.Assertions.assertThat;

import java.util.Map;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;

class AssetReportsTest extends ReportDbTestBase {
    static final String A1 = "aaaaaaaa-0000-0000-0000-000000000001";
    static final String A2 = "aaaaaaaa-0000-0000-0000-000000000002";
    static final String A3 = "aaaaaaaa-0000-0000-0000-000000000003";

    @BeforeEach
    void data() throws Exception {
        baseData();
        asset(A1, "IT-000001", CAT, "SPARE", "2025-10-01", 30001);
        asset(A2, "IT-000002", CAT2, "IN_USE", "2026-04-01", 45000);
        asset(A3, "IT-000003", CAT, "DISPOSED", "2024-01-15", 20001);
        exec("INSERT INTO disposals (id,asset_id,method,reason,approval_doc_no,disposed_at,book_value_at_disposal,proceeds,performed_by,created_at,updated_at) VALUES (gen_random_uuid(),?::uuid,'DESTROY','ชำรุดเกินซ่อม','พส 12/2569','2026-11-01',1234.50,0,?::uuid,now(),now())", A3, USR);
    }

    @Test
    void assetRegisterListsEverythingAndShowsBuddhistYears() throws Exception {
        String pdf = pdfText("asset-register", Map.of());

        assertThat(pdf).contains("IT-000001", "IT-000002", "IT-000003", "01/10/2568");
    }

    @Test
    void assetRegisterFiltersByCategoryAndStatus() throws Exception {
        assertThat(pdfText("asset-register", Map.of("categoryId", CAT2))).contains("IT-000002").doesNotContain("IT-000001");
        String xlsx = xlsxText("asset-register", Map.of("status", "SPARE"));
        assertThat(xlsx).contains("IT-000001").doesNotContain("IT-000002");
    }

    @Test
    void disposalReportFiltersByDateRange() throws Exception {
        assertThat(pdfText("disposals", Map.of())).contains("IT-000003", "พส 12/2569", "01/11/2569");
        assertThat(pdfText("disposals", Map.of("fromDate", "2026-12-01"))).doesNotContain("IT-000003");
        assertThat(xlsxText("disposals", Map.of("fromDate", "2026-11-01", "toDate", "2026-11-30"))).contains("IT-000003");
    }
}
