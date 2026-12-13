using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using IPMaster.Protocol;

namespace IPMaster.Web.Services;

/// <summary>État du serveur réseau, adresses LAN, clients connectés et journal des événements.</summary>
public sealed class NetworkInfoService
{
    private const int MaxEvents = 80;
    private readonly ConcurrentDictionary<string, ClientSession> _clients = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<NetworkEventDto> _events = new();
    private int _nextClientId;
    private volatile bool _tcpRunning;
    private volatile string? _lastError;

    public NetworkInfoService(NetworkOptions options) => Options = options;

    public NetworkOptions Options { get; }
    public DateTime StartedAt { get; } = DateTime.Now;
    public string ApplicationName => "IP MASTER";
    public string Version => "2.0";
    public string MachineName => Environment.MachineName;
    public string OperatingSystem => RuntimeInformation.OSDescription;

    public bool TcpRunning
    {
        get => _tcpRunning;
        set => _tcpRunning = value;
    }

    public string? LastError
    {
        get => _lastError;
        set => _lastError = value;
    }

    public int ConnectedClients => _clients.Count;
    public IReadOnlyList<ClientSession> Clients => _clients.Values.OrderBy(c => c.Since).ToList();

    /// <summary>
    /// Adresses IPv4 locales (hors loopback), utilisables par un autre poste du réseau.
    /// Les cartes physiques connectées (Wi-Fi / Ethernet) sont classées en premier pour que
    /// <see cref="PrimaryAddress"/> donne l'adresse réellement utilisable par un téléphone.
    /// </summary>
    public IReadOnlyList<string> LocalAddresses
    {
        get
        {
            var candidates = new List<(string Ip, int Score)>();
            try
            {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;

                    var properties = nic.GetIPProperties();
                    var hasGateway = properties.GatewayAddresses.Any(g =>
                        g.Address.AddressFamily == AddressFamily.InterNetwork &&
                        !g.Address.Equals(IPAddress.Any));

                    var typeScore = nic.NetworkInterfaceType is
                        NetworkInterfaceType.Ethernet or
                        NetworkInterfaceType.GigabitEthernet or
                        NetworkInterfaceType.Wireless80211 ? 20 : 0;
                    var virtualScore = IsVirtualAdapter(nic) ? -60 : 0;

                    foreach (var address in properties.UnicastAddresses)
                    {
                        if (address.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        if (IPAddress.IsLoopback(address.Address)) continue;

                        var ip = address.Address.ToString();

                        // 169.254.x.x = adresse APIPA : la carte n'a pas reçu d'adresse du routeur.
                        if (ip.StartsWith("169.254.", StringComparison.Ordinal)) continue;
                        if (candidates.Any(c => c.Ip == ip)) continue;

                        var score = typeScore + virtualScore + (hasGateway ? 30 : 0) + PrivateRangeScore(ip);
                        candidates.Add((ip, score));
                    }
                }
            }
            catch
            {
                // La détection réseau ne doit jamais empêcher l'application de démarrer.
            }

            var list = candidates
                .OrderByDescending(c => c.Score)
                .ThenBy(c => c.Ip, StringComparer.Ordinal)
                .Select(c => c.Ip)
                .ToList();

            if (list.Count == 0) list.Add("127.0.0.1");
            return list;
        }
    }

    private static int PrivateRangeScore(string ip)
    {
        if (ip.StartsWith("192.168.", StringComparison.Ordinal)) return 20;
        if (ip.StartsWith("10.", StringComparison.Ordinal)) return 18;

        var parts = ip.Split('.');
        if (parts.Length == 4 && parts[0] == "172" && int.TryParse(parts[1], out var second) &&
            second is >= 16 and <= 31)
        {
            return 16;
        }

        return 0;
    }

    private static bool IsVirtualAdapter(NetworkInterface nic)
    {
        var text = $"{nic.Name} {nic.Description}".ToLowerInvariant();
        return text.Contains("virtual", StringComparison.Ordinal)
            || text.Contains("vmware", StringComparison.Ordinal)
            || text.Contains("virtualbox", StringComparison.Ordinal)
            || text.Contains("hyper-v", StringComparison.Ordinal)
            || text.Contains("vethernet", StringComparison.Ordinal)
            || text.Contains("wsl", StringComparison.Ordinal)
            || text.Contains("docker", StringComparison.Ordinal)
            || text.Contains("tailscale", StringComparison.Ordinal)
            || text.Contains("zerotier", StringComparison.Ordinal)
            || text.Contains("vpn", StringComparison.Ordinal)
            || text.Contains("tap-", StringComparison.Ordinal)
            || text.Contains("tun", StringComparison.Ordinal);
    }

    public string PrimaryAddress => LocalAddresses[0];

    public string HttpUrl => $"http://{PrimaryAddress}:{Options.HttpPort}";

    public string RegisterClient(string remote)
    {
        var id = $"C{Interlocked.Increment(ref _nextClientId):D3}";
        _clients[id] = new ClientSession(id, remote, DateTime.Now);
        Log("connexion", $"Client {id} connecté depuis {remote}");
        return id;
    }

    public void UnregisterClient(string id)
    {
        if (_clients.TryRemove(id, out var session))
            Log("deconnexion", $"Client {id} déconnecté ({session.Remote})");
    }

    public void Log(string kind, string message)
    {
        _events.Enqueue(new NetworkEventDto(DateTime.Now, kind, message));
        while (_events.Count > MaxEvents && _events.TryDequeue(out _)) { }
    }

    public IReadOnlyList<NetworkEventDto> RecentEvents =>
        _events.ToArray().Reverse().Take(25).ToList();

    public ServerInfoDto Snapshot() => new(
        ApplicationName,
        Version,
        MachineName,
        OperatingSystem,
        HttpUrl,
        Options.HttpPort,
        Options.TcpPort,
        LocalAddresses,
        StartedAt,
        ConnectedClients,
        TcpRunning);
}

public sealed record ClientSession(string Id, string Remote, DateTime Since);
