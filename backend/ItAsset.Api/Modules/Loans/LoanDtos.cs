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
    DateTimeOffset CreatedAt,
    string? HandoverToName = null);

public sealed record ApproveLoanRequest(Guid? AssetId, string? Note);

public sealed record RejectLoanRequest(string? Note);

public sealed record ReturnLoanRequest(string? Note);

public sealed record StartHandoverRequest(Guid ToUserId, string? Note);

/// <summary>An offer waiting for the caller to accept or decline.</summary>
public sealed record LoanHandoverOfferDto(
    Guid LoanId, string FromName, string AssetCode, string CategoryName, DateOnly DueDate, string? Note, DateTimeOffset OfferedAt);

/// <summary>Just enough to pick the right person: no username, e-mail or role.</summary>
public sealed record HandoverCandidateDto(Guid Id, string FullName, string? DepartmentName);
