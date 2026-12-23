namespace ItAsset.Api.Modules.Movements;

public enum MovementType
{
    Assign,
    Unassign,
    Transfer,
    LoanOut,
    LoanReturn,
    /// <summary>A borrowed asset passed from one borrower to the next, who accepted it.</summary>
    LoanHandover,
}
