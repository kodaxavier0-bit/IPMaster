using IPMaster.Web.Database;
using IPMaster.Web.Services;

namespace IPMaster.Web.Api;

public sealed record CalcApiRequest(string? Ip, int? Prefix, string? Mask);

public sealed record LoginApiRequest(string? Email, string? Password);

public sealed record ChangePasswordApiRequest(string? CurrentPassword, string? NewPassword);

public sealed record CreateProjectApiRequest(
    string? Name,
    string? Description,
    string? MainNetwork,
    string? Mode = null,
    string? Status = null);

public sealed record UserDto(
    int Id,
    string Email,
    string DisplayName,
    string GlobalRole,
    bool IsActive,
    bool MustChangePassword,
    DateTime CreatedAt,
    DateTime? LastLoginAt);

public sealed record AuditDto(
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

public sealed record JournalDto(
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

public sealed record SubnetDto(
    int Id,
    string Name,
    string NetworkAddress,
    int Prefix,
    string Netmask,
    string Broadcast,
    long HostsRequired,
    string? Source = null,
    string? Provenance = null,
    bool IsArchived = false);

public sealed record DeviceDto(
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
    string DataStatus = "COMPLET",
    string Provenance = "DECLARED",
    string? AssetTag = null,
    DateTime? LastVerifiedAt = null,
    bool IsArchived = false);

public sealed record CalculationDto(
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

public sealed record ProjectDetailsDto(
    int Id,
    string Name,
    string? Description,
    string? MainNetwork,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    List<SubnetDto> Subnets,
    List<DeviceDto> Devices,
    List<CalculationDto> Calculations,
    string? Mode = null,
    string? Status = null,
    int Version = 1,
    string? OwnerName = null);

public static class ApiMapper
{
    public static SubnetDto ToDto(this Subnet s) =>
        new(s.Id, s.Name, s.NetworkAddress, s.Prefix, s.Netmask, s.Broadcast, s.HostsRequired,
            s.Source, s.Provenance, s.IsArchived);

    public static DeviceDto ToDto(this Device d, Project project) =>
        new(d.Id, d.Name, d.IpAddress, d.MacAddress, d.DeviceType, d.Department, d.SubnetId,
            project.Subnets.FirstOrDefault(s => s.Id == d.SubnetId)?.Name,
            d.Location, d.Status, d.Description,
            d.DataStatus, d.Provenance, d.AssetTag, d.LastVerifiedAt, d.IsArchived);

    public static CalculationDto ToDto(this SavedCalculation c) =>
        new(c.Id, c.InputAddress, c.Prefix, c.Mask, c.Network, c.Broadcast,
            c.FirstUsable, c.LastUsable, c.TotalAddresses, c.UsableHosts, c.CreatedAt);

    public static ProjectDetailsDto ToDetailsDto(this Project p) => new(
        p.Id,
        p.Name,
        p.Description,
        p.MainNetwork,
        p.CreatedAt,
        p.UpdatedAt,
        p.Subnets.OrderBy(s => s.Name).Select(ToDto).ToList(),
        p.Devices.OrderBy(d => d.Name).Select(d => d.ToDto(p)).ToList(),
        p.Calculations.OrderByDescending(c => c.CreatedAt).Select(ToDto).ToList(),
        p.Mode,
        p.Status,
        p.Version,
        p.Owner?.DisplayName);

    public static UserDto ToDto(this User u) => new(
        u.Id, u.Email, u.DisplayName, u.GlobalRole, u.IsActive,
        u.MustChangePassword, u.CreatedAt, u.LastLoginAt);

    public static AuditDto ToDto(this AuditLogEntry a) => new(
        a.Id, a.CreatedAt, a.Action, a.Details, a.IpAddress,
        a.UserId, a.User?.DisplayName, a.User?.Email,
        a.ProjectId, a.Project?.Name);

    public static JournalDto ToDto(this WorkJournalEntry w) => new(
        w.Id, w.CreatedAt, w.Category, w.Source, w.Status, w.Title,
        w.Description, w.SessionLabel, w.User?.DisplayName,
        w.BeforeState, w.AfterState);

    public static object ToInfoDto(NetworkInfoService info, NetworkOptions options) => new
    {
        application = info.ApplicationName,
        version = info.Version,
        machineName = info.MachineName,
        operatingSystem = info.OperatingSystem,
        httpPort = options.HttpPort,
        tcpPort = options.TcpPort,
        localAddresses = info.LocalAddresses,
        httpUrl = info.HttpUrl,
        startedAt = info.StartedAt,
        connectedClients = info.ConnectedClients,
        tcpRunning = info.TcpRunning,
        api = "/api",
        commands = IPMaster.Protocol.NetCommands.All
    };
}
