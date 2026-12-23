package th.itasset.report;

import static org.assertj.core.api.Assertions.assertThat;

import java.util.Map;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;

class DepreciationReportsTest extends ReportDbTestBase {
    static final String A1 = "aaaaaaaa-0000-0000-0000-000000000001";
    static final String A2 = "aaaaaaaa-0000-0000-0000-000000000002";
    static final String A3 = "aaaaaaaa-0000-0000-0000-000000000003";

    @BeforeEach
    void data() throws Exception {
        baseData();
        asset(A1, "IT-000001", CAT, "SPARE", "2025-10-01", 30001);   // 10,000 a year from FY2026
        asset(A2, "IT-000002", CAT2, "IN_USE", "2026-04-01", 45000);
        asset(A3, "IT-000003", CAT, "SPARE", "2024-01-15", 20001);   // 6,666.67 a year, FY2024 is partial
    }

    @Test
    void ledgerShowsTheYearlyScheduleFromTheSharedViewInBuddhistYears() throws Exception {
        String text = pdfText("asset-ledger", Map.of("assetId", A1));

        assertThat(text).contains("IT-000001", "2569", "2570", "2571", "10,000.00", "30,000.00", "1.00");
        assertThat(text).doesNotContain("IT-000002");
    }

    @Test
    void ledgerOfAnAssetWithoutDepreciationStillRendersTheHeader() throws Exception {
        exec("UPDATE assets SET purchase_price = 1 WHERE id = ?::uuid", A1);

        assertThat(pdfText("asset-ledger", Map.of("assetId", A1))).contains("IT-000001");
    }

    @Test
    void summaryAddsUpTheFiscalYearPerCategory() throws Exception {
        // FY2026 for category PC: A1 full year 10,000.00 + A3 full year 6,666.67
        String pdf = pdfText("depreciation-summary", Map.of("fiscalYear", "2026", "categoryId", CAT));
        assertThat(pdf).contains("คอมพิวเตอร์", "16,666.67").doesNotContain("โน้ตบุ๊ก");

        assertThat(xlsxText("depreciation-summary", Map.of("fiscalYear", "2026"))).contains("คอมพิวเตอร์", "16,666.67", "โน้ตบุ๊ก");
    }

    @Test
    void summaryTitleNamesTheFiscalYearInBuddhistEra() throws Exception {
        assertThat(withoutThaiMarks(pdfText("depreciation-summary", Map.of("fiscalYear", "2026"))))
                .contains(withoutThaiMarks("ปีงบประมาณ พ.ศ. 2569"));
    }

    @Test
    void summaryEndsWithTotalsOfEveryColumn() throws Exception {
        String[] totals = new String[3];
        try (var c = connection(); var s = c.createStatement(); var rs = s.executeQuery(
                "SELECT to_char(sum(amount),'FM999,999,990.00'), to_char(sum(accumulated_end),'FM999,999,990.00'), to_char(sum(book_value_end),'FM999,999,990.00') FROM v_asset_depreciation WHERE fiscal_year = 2026")) {
            rs.next();
            for (int i = 0; i < 3; i++) totals[i] = rs.getString(i + 1);
        }

        String pdf = pdfText("depreciation-summary", Map.of("fiscalYear", "2026"));
        assertThat(pdf).contains("รวม");
        assertThat(pdf.substring(pdf.lastIndexOf("รวม"))).contains(totals);
    }

    @Test
    void summaryOfACategoryMatchesTheViewExactly() throws Exception {
        String expected;
        try (var c = connection(); var s = c.createStatement(); var rs = s.executeQuery("SELECT to_char(sum(v.amount),'FM999,999,990.00') FROM v_asset_depreciation v JOIN assets a ON a.id = v.asset_id WHERE v.fiscal_year = 2027 AND a.category_id = '"+CAT+"'::uuid")) {
            rs.next();
            expected = rs.getString(1);
        }

        assertThat(xlsxText("depreciation-summary", Map.of("fiscalYear", "2027", "categoryId", CAT))).contains(expected);
    }
}
