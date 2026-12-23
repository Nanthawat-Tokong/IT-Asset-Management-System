namespace ItAsset.Api.Modules.Loans;

public enum LoanStatus
{
    Pending,
    Approved,
    Rejected,
    Returned,
    Cancelled,
    /// <summary>The borrower handed the asset on; the person who accepted it has a new loan (<see cref="LoanRequest.HandedOverFromId"/>).</summary>
    HandedOver,
}
