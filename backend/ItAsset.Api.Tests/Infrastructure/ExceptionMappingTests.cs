using ItAsset.Api.Infrastructure.Errors;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ItAsset.Api.Tests.Infrastructure;

public class ExceptionMappingTests
{
    [Fact]
    public void Domain_exception_maps_to_409_with_its_own_message()
    {
        var mapped = ExceptionMapping.Map(new DomainException("x"));

        mapped.Status.Should().Be(409);
        mapped.Detail.Should().Be("x");
    }

    [Fact]
    public void Not_found_exception_maps_to_404()
    {
        var mapped = ExceptionMapping.Map(new NotFoundException());

        mapped.Status.Should().Be(404);
        mapped.Detail.Should().Be(Messages.NotFound);
    }

    [Fact]
    public void Validation_failed_exception_maps_to_400_with_field_error()
    {
        var mapped = ExceptionMapping.Map(new ValidationFailedException("serialNumber", "m"));

        mapped.Status.Should().Be(400);
        mapped.Detail.Should().Be(Messages.ValidationFailed);
        mapped.Errors.Should().NotBeNull();
        mapped.Errors!["serialNumber"].Should().Equal("m");
    }

    [Fact]
    public void Concurrency_exception_maps_to_409_conflict_message()
    {
        var mapped = ExceptionMapping.Map(new DbUpdateConcurrencyException());

        mapped.Status.Should().Be(409);
        mapped.Detail.Should().Be(Messages.ConcurrencyConflict);
    }

    [Fact]
    public void Unique_violation_maps_to_409_duplicate()
    {
        var mapped = ExceptionMapping.Map(new DbUpdateException("", new PostgresException("", "ERROR", "ERROR", "23505")));

        mapped.Status.Should().Be(409);
        mapped.Detail.Should().Be(Messages.Duplicate);
    }

    [Fact]
    public void Foreign_key_violation_maps_to_409_in_use()
    {
        var mapped = ExceptionMapping.Map(new DbUpdateException("", new PostgresException("", "ERROR", "ERROR", "23503")));

        mapped.Status.Should().Be(409);
        mapped.Detail.Should().Be(Messages.InUse);
    }

    [Fact]
    public void Other_database_errors_map_to_500()
    {
        var mapped = ExceptionMapping.Map(new DbUpdateException("", new PostgresException("", "ERROR", "ERROR", "42P01")));

        mapped.Status.Should().Be(500);
        mapped.Detail.Should().Be(Messages.Internal);
    }

    [Fact]
    public void Unreadable_request_maps_to_400_instead_of_500()
    {
        var mapped = ExceptionMapping.Map(new Microsoft.AspNetCore.Http.BadHttpRequestException("bad json"));

        mapped.Status.Should().Be(400);
        mapped.Detail.Should().Be(Messages.ValidationFailed);
    }

    [Fact]
    public void Unexpected_exception_maps_to_500_without_leaking_its_message()
    {
        var mapped = ExceptionMapping.Map(new InvalidOperationException("secret connection string"));

        mapped.Status.Should().Be(500);
        mapped.Detail.Should().Be(Messages.Internal);
    }
}
