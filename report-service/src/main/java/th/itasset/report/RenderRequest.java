package th.itasset.report;

import java.util.Map;

public record RenderRequest(String report, String format, Map<String, Object> params) {
}
