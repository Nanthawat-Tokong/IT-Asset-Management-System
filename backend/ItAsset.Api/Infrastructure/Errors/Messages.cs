namespace ItAsset.Api.Infrastructure.Errors;

/// <summary>Standard user-facing messages (ProblemDetails.detail). Tests assert against these.</summary>
public static class Messages
{
    public const string InvalidCredentials = "ชื่อผู้ใช้หรือรหัสผ่านไม่ถูกต้อง";
    public const string AccountLocked = "บัญชีถูกล็อกชั่วคราว กรุณาลองใหม่ภายหลัง";
    public const string DirectoryPasswordElsewhere = "บัญชีนี้ใช้รหัสผ่านขององค์กร กรุณาเปลี่ยนหรือรีเซ็ตรหัสผ่านที่ระบบบัญชีขององค์กร";
    public const string Unauthenticated = "กรุณาเข้าสู่ระบบ";
    public const string Forbidden = "คุณไม่มีสิทธิ์ดำเนินการนี้";
    public const string PasswordChangeRequired = "กรุณาเปลี่ยนรหัสผ่านก่อนใช้งาน";
    public const string NotFound = "ไม่พบข้อมูล";
    public const string ValidationFailed = "ข้อมูลไม่ถูกต้อง";
    public const string ConcurrencyConflict = "ข้อมูลถูกแก้ไขโดยผู้อื่น กรุณาโหลดใหม่";
    public const string Duplicate = "ข้อมูลซ้ำกับที่มีอยู่แล้ว";
    public const string InUse = "ข้อมูลนี้ถูกใช้งานอยู่ ไม่สามารถลบได้ (ให้ปิดใช้งานแทน)";
    public const string RateLimited = "เข้าสู่ระบบบ่อยเกินไป กรุณารอสักครู่";
    public const string Internal = "เกิดข้อผิดพลาดภายในระบบ กรุณาติดต่อผู้ดูแลระบบพร้อมรหัสอ้างอิง";
    public const string AssetDisposedLocked = "ทรัพย์สินถูกจำหน่ายแล้ว ไม่สามารถแก้ไขได้";
    public const string CannotChangeSelf = "ไม่สามารถเปลี่ยนบทบาทหรือปิดใช้งานบัญชีของตนเองได้";
    public const string ChristianYearRequired = "กรุณาระบุปีเป็น ค.ศ. เช่น 2025";
    public const string InvalidAssetState = "สถานะของทรัพย์สินไม่อนุญาตให้ทำรายการนี้";
    public const string InvalidRequestState = "สถานะของรายการนี้ไม่อนุญาตให้ทำรายการนี้";
    public const string HolderRequired = "กรุณาเลือกผู้ถือ";
    public const string NothingChanged = "ไม่มีการเปลี่ยนแปลง";
    public const string AssetNotAvailable = "ทรัพย์สินที่เลือกไม่พร้อมให้ยืม (ต้องเป็นสถานะสำรองและตรงประเภทที่ขอ)";
    public const string TargetNotFound = "ไม่พบข้อมูลที่เลือกหรือถูกปิดใช้งาน";
    public const string NotInWarranty = "ทรัพย์สินนี้อยู่นอกระยะประกัน ไม่สามารถส่งผู้ขายได้";
    public const string DisposalDateBeforePurchase = "วันที่จำหน่ายต้องไม่ก่อนวันที่ซื้อ";
    public const string DisposalDateInFuture = "วันที่จำหน่ายต้องไม่เกินวันนี้";
    public const string AssetOnLoan = "ทรัพย์สินอยู่ระหว่างการยืม ให้รับคืนตามคำขอยืมก่อน";
    public const string LoanClosedByDisposal = "ปิดคำขอเนื่องจากทรัพย์สินถูกจำหน่าย";
    public const string ReportServiceUnavailable = "ระบบรายงานไม่พร้อมใช้งาน";
    public const string ReportParamRequired = "กรุณาระบุค่านี้";
    public const string ReportParamInvalid = "ค่าไม่ถูกต้อง";
    public const string ReportDateRange = "วันที่สิ้นสุดต้องไม่ก่อนวันที่เริ่มต้น";
    public const string ReportFormatInvalid = "รูปแบบไฟล์ไม่ถูกต้องหรือรายงานนี้ไม่รองรับ";
    public const string StockCountAlreadyOpen = "มีรอบตรวจนับที่เปิดอยู่แล้ว กรุณาปิดรอบนั้นก่อนเปิดรอบใหม่";
    public const string StockCountClosed = "รอบตรวจนับนี้ปิดแล้ว ไม่สามารถแก้ไขได้";
    public const string StockCountNameRequired = "กรุณาระบุชื่อรอบตรวจนับ";
    public const string ScanLocationRequired = "กรุณาเลือกสถานที่ที่กำลังตรวจ";
}
