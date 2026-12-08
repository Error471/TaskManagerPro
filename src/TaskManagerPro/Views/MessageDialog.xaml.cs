using System.Windows;
using TaskManagerPro.Services;
using Wpf.Ui.Controls;

namespace TaskManagerPro.Views;

public partial class MessageDialog : FluentWindow
{
    private readonly DialogRequest _request;

    public MessageDialog(DialogRequest request)
    {
        InitializeComponent();
        _request = request;
        Title = request.Title;
        TitleBar.Title = AppInfo.ProductName;
        TitleText.Text = request.Title;
        MessageText.Text = request.Message;
        PrimaryButton.Content = request.PrimaryText;
        if (request.IsDanger) PrimaryButton.Appearance = ControlAppearance.Danger;

        if (request.CancelText is null)
            CancelButton.Visibility = Visibility.Collapsed;
        else
            CancelButton.Content = request.CancelText;

        if (request.Check1Text is not null)
        {
            Check1.Content = request.Check1Text;
            Check1.IsChecked = request.Check1;
            Check1.Visibility = Visibility.Visible;
        }
        if (request.Check2Text is not null)
        {
            Check2.Content = request.Check2Text;
            Check2.IsChecked = request.Check2;
            Check2.Visibility = Visibility.Visible;
        }
        if (!string.IsNullOrEmpty(request.Details))
        {
            DetailsExpander.Header = request.DetailsHeader;
            DetailsText.Text = request.Details;
            DetailsExpander.Visibility = Visibility.Visible;
        }

        (HeaderIcon.Symbol, HeaderIcon.Foreground) = request.Icon switch
        {
            DialogIcon.Info => (SymbolRegular.Info24, (System.Windows.Media.Brush)FindResource("SystemFillColorAttentionBrush")),
            DialogIcon.Warning => (SymbolRegular.Warning24, (System.Windows.Media.Brush)FindResource("SystemFillColorCautionBrush")),
            DialogIcon.Error => (SymbolRegular.ErrorCircle24, (System.Windows.Media.Brush)FindResource("SystemFillColorCriticalBrush")),
            DialogIcon.Danger => (SymbolRegular.Delete24, (System.Windows.Media.Brush)FindResource("SystemFillColorCriticalBrush")),
            _ => (SymbolRegular.QuestionCircle24, (System.Windows.Media.Brush)FindResource("AccentFillColorDefaultBrush")),
        };
    }

    private void Primary_Click(object sender, RoutedEventArgs e)
    {
        _request.Check1 = Check1.IsChecked == true;
        _request.Check2 = Check2.IsChecked == true;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void CopyDetails_Click(object sender, RoutedEventArgs e) => ClipboardHelper.TrySetText(DetailsText.Text);
}
