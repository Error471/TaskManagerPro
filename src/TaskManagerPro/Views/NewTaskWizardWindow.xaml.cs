using System.ComponentModel;
using System.Windows;
using TaskManagerPro.Services;
using TaskManagerPro.ViewModels;
using Wpf.Ui.Controls;

namespace TaskManagerPro.Views;

/// <summary>Asistente modal de creación de tareas.</summary>
public partial class NewTaskWizardWindow : FluentWindow
{
    private readonly NewTaskWizardViewModel _vm;
    private bool _closingFromViewModel;

    public NewTaskWizardWindow(NewTaskWizardViewModel vm)
    {
        _vm = vm;
        DataContext = vm;
        InitializeComponent();
        WindowBackdropType = ThemeService.Backdrop;
        if (Application.Current?.MainWindow is { } main) FontSize = main.FontSize;

        vm.CloseRequested += (_, result) =>
        {
            _closingFromViewModel = true;
            DialogResult = result;
        };
        Loaded += async (_, _) => await _vm.InitializeAsync();
        Closing += OnClosing;
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        // No se permite cerrar mientras se registra la tarea, para no perder el resultado.
        if (!_closingFromViewModel && _vm.IsBusy) e.Cancel = true;
    }
}
