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

    @Test
    void rendersAnXlsx() {
        var response = call("test-token", request("sample", "xlsx"));

        assertThat(response.getStatusCode()).isEqualTo(HttpStatus.OK);
        assertThat(new String(response.getBody(), 0, 2)).isEqualTo("PK");
    }
}
