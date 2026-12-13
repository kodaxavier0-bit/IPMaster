namespace IPMaster.Desktop;

public sealed record UserInfo(
    int Id,
    string Email,
    string DisplayName,
    string GlobalRole,
    bool IsActive,
    bool MustChangePassword,
    DateTime CreatedAt,
    DateTime? LastLoginAt);

public sealed record StatsInfo(int Projects, int Subnets, int Devices, int DistinctIps);

public sealed record ProjectInfo(
    int Id,
    string Name,
    string? Description,
    string? MainNetwork,
    int SubnetCount,
    int DeviceCount,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    string? Mode,
    string? Status,
    int Version,
    string? OwnerName);

public sealed record ProjectDetails(
    int Id,
    string Name,
    string? Description,
    string? MainNetwork,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    List<SubnetInfo> Subnets,
    List<DeviceInfo> Devices,
    List<CalculationInfo> Calculations,
    string? Mode,
    string? Status,
    int Version,
    string? OwnerName);

public sealed record SubnetInfo(
    int Id,
    string Name,
    string NetworkAddress,
    int Prefix,
    string Netmask,
    string Broadcast,
    long HostsRequired,
    string? Source,
    string? Provenance,
    bool IsArchived);

public sealed record DeviceInfo(
    int Id,
    string Name,
    string IpAddress,
    string? MacAddress,
    string DeviceType,
    string? Department,
    int? SubnetId,
    string? SubnetName,
    string? Location,
    string Status,
    string? Description,
    string DataStatus,
    string Provenance,
    string? AssetTag,
    DateTime? LastVerifiedAt,
    bool IsArchived);

public sealed record CalculationInfo(
    int Id,
    string InputAddress,
    int Prefix,
    string Mask,
    string Network,
    string Broadcast,
    string FirstUsable,
    string LastUsable,
    long TotalAddresses,
    long UsableHosts,
    DateTime CreatedAt);

public sealed record AuditInfo(
    int Id,
    DateTime CreatedAt,
    string Action,
    string? Details,
    string? IpAddress,
    int? UserId,
    string? UserName,
    string? UserEmail,
    int? ProjectId,
    string? ProjectName);

public sealed record JournalInfo(
    int Id,
    DateTime CreatedAt,
    string Category,
    string Source,
    string Status,
    string Title,
    string? Description,
    string? SessionLabel,
    string? UserName,
    string? BeforeState,
    string? AfterState);

public sealed record LoginResponse(UserInfo? User);
public sealed record MeResponse(UserInfo? User);
public sealed record ProjectsResponse(List<ProjectInfo> Projects);
public sealed record UsersResponse(List<UserInfo> Users);
public sealed record AuditResponse(List<AuditInfo> Entries);
public sealed record JournalResponse(List<JournalInfo> Entries);
public sealed record CreateProjectResponse(int Id);

public sealed class ApiException : Exception
{
    public ApiException(string message) : base(message) { }
}
