namespace ItAsset.Api.Tests.Infrastructure;

/// <summary>All tests that hit the API share one host and one database container, and run one at a time.</summary>
[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}
