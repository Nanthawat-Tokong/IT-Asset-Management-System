namespace ItAsset.Api.Modules.Loans;

public sealed record CreateLoanRequest(Guid CategoryId, string Purpose, DateOnly StartDate, DateOnly DueDate);

/// <summary>Safe for the requester to read: no internal ids beyond the request itself.</summary>
public sealed record LoanRequestDto(
    Guid Id,
    string RequesterName,
    Guid CategoryId,
    string CategoryName,
    string? AssetCode,
    string Purpose,
    DateOnly StartDate,
    DateOnly DueDate,
    LoanStatus Status,
    string? DecisionNote,
    DateTimeOffset? DecidedAt,
    DateTimeOffset? ReturnedAt,
    DateTimeOffset CreatedAt);
