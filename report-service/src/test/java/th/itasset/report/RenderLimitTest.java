package th.itasset.report;

import static org.assertj.core.api.Assertions.assertThat;

import java.util.Map;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.client.TestRestTemplate;
import org.springframework.http.HttpEntity;
import org.springframework.http.HttpHeaders;
import org.springframework.http.HttpMethod;
import org.springframework.http.HttpStatus;
import org.springframework.http.MediaType;

/** With no free render slot, a request waits briefly and then gets 503 instead of piling more reports into memory. */
@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT,
        properties = {"report.token=test-token", "report.max-concurrent=0", "report.queue-wait-ms=10"})
class RenderLimitTest {
    @Autowired
    TestRestTemplate http;

    @Test
    void aRequestWithNoFreeRenderSlotIsTurnedAway() {
        HttpHeaders headers = new HttpHeaders();
        headers.setContentType(MediaType.APPLICATION_JSON);
        headers.set("X-Report-Token", "test-token");
        var body = Map.of("report", "sample", "format", "pdf", "params", Map.of("title", "x"));

        var response = http.exchange("/render", HttpMethod.POST, new HttpEntity<>(body, headers), byte[].class);

        assertThat(response.getStatusCode()).isEqualTo(HttpStatus.SERVICE_UNAVAILABLE);
    }
}
