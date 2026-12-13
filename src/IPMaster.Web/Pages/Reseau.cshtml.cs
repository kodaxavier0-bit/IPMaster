using IPMaster.Protocol;
using IPMaster.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace IPMaster.Web.Pages;

public class ReseauModel : PageModel
{
    private readonly NetworkInfoService _info;
    private readonly NetworkOptions _options;
    private readonly CurrentUserService _current;

    public ReseauModel(NetworkInfoService info, NetworkOptions options, CurrentUserService current)
    {
        _info = info;
        _options = options;
        _current = current;
    }

    public ServerInfoDto Info { get; private set; } = null!;
    public IReadOnlyList<NetworkEventDto> Events { get; private set; } = Array.Empty<NetworkEventDto>();
    public IReadOnlyList<ClientSession> Clients { get; private set; } = Array.Empty<ClientSession>();
    public NetworkOptions Options => _options;

    /// <summary>Seul l'administrateur voit la liste nominative des clients connectés.</summary>
    public bool IsAdmin => _current.IsAdmin;

    /// <summary>Adresse LAN à recopier sur l'autre poste (première adresse utilisable).</summary>
    public string PrimaryAddress => Info.LocalAddresses.FirstOrDefault() ?? "127.0.0.1";

    public void OnGet() => Load();

    public async Task<IActionResult> OnPostTestTcpAsync()
    {
        try
        {
            await using var client = await NetClient.ConnectAsync("127.0.0.1", _options.TcpPort, 3000);
            var response = await client.PingAsync();
            if (response.Ok)
                TempData["Msg"] = $"Port TCP {_options.TcpPort} opérationnel : {response.Message}";
            else
                TempData["Err"] = $"Le serveur TCP répond mais signale une erreur : {response.Error}";
        }
        catch (Exception ex)
        {
            TempData["Err"] = $"Test TCP impossible sur 127.0.0.1:{_options.TcpPort} : {ex.Message}";
        }

        return RedirectToPage();
    }

    private void Load()
    {
        Info = _info.Snapshot();
        if (IsAdmin)
        {
            Events = _info.RecentEvents;
            Clients = _info.Clients;
        }
    }
}
