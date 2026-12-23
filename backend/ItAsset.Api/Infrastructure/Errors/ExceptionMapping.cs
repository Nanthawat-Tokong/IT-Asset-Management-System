using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ItAsset.Api.Infrastructure.Errors;

public sealed record MappedError(int Status, string Title, string Detail, IDictionary<string, string[]>? Errors = null);

/// <summary>Translates exceptions into the HTTP error contract (status, Thai title/detail, field errors).</summary>
public static class ExceptionMapping
{
    public static MappedError Map(Exception ex) => ex switch
    {
        ValidationFailedException v => Error(400, Messages.ValidationFailed, new Dictionary<string, string[]> { [v.Field] = [v.Message] }),
        ForbiddenException f => Error(403, f.Message),
        NotFoundException n => Error(404, n.Message),
        DomainException d => Error(409, d.Message),
        ServiceUnavailableException u => Error(503, u.Message),
        // Thrown for unreadable bodies/parameters when ThrowOnBadRequest is on (Development).
        BadHttpRequestException => Error(400, Messages.ValidationFailed),
        // DbUpdateConcurrencyException derives from DbUpdateException, so it must be matched first.
        DbUpdateConcurrencyException => Error(409, Messages.ConcurrencyConflict),
        DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } => Error(409, Messages.Duplicate),
        DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation } } => Error(409, Messages.InUse),
        _ => Error(500, Messages.Internal),
    };

    public static string TitleFor(int status) => status switch
    {
        400 => "ข้อมูลไม่ถูกต้อง",
        401 => "ยังไม่ได้เข้าสู่ระบบ",
        403 => "ไม่มีสิทธิ์",
        404 => "ไม่พบข้อมูล",
        409 => "ไม่สามารถดำเนินการได้",
        413 => "ไฟล์ใหญ่เกินกำหนด",
        429 => "เรียกใช้งานบ่อยเกินไป",
        503 => "ระบบไม่พร้อมใช้งาน",
        _ when status >= 500 => "เกิดข้อผิดพลาดภายในระบบ",
        _ => "เกิดข้อผิดพลาด",
    };

    private static MappedError Error(int status, string detail, IDictionary<string, string[]>? errors = null) =>
        new(status, TitleFor(status), detail, errors);
}
