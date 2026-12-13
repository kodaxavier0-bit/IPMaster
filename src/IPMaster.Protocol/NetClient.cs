using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace IPMaster.Protocol;

/// <summary>
/// Petit client TCP réutilisable : connexion à un serveur IP MASTER, envoi d'une requête
/// JSON sur une ligne et lecture de la réponse JSON. Utilisé par l'application console
/// et par la page « Réseau » (test local du port TCP).
/// </summary>
public sealed class NetClient : IAsyncDisposable
{
    private readonly TcpClient _tcp;
    private readonly StreamReader _reader;
    private readonly StreamWriter _writer;

    private NetClient(TcpClient tcp)
    {
        _tcp = tcp;
        var stream = tcp.GetStream();
        _reader = new StreamReader(stream, new UTF8Encoding(false), false, 8192, leaveOpen: true);
        _writer = new StreamWriter(stream, new UTF8Encoding(false), 8192, leaveOpen: true) { AutoFlush = true };
    }

    public string EndPoint => _tcp.Client.RemoteEndPoint?.ToString() ?? "?";

    public static async Task<NetClient> ConnectAsync(
        string host, int port, int timeoutMs = 6000, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(host))
            throw new ArgumentException("L'adresse du serveur est obligatoire.", nameof(host));
        if (port is < 1 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(port), "Le port doit être compris entre 1 et 65535.");

        var tcp = new TcpClient { NoDelay = true };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(timeoutMs);

        try
        {
            await tcp.ConnectAsync(host.Trim(), port, timeout.Token).ConfigureAwait(false);
            return new NetClient(tcp);
        }
        catch
        {
            tcp.Dispose();
            throw;
        }
    }

    public async Task<NetResponse> SendAsync(NetRequest request, CancellationToken cancellationToken = default)
    {
        var json = JsonSerializer.Serialize(request, ProtocolJson.Options);
        await _writer.WriteLineAsync(json.AsMemory(), cancellationToken).ConfigureAwait(false);

        var line = await _reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (line is null)
            throw new IOException("Le serveur a fermé la connexion sans répondre.");

        return JsonSerializer.Deserialize<NetResponse>(line, ProtocolJson.Options)
               ?? throw new InvalidDataException("Réponse JSON invalide.");
    }

    public Task<NetResponse> PingAsync(CancellationToken cancellationToken = default) =>
        SendAsync(new NetRequest { Type = NetCommands.Ping }, cancellationToken);

    public ValueTask DisposeAsync()
    {
        try { _writer.Dispose(); } catch { /* ignore */ }
        try { _reader.Dispose(); } catch { /* ignore */ }
        _tcp.Dispose();
        return ValueTask.CompletedTask;
    }
}
