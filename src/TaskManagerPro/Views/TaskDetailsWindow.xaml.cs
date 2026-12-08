using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using TaskManagerPro.Services;
using TaskManagerPro.ViewModels;
using Wpf.Ui.Controls;

namespace TaskManagerPro.Views;

/// <summary>Ventana de detalles (no modal). El historial solo se consulta al abrir su pestaña.</summary>
public partial class TaskDetailsWindow : FluentWindow
{
    private readonly TaskDetailsViewModel _vm;

    public TaskDetailsWindow(TaskDetailsViewModel vm)
    {
        _vm = vm;
        DataContext = vm;
        CloseCommand = new RelayCommand(Close);
        InitializeComponent();
        WindowBackdropType = ThemeService.Backdrop;
        if (Application.Current?.MainWindow is { } main) FontSize = main.FontSize;
        Loaded += async (_, _) => await _vm.LoadAsync();
    }

    public ICommand CloseCommand { get; }

    private async void Tabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, Tabs)) return;
        if (Tabs.SelectedItem == HistoryTab)
        {
            try
            {
                await _vm.LoadHistoryAsync();
            }
            catch
            {
                // El view model ya informa del error en HistoryNotice.
            }
        }
    }
}
