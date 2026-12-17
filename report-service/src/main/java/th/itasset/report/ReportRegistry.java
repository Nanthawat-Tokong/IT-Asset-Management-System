package th.itasset.report;

import java.io.InputStream;
import java.util.Map;
import java.util.concurrent.ConcurrentHashMap;
import net.sf.jasperreports.engine.JasperCompileManager;
import net.sf.jasperreports.engine.JasperReport;
import org.springframework.core.io.Resource;
import org.springframework.core.io.support.PathMatchingResourcePatternResolver;
import org.springframework.stereotype.Component;

/** Compiles every reports/*.jrxml once at start and keeps the result. A broken report stops the service from starting. */
@Component
public class ReportRegistry {
    private final Map<String, JasperReport> reports = new ConcurrentHashMap<>();

    public ReportRegistry() throws Exception {
        for (Resource resource : new PathMatchingResourcePatternResolver().getResources("classpath*:reports/*.jrxml")) {
            String name = resource.getFilename().replaceFirst("\\.jrxml$", "");
            try (InputStream in = resource.getInputStream()) {
                reports.put(name, JasperCompileManager.compileReport(in));
            }
        }
    }

    public JasperReport get(String name) {
        return reports.get(name);
    }

    public java.util.Set<String> names() {
        return reports.keySet();
    }
}
