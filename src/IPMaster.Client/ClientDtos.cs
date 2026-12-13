namespace IPMaster.Client;

// Copies légères des objets renvoyés par le serveur (le client ne référence pas le Web).
public sealed record StatsDto(int Projects, int Subnets, int Devices, int DistinctIps);

public sealed record ProjectDto(
    int Id, string Name, string? Description, string? MainNetwork,
    int SubnetCount, int DeviceCount, DateTime CreatedAt, DateTime UpdatedAt);

public sealed record ProjectsPayload(int Count, List<ProjectDto> Projects);

public sealed record SubnetDto(
    int Id, string Name, string NetworkAddress, int Prefix, string Netmask,
    string Broadcast, long HostsRequired);

public sealed record SubnetsPayload(int ProjectId, string Project, List<SubnetDto> Subnets);

public sealed record DeviceDto(
    int Id, string Name, string IpAddress, string? MacAddress, string DeviceType,
    string? Department, string? Location, string Status, string? Subnet);

public sealed record DevicesPayload(int ProjectId, string Project, List<DeviceDto> Devices);

public sealed record CalcResultDto(
    string InputAddress, int Prefix, string Mask, string Network, string Broadcast,
    string FirstUsable, string LastUsable, long TotalAddresses, long UsableHosts, string Note);
