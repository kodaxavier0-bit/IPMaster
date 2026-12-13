using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;

namespace IPMaster.Desktop;

/// <summary>
/// Client HTTP du serveur IP MASTER. Il conserve le cookie de session renvoyé
/// par /api/auth/login, exactement comme un navigateur, et expose les données
/// nécessaires à l'application de bureau WPF.
/// </summary>
public sealed class ApiClient
{
    private readonly HttpClient _http;
    private readonly CookieContainer _cookies = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public string BaseUrl { get; }
    public UserInfo? CurrentUser { get; private set; }
    public bool IsAdmin => string.Equals(CurrentUser?.GlobalRole, "ADMIN", StringComparison.OrdinalIgnoreCase);

    public ApiClient(string baseUrl)
    {
        BaseUrl = (baseUrl ?? "").Trim().TrimEnd('/');
        if (!BaseUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !BaseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            BaseUrl = "http://" + BaseUrl;

        var handler = new HttpClientHandler
        {
            CookieContainer = _cookies,
            UseCookies = true,
            AllowAutoRedirect = true
        };

        _http = new HttpClient(handler)
        {
            BaseAddress = new Uri(BaseUrl + "/"),
            Timeout = TimeSpan.FromSeconds(20)
        };
    }

    public async Task LoginAsync(string email, string password)
    {
        using var response = await _http.PostAsJsonAsync("api/auth/login", new { email, password });
        if (!response.IsSuccessStatusCode)
            throw new ApiException(await ReadErrorAsync(response));

        var result = await response.Content.ReadFromJsonAsync<LoginResponse>(JsonOptions);
        CurrentUser = result?.User ?? throw new ApiException("Réponse de connexion invalide.");
    }

    public async Task RefreshMeAsync()
    {
        var result = await GetAsync<MeResponse>("api/auth/me");
        CurrentUser = result.User;
    }

    public async Task LogoutAsync()
    {
        try { await _http.PostAsync("api/auth/logout", null); }
        catch { /* le serveur peut être indisponible : on ferme quand même la session locale */ }
        CurrentUser = null;
    }

    public Task<StatsInfo> GetStatsAsync() => GetAsync<StatsInfo>("api/stats");

    public async Task<List<ProjectInfo>> GetProjectsAsync()
    {
        var result = await GetAsync<ProjectsResponse>("api/projects");
        return result.Projects ?? new List<ProjectInfo>();
    }

    public Task<ProjectDetails> GetProjectAsync(int id) => GetAsync<ProjectDetails>($"api/projects/{id}");

    public async Task ChangePasswordAsync(string currentPassword, string newPassword)
    {
        using var response = await _http.PostAsJsonAsync("api/auth/change-password",
            new { currentPassword, newPassword });
        if (!response.IsSuccessStatusCode)
            throw new ApiException(await ReadErrorAsync(response));

        await RefreshMeAsync();
    }

    public async Task<int> CreateProjectAsync(string name, string? description, string? mainNetwork,
        string mode, string status)
    {
        using var response = await _http.PostAsJsonAsync("api/projects", new
        {
            name,
            description,
            mainNetwork,
            mode,
            status
        });
        if (!response.IsSuccessStatusCode)
            throw new ApiException(await ReadErrorAsync(response));

        var result = await response.Content.ReadFromJsonAsync<CreateProjectResponse>(JsonOptions);
        return result?.Id ?? 0;
    }

    public async Task<List<UserInfo>> GetUsersAsync()
    {
        var result = await GetAsync<UsersResponse>("api/users");
        return result.Users ?? new List<UserInfo>();
    }

    public async Task<List<AuditInfo>> GetAuditAsync(string? search = null, string? action = null,
        DateTime? from = null, DateTime? to = null)
    {
        var query = new List<string>();
        if (!string.IsNullOrWhiteSpace(search)) query.Add("search=" + Uri.EscapeDataString(search));
        if (!string.IsNullOrWhiteSpace(action)) query.Add("action=" + Uri.EscapeDataString(action));
        if (from.HasValue) query.Add("from=" + from.Value.ToString("yyyy-MM-dd"));
        if (to.HasValue) query.Add("to=" + to.Value.ToString("yyyy-MM-dd"));

        var url = "api/audit";
        if (query.Count > 0) url += "?" + string.Join("&", query);

        var result = await GetAsync<AuditResponse>(url);
        return result.Entries ?? new List<AuditInfo>();
    }

    public async Task<List<JournalInfo>> GetJournalAsync(int projectId)
    {
        var result = await GetAsync<JournalResponse>($"api/projects/{projectId}/journal");
        return result.Entries ?? new List<JournalInfo>();
    }

    private async Task<T> GetAsync<T>(string path)
    {
        using var response = await _http.GetAsync(path);
        if (!response.IsSuccessStatusCode)
            throw new ApiException(await ReadErrorAsync(response));

        return await response.Content.ReadFromJsonAsync<T>(JsonOptions)
               ?? throw new ApiException("Réponse vide ou invalide du serveur.");
    }

    private static async Task<string> ReadErrorAsync(HttpResponseMessage response)
    {
        try
        {
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (doc.RootElement.TryGetProperty("error", out var error))
                return error.GetString() ?? "Erreur du serveur.";
        }
        catch { /* réponse non JSON */ }

        return response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "Session expirée ou identifiants incorrects.",
            HttpStatusCode.Forbidden => "Accès réservé à l'administrateur.",
            _ => $"Erreur du serveur ({(int)response.StatusCode})."
        };
    }
}
