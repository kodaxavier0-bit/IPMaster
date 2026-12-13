using IPMaster.Protocol;
using IPMaster.Web.Core;
using Microsoft.EntityFrameworkCore;

namespace IPMaster.Web.Services;

/// <summary>Traite une requête TCP JSON et construit la réponse. Utilise un scope DI par requête.</summary>
public sealed class TcpCommandProcessor
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly NetworkInfoService _info;
    private readonly NetworkOptions _options;

    public TcpCommandProcessor(IServiceScopeFactory scopeFactory, NetworkInfoService info, NetworkOptions options)
    {
        _scopeFactory = scopeFactory;
        _info = info;
        _options = options;
    }

    public async Task<NetResponse> ExecuteAsync(NetRequest request, string remote, CancellationToken cancellationToken = default)
    {
        var command = (request.Type ?? "").Trim().ToUpperInvariant();

        if (!string.IsNullOrWhiteSpace(_options.AccessKey) &&
            !string.Equals(request.AccessKey, _options.AccessKey, StringComparison.Ordinal))
        {
            _info.Log("refus", $"Commande {command} refusée pour {remote} (clé d'accès invalide)");
            return NetResponse.Fail("Accès refusé : clé d'accès invalide.");
        }

        using var scope = _scopeFactory.CreateScope();
        var projects = scope.ServiceProvider.GetRequiredService<ProjectService>();
        var activity = scope.ServiceProvider.GetRequiredService<ActivityService>();

        try
        {
            switch (command)
            {
                case NetCommands.Ping:
                    return NetResponse.Success(new
                    {
                        pong = true,
                        server = _info.MachineName,
                        httpPort = _options.HttpPort,
                        tcpPort = _options.TcpPort,
                        connectedClients = _info.ConnectedClients
                    }, "PONG – le serveur IP MASTER répond.");

                case NetCommands.Help:
                    return NetResponse.Success(new
                    {
                        commands = NetCommands.All.Select(c => new
                        {
                            name = c,
                            description = NetCommands.Describe(c)
                        })
                    });

                case NetCommands.Info:
                    return NetResponse.Success(_info.Snapshot());

                case NetCommands.Stats:
                    return NetResponse.Success(await projects.StatsAsync());

                case NetCommands.Calc:
                {
                    var maskOrPrefix = !string.IsNullOrWhiteSpace(request.Mask)
                        ? request.Mask
                        : request.Prefix?.ToString();

                    if (!IpCalculator.TryCalculate(request.Ip, maskOrPrefix, out var result, out var error))
                        return NetResponse.Fail(error ?? "Calcul impossible.");

                    await activity.LogAsync($"Calcul distant {result!.Network}/{result.Prefix} demandé par {remote}");
                    return NetResponse.Success(result);
                }

                case NetCommands.Projects:
                {
                    var list = await projects.ListOverviewAsync();
                    return NetResponse.Success(new { count = list.Count, projects = list });
                }

                case NetCommands.Subnets:
                {
                    if (request.ProjectId is null or <= 0)
                        return NetResponse.Fail("Champ projectId obligatoire pour la commande SUBNETS.");

                    var project = await projects.GetFullAsync(request.ProjectId.Value);
                    if (project == null) return NetResponse.Fail($"Projet {request.ProjectId} introuvable.");

                    var data = project.Subnets
                        .OrderBy(s => s.NetworkAddress)
                        .Select(s => new
                        {
                            s.Id,
                            s.Name,
                            s.NetworkAddress,
                            s.Prefix,
                            s.Netmask,
                            s.Broadcast,
                            s.HostsRequired
                        });

                    return NetResponse.Success(new { projectId = project.Id, project = project.Name, subnets = data });
                }

                case NetCommands.Devices:
                {
                    if (request.ProjectId is null or <= 0)
                        return NetResponse.Fail("Champ projectId obligatoire pour la commande DEVICES.");

                    var project = await projects.GetFullAsync(request.ProjectId.Value);
                    if (project == null) return NetResponse.Fail($"Projet {request.ProjectId} introuvable.");

                    var data = project.Devices
                        .OrderBy(d => d.IpAddress)
                        .Select(d => new
                        {
                            d.Id,
                            d.Name,
                            d.IpAddress,
                            d.MacAddress,
                            d.DeviceType,
                            d.Department,
                            d.Location,
                            d.Status,
                            subnet = project.Subnets.FirstOrDefault(s => s.Id == d.SubnetId)?.Name
                        });

                    return NetResponse.Success(new { projectId = project.Id, project = project.Name, devices = data });
                }

                default:
                    return NetResponse.Fail($"Commande inconnue « {request.Type} ». Tapez HELP pour la liste des commandes.");
            }
        }
        catch (DbUpdateException)
        {
            return NetResponse.Fail("Erreur de base de données : l'opération n'a pas pu être enregistrée.");
        }
        catch (Exception ex)
        {
            _info.Log("erreur", $"Erreur pendant la commande {command} : {ex.Message}");
            return NetResponse.Fail("Erreur interne du serveur : " + ex.Message);
        }
    }
}
