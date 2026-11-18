namespace ItAsset.Api.Modules.MasterData.Locations;

public sealed record LocationDto(Guid Id, string Code, string Name, string? Building, string? Floor, string? Room, bool IsActive);

public sealed record SaveLocationRequest(string Code, string Name, string? Building, string? Floor, string? Room, bool IsActive);
