namespace ItAsset.Api.Infrastructure.Errors;

/// <summary>A business rule was violated (HTTP 409). The message is shown to the user.</summary>
public sealed class DomainException(string message) : Exception(message);

/// <summary>The requested record does not exist (HTTP 404).</summary>
public sealed class NotFoundException(string message = Messages.NotFound) : Exception(message);

/// <summary>A single field failed a check that needs the database (HTTP 400 with errors[field]).</summary>
public sealed class ValidationFailedException(string field, string message) : Exception(message)
{
    public string Field { get; } = field;
}
