using System.Windows;
using System.Windows.Controls;

namespace IPMaster.Desktop;

public partial class MainWindow : Window
{
    private readonly ApiClient _api;
    private List<ProjectInfo> _projects = new();
    private bool _suppressSelection;

    public MainWindow(ApiClient api)
    {
        _api = api;
        InitializeComponent();
        Loaded += Window_Loaded;
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        UserText.Text = $"{_api.CurrentUser?.DisplayName} ({_api.CurrentUser?.GlobalRole})";
        ServerText.Text = _api.BaseUrl;

        if (!_api.IsAdmin)
        {
            UsersTab.Visibility = Visibility.Collapsed;
            AuditTab.Visibility = Visibility.Collapsed;
        }

        if (_api.CurrentUser?.MustChangePassword == true)
            DashboardMessage.Text = "⚠ Ce compte utilise encore un mot de passe provisoire. " +
                                    "Utilisez « Changer le mot de passe » pour le personnaliser.";

        await RefreshAllAsync();
    }

    private async Task RefreshAllAsync()
    {
        try
        {
            Status("Chargement des données…");

            var stats = await _api.GetStatsAsync();
            StatProjects.Text = stats.Projects.ToString();
            StatSubnets.Text = stats.Subnets.ToString();
            StatDevices.Text = stats.Devices.ToString();
            StatIps.Text = stats.DistinctIps.ToString();

            await LoadProjectsAsync();

            if (_api.IsAdmin)
            {
                await LoadUsersAsync();
                await LoadAuditAsync();
            }

            Status($"Données chargées – {DateTime.Now:HH:mm:ss}");
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    private async Task LoadProjectsAsync()
    {
        var selectedId = (ProjectsGrid.SelectedItem as ProjectInfo)?.Id
                         ?? (DeviceProjectCombo.SelectedItem as ProjectInfo)?.Id;

        _projects = await _api.GetProjectsAsync();

        _suppressSelection = true;
        ProjectsGrid.ItemsSource = _projects;
        DeviceProjectCombo.ItemsSource = _projects;

        var selected = selectedId.HasValue
            ? _projects.FirstOrDefault(p => p.Id == selectedId.Value)
            : _projects.FirstOrDefault();

        if (selected != null)
        {
            ProjectsGrid.SelectedItem = selected;
            DeviceProjectCombo.SelectedItem = selected;
        }
        _suppressSelection = false;

        if (selected != null)
            await LoadProjectDetailsAsync(selected.Id);
        else
        {
            SubnetsGrid.ItemsSource = null;
            DevicesGrid.ItemsSource = null;
            JournalGrid.ItemsSource = null;
            ProjectSummaryText.Text = "Aucun projet accessible.";
            InventoryInfo.Text = "";
        }
    }

    private async Task LoadProjectDetailsAsync(int projectId)
    {
        Status("Chargement du projet…");
        var project = await _api.GetProjectAsync(projectId);
        var journal = await _api.GetJournalAsync(projectId);

        SubnetsGrid.ItemsSource = project.Subnets;
        DevicesGrid.ItemsSource = project.Devices;
        JournalGrid.ItemsSource = journal;

        ProjectSummaryText.Text =
            $"{project.Name}\n" +
            $"Mode : {project.Mode ?? "—"}   Statut : {project.Status ?? "—"}\n" +
            $"Réseau : {project.MainNetwork ?? "—"}\n" +
            $"Version : {project.Version}   Propriétaire : {project.OwnerName ?? "—"}\n" +
            $"{project.Subnets.Count} sous-réseau(x), {project.Devices.Count} équipement(s), " +
            $"{journal.Count} entrée(s) de journal.";

        InventoryInfo.Text = $"{project.Name} – {project.MainNetwork}";
        Status($"Projet « {project.Name} » chargé.");
    }

    private async void ProjectsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection || ProjectsGrid.SelectedItem is not ProjectInfo project) return;

        try
        {
            _suppressSelection = true;
            DeviceProjectCombo.SelectedItem = _projects.FirstOrDefault(p => p.Id == project.Id);
            _suppressSelection = false;

            await LoadProjectDetailsAsync(project.Id);
        }
        catch (Exception ex)
        {
            _suppressSelection = false;
            ShowError(ex);
        }
    }

    private async void DeviceProjectCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection || DeviceProjectCombo.SelectedItem is not ProjectInfo project) return;

        try
        {
            _suppressSelection = true;
            ProjectsGrid.SelectedItem = _projects.FirstOrDefault(p => p.Id == project.Id);
            _suppressSelection = false;

            await LoadProjectDetailsAsync(project.Id);
        }
        catch (Exception ex)
        {
            _suppressSelection = false;
            ShowError(ex);
        }
    }

    private async void CreateProjectButton_Click(object sender, RoutedEventArgs e)
    {
        var name = NewProjectName.Text.Trim();
        if (name.Length == 0)
        {
            MessageBox.Show("Saisissez le nom du projet.", "Création", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            var id = await _api.CreateProjectAsync(
                name,
                string.IsNullOrWhiteSpace(NewProjectDescription.Text) ? null : NewProjectDescription.Text.Trim(),
                string.IsNullOrWhiteSpace(NewProjectNetwork.Text) ? null : NewProjectNetwork.Text.Trim(),
                SelectedValue(NewProjectMode, "GREENFIELD"),
                SelectedValue(NewProjectStatus, "ACTIF"));

            NewProjectName.Clear();
            NewProjectDescription.Clear();
            await LoadProjectsAsync();

            var created = _projects.FirstOrDefault(p => p.Id == id);
            if (created != null)
            {
                ProjectsGrid.SelectedItem = created;
                DeviceProjectCombo.SelectedItem = created;
                await LoadProjectDetailsAsync(created.Id);
            }

            Status("Projet créé.");
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    private async Task LoadUsersAsync()
    {
        var users = await _api.GetUsersAsync();
        UsersGrid.ItemsSource = users;
    }

    private async Task LoadAuditAsync()
    {
        var entries = await _api.GetAuditAsync(
            AuditSearch.Text,
            AuditAction.Text,
            AuditFrom.SelectedDate,
            AuditTo.SelectedDate);

        AuditGrid.ItemsSource = entries;
    }

    private async void AuditFilterButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await LoadAuditAsync();
            Status("Filtre d'audit appliqué.");
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    private async void AuditResetButton_Click(object sender, RoutedEventArgs e)
    {
        AuditSearch.Clear();
        AuditAction.Clear();
        AuditFrom.SelectedDate = null;
        AuditTo.SelectedDate = null;

        try
        {
            await LoadAuditAsync();
            Status("Journal d'audit complet.");
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        await RefreshAllAsync();
    }

    private void ChangePasswordButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ChangePasswordWindow(_api) { Owner = this };
        dialog.ShowDialog();
    }

    private async void LogoutButton_Click(object sender, RoutedEventArgs e)
    {
        await _api.LogoutAsync();
        new LoginWindow().Show();
        Close();
    }

    private static string SelectedValue(ComboBox combo, string fallback)
    {
        if (combo.SelectedItem is ComboBoxItem item && item.Content is string text)
            return text;
        return fallback;
    }

    private void Status(string message) => StatusText.Text = message;

    private void ShowError(Exception ex)
    {
        Status("Erreur : " + ex.Message);
        MessageBox.Show(ex.Message, "IP MASTER", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
