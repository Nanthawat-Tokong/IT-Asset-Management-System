namespace ItAsset.Api.Infrastructure.Audit;

public enum AuditAction
{
    Create,
    Update,
    Delete,
    LoginSuccess,
    LoginFailed,
    RoleChange,
    Export,
    LicenseKeyReveal,
    LicenseKeyMigration,
}
