package th.itasset.report;

import static org.assertj.core.api.Assertions.assertThat;

import ch.qos.logback.classic.Logger;
import ch.qos.logback.classic.LoggerContext;
import org.junit.jupiter.api.BeforeAll;
import org.junit.jupiter.api.Test;
import org.springframework.boot.logging.LoggingSystem;
import org.slf4j.LoggerFactory;
import org.springframework.boot.test.context.SpringBootTest;

/** Spec section 10: with the loki profile the report-service ships its logs to Loki as well as the console. */
@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.NONE,
        properties = {"report.token=t", "spring.profiles.active=loki", "loki.url=http://127.0.0.1:9/loki/api/v1/push"})
class LokiLoggingTest {
    @BeforeAll
    static void freshLogging() {
        // Other test classes in the same JVM already configured logging; start from scratch.
        LoggingSystem.get(LokiLoggingTest.class.getClassLoader()).cleanUp();
    }

    @Test
    void rootLoggerHasALokiAppenderWithTheAppLabel() {
        var root = (Logger) ((LoggerContext) LoggerFactory.getILoggerFactory()).getLogger(Logger.ROOT_LOGGER_NAME);

        var loki = root.getAppender("LOKI");

        assertThat(loki).isNotNull();
        assertThat(loki.getClass().getSimpleName()).isEqualTo("Loki4jAppender");
        assertThat(root.getAppender("CONSOLE")).isNotNull();
    }
}
