namespace IPMaster.Web.Services;

/// <summary>Paramètres réseau du serveur IP MASTER (section « Network » de appsettings.json).</summary>
public sealed class NetworkOptions
{
    /// <summary>Port HTTP/HTTPS de l'interface web et de l'API REST.</summary>
    public int HttpPort { get; set; } = 5080;

    /// <summary>Port du serveur TCP utilisé par l'application cliente C#.</summary>
    public int TcpPort { get; set; } = 9000;

    /// <summary>Clé facultative : si renseignée, les clients TCP doivent la fournir.</summary>
    public string AccessKey { get; set; } = "";

    /// <summary>
    /// Clé facultative pour l'API REST de données (en-tête X-Api-Key ou paramètre apiKey).
    /// Si vide, la clé TCP <see cref="AccessKey"/> sert de repli. Sans clé, seule la
    /// session web authentifiée donne accès aux données.
    /// </summary>
    public string ApiKey { get; set; } = "";

    /// <summary>Nombre maximal de clients TCP simultanés.</summary>
    public int MaxClients { get; set; } = 32;

    /// <summary>Active ou désactive l'écoute TCP.</summary>
    public bool TcpEnabled { get; set; } = true;
}
