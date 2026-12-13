using IPMaster.Protocol;
using IPMaster.Web.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace IPMaster.Web.Pages;

/// <summary>
/// Page d'aide à la connexion d'un téléphone ou d'un second poste : elle rappelle
/// l'adresse du serveur courant et permet de tester une autre adresse IP + port.
/// </summary>
public class ConnexionModel : PageModel
{
    private readonly NetworkInfoService _info;
    private readonly NetworkOptions _options;

    public ConnexionModel(NetworkInfoService info, NetworkOptions options)
    {
        _info = info;
        _options = options;
    }

    public ServerInfoDto Info { get; private set; } = null!;
    public NetworkOptions Options => _options;
    public string CurrentHost { get; private set; } = "127.0.0.1";

    /// <summary>Adresse LAN affichée dans les exemples de connexion.</summary>
    public string PrimaryAddress => Info.LocalAddresses.FirstOrDefault() ?? "127.0.0.1";

    public void OnGet()
    {
        Info = _info.Snapshot();

        var host = Request.Host.Host;
        if (string.IsNullOrWhiteSpace(host) || host is "0.0.0.0" or "::" or "[::]")
            host = _info.PrimaryAddress;

        CurrentHost = host;
    }
}
