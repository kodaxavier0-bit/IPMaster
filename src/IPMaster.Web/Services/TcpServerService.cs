using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using IPMaster.Protocol;

namespace IPMaster.Web.Services;

/// <summary>
/// Serveur TCP de IP MASTER. Écoute sur 0.0.0.0:9000 (port configurable) et échange
/// des requêtes/réponses JSON ligne par ligne avec les clients C# (autre PC, téléphone, etc.).
/// </summary>
public sealed class TcpServerService : BackgroundService
{
    private const int MaxLineLength = 16 * 1024;
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(30);

    private readonly TcpCommandProcessor _processor;
    private readonly NetworkInfoService _info;
    private readonly NetworkOptions _options;
    private readonly ILogger<TcpServerService> _logger;
    private readonly SemaphoreSlim _slots;
    private readonly ConcurrentDictionary<string, Task> _clients = new();

    public TcpServerService(
        TcpCommandProcessor processor,
        NetworkInfoService info,
        NetworkOptions options,
        ILogger<TcpServerService> logger)
    {
        _processor = processor;
        _info = info;
        _options = options;
        _logger = logger;
        _slots = new SemaphoreSlim(Math.Max(1, options.MaxClients));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.TcpEnabled)
        {
            _info.TcpRunning = false;
            _info.Log("info", "Serveur TCP désactivé par la configuration.");
            return;
        }

        TcpListener listener;
        try
        {
            listener = new TcpListener(IPAddress.Any, _options.TcpPort);
            listener.Start();
            _info.TcpRunning = true;
            _info.LastError = null;
            _info.Log("ok", $"Serveur TCP en écoute sur 0.0.0.0:{_options.TcpPort}");
            _logger.LogInformation("Serveur TCP IP MASTER démarré sur le port {Port}", _options.TcpPort);
        }
        catch (Exception ex)
        {
            _info.TcpRunning = false;
            _info.LastError = ex.Message;
            _info.Log("erreur", $"Impossible d'ouvrir le port TCP {_options.TcpPort} : {ex.Message}");
            _logger.LogError(ex, "Impossible de démarrer le serveur TCP sur le port {Port}", _options.TcpPort);
            return; // L'interface web continue de fonctionner.
        }

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await listener.AcceptTcpClientAsync(stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (SocketException ex) when (stoppingToken.IsCancellationRequested)
                {
                    _logger.LogDebug(ex, "Écoute TCP interrompue.");
                    break;
                }

                if (!_slots.Wait(0))
                {
                    _ = RejectAsync(client, "Serveur complet : nombre maximal de clients simultanés atteint.");
                    continue;
                }

                var task = HandleClientAsync(client, stoppingToken);
                var key = Guid.NewGuid().ToString("N");
                _clients[key] = task;
                _ = task.ContinueWith(t =>
                {
                    _clients.TryRemove(key, out _);
                    _slots.Release();
                }, TaskScheduler.Default);
            }
        }
        catch (Exception ex)
        {
            _info.LastError = ex.Message;
            _info.Log("erreur", $"Le serveur TCP s'est arrêté : {ex.Message}");
            _logger.LogError(ex, "Arrêt inattendu du serveur TCP");
        }
        finally
        {
            try { listener.Stop(); } catch { /* ignore */ }
            _info.TcpRunning = false;
            _info.Log("info", "Serveur TCP arrêté.");
            _logger.LogInformation("Serveur TCP IP MASTER arrêté.");
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken stoppingToken)
    {
        var remote = client.Client.RemoteEndPoint?.ToString() ?? "inconnu";
        var clientId = _info.RegisterClient(remote);
        _logger.LogInformation("Client TCP {ClientId} connecté depuis {Remote}", clientId, remote);

        using var idle = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        idle.CancelAfter(IdleTimeout);

        try
        {
            client.NoDelay = true;
            using var stream = client.GetStream();
            using var reader = new StreamReader(stream, new UTF8Encoding(false), false, 8192, leaveOpen: true);
            using var writer = new StreamWriter(stream, new UTF8Encoding(false), 8192, leaveOpen: true)
            {
                AutoFlush = true
            };

            while (!idle.IsCancellationRequested)
            {
                string? line;
                try
                {
                    line = await reader.ReadLineAsync(idle.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                if (line is null) break;
                if (line.Length == 0) continue;

                if (line.Length > MaxLineLength)
                {
                    await WriteAsync(writer, NetResponse.Fail("Requête trop longue (limite : 16 Ko).")).ConfigureAwait(false);
                    break;
                }

                NetResponse response;
                NetRequest? request = null;
                try
                {
                    request = JsonSerializer.Deserialize<NetRequest>(line, ProtocolJson.Options);
                    if (request == null)
                    {
                        response = NetResponse.Fail("Requête JSON vide ou invalide.");
                    }
                    else
                    {
                        response = await _processor.ExecuteAsync(request, remote, idle.Token).ConfigureAwait(false);
                        response.Command = request.Type?.ToUpperInvariant();
                        _info.Log("requete", $"{clientId} · {request.Type?.ToUpperInvariant()} depuis {remote}");
                    }
                }
                catch (JsonException)
                {
                    response = NetResponse.Fail("JSON invalide : envoyez une requête sous la forme {\"type\":\"PING\"}.");
                }

                await WriteAsync(writer, response).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
        {
            _logger.LogDebug(ex, "Connexion TCP {ClientId} interrompue", clientId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Erreur sur la connexion TCP {ClientId}", clientId);
        }
        finally
        {
            _info.UnregisterClient(clientId);
            try { client.Dispose(); } catch { /* ignore */ }
        }
    }

    private static async Task WriteAsync(StreamWriter writer, NetResponse response)
    {
        var json = JsonSerializer.Serialize(response, ProtocolJson.Options);
        await writer.WriteLineAsync(json.AsMemory()).ConfigureAwait(false);
    }

    private static async Task RejectAsync(TcpClient client, string message)
    {
        try
        {
            using (client)
            using (var stream = client.GetStream())
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true })
            {
                await WriteAsync(writer, NetResponse.Fail(message)).ConfigureAwait(false);
            }
        }
        catch
        {
            // Le client s'est peut-être déjà déconnecté.
        }
    }
}
