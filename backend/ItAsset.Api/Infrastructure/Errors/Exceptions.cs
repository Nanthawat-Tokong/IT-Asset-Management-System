namespace ItAsset.Api.Infrastructure.Errors;

/// <summary>A business rule was violated (HTTP 409). The message is shown to the user.</summary>
public sealed class DomainException(string message) : Exception(message);

/// <summary>The requested record does not exist (HTTP 404).</summary>
public sealed class NotFoundException(string message = Messages.NotFound) : Exception(message);

/// <summary>The caller's current rights, read from the database, do not allow this (HTTP 403).</summary>
public sealed class ForbiddenException() : Exception(Messages.Forbidden);

/// <summary>A single field failed a check that needs the database (HTTP 400 with errors[field]).</summary>
public sealed class ValidationFailedException(string field, string message) : Exception(message)
{
    public string Field { get; } = field;
}

/// <summary>A service the API depends on is down or too slow (HTTP 503). Everything else keeps working.</summary>
public sealed class ServiceUnavailableException(string message) : Exception(message);
