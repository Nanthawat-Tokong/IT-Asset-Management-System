using ItAsset.Api.Infrastructure.Errors;

namespace ItAsset.Api.Tests.Infrastructure;

public class ErrorTitleTests
{
    [Fact]
    public void An_upload_over_the_size_limit_gets_a_Thai_title_that_says_so() =>
        ExceptionMapping.TitleFor(413).Should().Be("ไฟล์ใหญ่เกินกำหนด");
}
