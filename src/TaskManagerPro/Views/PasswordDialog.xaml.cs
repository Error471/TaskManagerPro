using System.Windows;
using Wpf.Ui.Controls;

namespace TaskManagerPro.Views;

/// <summary>Solicita la contraseña de forma segura (PasswordBox). Nunca se almacena ni se registra.</summary>
public partial class PasswordDialog : FluentWindow
{
    private string? _password;

    public PasswordDialog(string user)
    {
        InitializeComponent();
        InfoText.Text = $"La modalidad seleccionada («Ejecutar tanto si el usuario inició sesión como si no») requiere la contraseña de la cuenta {user}.";
        Loaded += (_, _) => Password.Focus();
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (Password.Password.Length == 0)
        {
            Password.Focus();
            return;
        }
        _password = Password.Password;
        Password.Clear();
        DialogResult = true;
    }

    /// <summary>Devuelve la contraseña una sola vez y elimina la referencia local.</summary>
    public string? TakePassword()
    {
        var p = _password;
        _password = null;
        return p;
    }
}
