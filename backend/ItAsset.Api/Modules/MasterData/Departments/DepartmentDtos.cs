namespace ItAsset.Api.Modules.MasterData.Departments;

public sealed record DepartmentDto(Guid Id, string Code, string Name, bool IsActive);

public sealed record SaveDepartmentRequest(string Code, string Name, bool IsActive);
