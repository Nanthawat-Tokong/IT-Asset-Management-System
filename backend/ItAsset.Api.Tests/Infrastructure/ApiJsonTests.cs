using System.Text.Json;
using ItAsset.Api.Infrastructure.Http;

namespace ItAsset.Api.Tests.Infrastructure;

public class ApiJsonTests
{
    public enum Sample { InUse, LoginFailed }

    public sealed record Payload(Sample Status, DateOnly Day);

    [Fact]
    public void Serializes_camel_case_properties_and_upper_snake_enums()
    {
        var json = JsonSerializer.Serialize(new Payload(Sample.LoginFailed, new DateOnly(2025, 4, 1)), ApiJson.Options);

        json.Should().Be("""{"status":"LOGIN_FAILED","day":"2025-04-01"}""");
    }

    [Fact]
    public void Reads_upper_snake_enum_values()
    {
        var payload = JsonSerializer.Deserialize<Payload>("""{"status":"IN_USE","day":"2025-04-01"}""", ApiJson.Options);

        payload!.Status.Should().Be(Sample.InUse);
    }

    [Fact]
    public void Rejects_numeric_enum_values()
    {
        var act = () => JsonSerializer.Deserialize<Payload>("""{"status":0,"day":"2025-04-01"}""", ApiJson.Options);

        act.Should().Throw<JsonException>();
    }
}
