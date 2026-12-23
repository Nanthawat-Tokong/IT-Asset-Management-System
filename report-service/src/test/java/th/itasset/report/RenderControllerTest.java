package th.itasset.report;

import static org.assertj.core.api.Assertions.assertThat;

import java.util.Map;
import org.apache.pdfbox.pdmodel.PDDocument;
import org.apache.pdfbox.text.PDFTextStripper;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.client.TestRestTemplate;
import org.springframework.http.HttpEntity;
import org.springframework.http.HttpHeaders;
import org.springframework.http.HttpMethod;
import org.springframework.http.HttpStatus;
import org.springframework.http.MediaType;

@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT, properties = "report.token=test-token")
class RenderControllerTest {
    @Autowired
    TestRestTemplate http;

    private org.springframework.http.ResponseEntity<byte[]> call(String token, Object body) {
        HttpHeaders headers = new HttpHeaders();
        headers.setContentType(MediaType.APPLICATION_JSON);
        if (token != null) headers.set("X-Report-Token", token);
        return http.exchange("/render", HttpMethod.POST, new HttpEntity<>(body, headers), byte[].class);
    }

    private Map<String, Object> request(String report, String format) {
        return Map.of("report", report, "format", format, "params", Map.of("title", "ทะเบียนทรัพย์สิน ๑๒๓"));
    }

    @Test
    void missingOrWrongTokenIsRefused() {
        assertThat(call(null, request("sample", "pdf")).getStatusCode()).isEqualTo(HttpStatus.UNAUTHORIZED);
        assertThat(call("wrong", request("sample", "pdf")).getStatusCode()).isEqualTo(HttpStatus.UNAUTHORIZED);
    }

    @Test
    void unknownReportOrFormatIsABadRequest() {
        assertThat(call("test-token", request("nope", "pdf")).getStatusCode()).isEqualTo(HttpStatus.BAD_REQUEST);
        assertThat(call("test-token", request("sample", "docx")).getStatusCode()).isEqualTo(HttpStatus.BAD_REQUEST);
    }

    @Test
    void rendersAPdfWithEmbeddedThaiText() throws Exception {
        var response = call("test-token", request("sample", "pdf"));

        assertThat(response.getStatusCode()).isEqualTo(HttpStatus.OK);
        byte[] body = response.getBody();
        assertThat(new String(body, 0, 4)).isEqualTo("%PDF");
        try (PDDocument doc = PDDocument.load(body)) {
            assertThat(new PDFTextStripper().getText(doc)).contains("ทะเบียนทรัพย์สิน");
            assertThat(doc.getPage(0).getResources().getFontNames()).isNotEmpty();
        }
    }

    /**
     * Thai tone marks above upper vowels ("เสื่อม", "นี้") overlapped when the PDF library placed glyphs one after
     * another. Thai text now goes through the glyph renderer, which draws the shaped glyphs and keeps the real text
     * as ActualText so it can still be copied and searched.
     */
    @Test
    void thaiTextIsShapedAndKeepsItsRealTextForCopyAndSearch() throws Exception {
        var context = net.sf.jasperreports.engine.DefaultJasperReportsContext.getInstance();
        assertThat(context.getProperty("net.sf.jasperreports.export.pdf.glyph.renderer.blocks.thai")).isEqualTo("thai");

        byte[] body = call("test-token", request("sample", "pdf")).getBody();
        try (PDDocument doc = PDDocument.load(body)) {
            var parser = new org.apache.pdfbox.pdfparser.PDFStreamParser(doc.getPage(0));
            parser.parse();
            var actualTexts = parser.getTokens().stream()
                    .filter(t -> t instanceof org.apache.pdfbox.cos.COSDictionary)
                    .map(t -> ((org.apache.pdfbox.cos.COSDictionary) t).getString(org.apache.pdfbox.cos.COSName.getPDFName("ActualText")))
                    .filter(java.util.Objects::nonNull)
                    .reduce("", String::concat);
            assertThat(actualTexts).contains("ทะเบียนทรัพย์สิน");
        }
    }

    @Test
    void rendersAnXlsx() {
        var response = call("test-token", request("sample", "xlsx"));

        assertThat(response.getStatusCode()).isEqualTo(HttpStatus.OK);
        assertThat(new String(response.getBody(), 0, 2)).isEqualTo("PK");
    }
}
