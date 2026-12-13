using System.Windows;

namespace IPMaster.Desktop;

public partial class ChangePasswordWindow : Window
{
    private readonly ApiClient _api;

    public ChangePasswordWindow(ApiClient api)
    {
        _api = api;
        InitializeComponent();
    }

    private async void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Visibility = Visibility.Collapsed;

        if (NewPassword.Password != ConfirmPassword.Password)
        {
            ErrorText.Text = "Les deux nouveaux mots de passe ne correspondent pas.";
            ErrorText.Visibility = Visibility.Visible;
            return;
        }

        SaveButton.IsEnabled = false;
        try
        {
            await _api.ChangePasswordAsync(CurrentPassword.Password, NewPassword.Password);
            MessageBox.Show("Mot de passe modifié. Il sera demandé à la prochaine connexion.",
                "IP MASTER", MessageBoxButton.OK, MessageBoxImage.Information);
            Close();
        }
        catch (Exception ex)
        {
            ErrorText.Text = ex.Message;
            ErrorText.Visibility = Visibility.Visible;
        }
        finally
        {
            SaveButton.IsEnabled = true;
        }
    }
}
