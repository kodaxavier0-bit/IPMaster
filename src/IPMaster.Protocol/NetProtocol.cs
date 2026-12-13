using System.Text.Json;
using System.Text.Json.Serialization;

namespace IPMaster.Protocol;

/// <summary>Commandes du protocole TCP texte (une requête JSON par ligne, une réponse JSON par ligne).</summary>
public static class NetCommands
{
    public const string Ping = "PING";
    public const string Help = "HELP";
    public const string Info = "INFO";
    public const string Stats = "STATS";
    public const string Calc = "CALC";
    public const string Projects = "PROJECTS";
    public const string Subnets = "SUBNETS";
    public const string Devices = "DEVICES";

    public static readonly string[] All =
    {
        Ping, Help, Info, Stats, Calc, Projects, Subnets, Devices
    };

    public static string Describe(string command) => command.ToUpperInvariant() switch
    {
        Ping => "PING : vérifie que le serveur répond.",
        Help => "HELP : affiche la liste des commandes.",
        Info => "INFO : informations du serveur (machine, ports, adresses réseau).",
        Stats => "STATS : compteurs du tableau de bord.",
        Calc => "CALC : calcul IPv4. Champs : ip, prefix (ou mask).",
        Projects => "PROJECTS : liste des projets enregistrés.",
        Subnets => "SUBNETS : sous-réseaux d'un projet. Champ : projectId.",
        Devices => "DEVICES : équipements d'un projet. Champ : projectId.",
        _ => $"Commande inconnue : {command}."
    };
}

/// <summary>Requête envoyée par le client au serveur TCP.</summary>
public sealed class NetRequest
{
    /// <summary>Commande à exécuter (PING, INFO, STATS, CALC, PROJECTS, SUBNETS, DEVICES).</summary>
    public string Type { get; set; } = NetCommands.Ping;

    /// <summary>Adresse IPv4 pour la commande CALC.</summary>
    public string? Ip { get; set; }

    /// <summary>Préfixe CIDR (0 à 32) pour la commande CALC.</summary>
    public int? Prefix { get; set; }

    /// <summary>Masque de sous-réseau (autre possibilité pour CALC).</summary>
    public string? Mask { get; set; }

    /// <summary>Identifiant du projet pour SUBNETS et DEVICES.</summary>
    public int? ProjectId { get; set; }

    /// <summary>Clé d'accès facultative (Network:AccessKey côté serveur).</summary>
    public string? AccessKey { get; set; }
}

/// <summary>Réponse du serveur TCP. <see cref="Data"/> contient la charge utile JSON.</summary>
public sealed class NetResponse
{
    public bool Ok { get; set; }
    public string? Command { get; set; }
    public string? Error { get; set; }
    public string? Message { get; set; }
    public DateTime ServerTime { get; set; } = DateTime.Now;
    public JsonElement? Data { get; set; }

    public static NetResponse Success(object? data = null, string? message = null) => new()
    {
        Ok = true,
        Message = message,
        Data = data is null ? null : JsonSerializer.SerializeToElement(data, ProtocolJson.Options),
        ServerTime = DateTime.Now
    };

    public static NetResponse Fail(string error) => new()
    {
        Ok = false,
        Error = error,
        ServerTime = DateTime.Now
    };

    /// <summary>Désérialise la charge utile vers un type connu.</summary>
    public T? ReadData<T>() => Data is null ? default : Data.Value.Deserialize<T>(ProtocolJson.Options);
}

/// <summary>Options JSON partagées par le serveur et le client.</summary>
public static class ProtocolJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
}

/// <summary>Objets d'information renvoyés par la commande INFO.</summary>
public sealed record ServerInfoDto(
    string Application,
    string Version,
    string MachineName,
    string OperatingSystem,
    string HttpUrl,
    int HttpPort,
    int TcpPort,
    IReadOnlyList<string> LocalAddresses,
    DateTime StartedAt,
    int ConnectedClients,
    bool TcpRunning);

public sealed record NetworkEventDto(DateTime At, string Kind, string Message);
