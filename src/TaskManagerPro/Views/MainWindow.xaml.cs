using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using TaskManagerPro.Core.Models;
using TaskManagerPro.Core.Services;
using TaskManagerPro.Helpers;
using TaskManagerPro.Services;
using TaskManagerPro.ViewModels;
using Wpf.Ui.Controls;
using MenuItem = System.Windows.Controls.MenuItem;

namespace TaskManagerPro.Views;

/// <summary>
/// Ventana principal. El código subyacente solo contiene lógica de vista: persistencia de
/// columnas/ordenación/ventana, menús emergentes y atajos de teclado.
/// </summary>
public partial class MainWindow : FluentWindow
{
    private readonly MainViewModel _vm;
    private readonly ISettingsService _settings;
    private readonly ThemeService _theme;
    private readonly ILogService _log;
    private readonly List<ColumnState> _defaultColumns = [];
    private readonly Dictionary<string, double> _starColumns = [];
    private bool _closingHandled;

    public MainWindow(MainViewModel vm, ISettingsService settings, ThemeService theme, ILogService log)
    {
        _vm = vm;
        _settings = settings;
        _theme = theme;
        _log = log;
        DataContext = vm;
        InitializeComponent();
        WindowBackdropType = ThemeService.Backdrop;

        foreach (var c in TaskGrid.Columns)
        {
            if (c.Width.IsStar) _starColumns[Col.GetKey(c)] = c.Width.Value;
            _defaultColumns.Add(new ColumnState
            {
                Key = Col.GetKey(c),
                Visible = c.Visibility == Visibility.Visible,
                Width = c.Width.IsAbsolute ? c.Width.Value : c.ActualWidth,
                DisplayIndex = TaskGrid.Columns.IndexOf(c),
            });
        }

        RestoreWindowPlacement();
        ApplyFontScale();

        _vm.PropertyChanged += OnViewModelPropertyChanged;
        _vm.ScrollIntoViewRequested += (_, item) =>
        {
            TaskGrid.ScrollIntoView(item);
            TaskGrid.Focus();
        };
        _vm.Settings.PreferencesReset += (_, _) =>
        {
            ApplyColumns(_defaultColumns);
            TaskGrid.Items.SortDescriptions.Clear();
            foreach (var c in TaskGrid.Columns) c.SortDirection = null;
        };

        Loaded += OnLoaded;
        Closing += OnClosing;
        PreviewKeyDown += OnPreviewKeyDown;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _theme.Attach(this);
        var s = _settings.Current;
        if (s.RememberColumns && s.Columns.Count > 0) ApplyColumns(s.Columns);
        if (s.RememberSort && s.Sort.Count > 0) ApplySort(s.Sort);
        else ApplySort([new SortState { Column = "Name" }]);

        try
        {
            await _vm.InitializeAsync();
        }
        catch (Exception ex)
        {
            _log.Error("Inicio", "Error durante la carga inicial.", ex);
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.FontScale)) ApplyFontScale();
    }

    private void ApplyFontScale()
    {
        double scale = _vm.FontScale;
        FontSize = 14 * scale;
        Application.Current.Resources["ControlContentThemeFontSize"] = 14 * scale;
    }

    // ================================================================== ventana

    private void RestoreWindowPlacement()
    {
        var s = _settings.Current;

        // Tamaño inicial ajustado al área de trabajo de la pantalla principal.
        var work = SystemParameters.WorkArea;
        Width = Math.Min(Width, Math.Max(MinWidth, work.Width * 0.92));
        Height = Math.Min(Height, Math.Max(MinHeight, work.Height * 0.92));

        if (!s.RememberWindow || s.Window is not { } w) return;

        // Solo se restaura si la posición es visible en el escritorio actual (monitores, DPI).
        var area = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        var rect = new Rect(w.Left, w.Top, w.Width, w.Height);
        if (!area.IntersectsWith(rect) || w.Width < MinWidth || w.Height < MinHeight) return;

        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = w.Left;
        Top = w.Top;
        Width = Math.Min(w.Width, SystemParameters.VirtualScreenWidth);
        Height = Math.Min(w.Height, SystemParameters.VirtualScreenHeight);
        if (w.Maximized) WindowState = WindowState.Maximized;
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_closingHandled) return;
        _closingHandled = true;
        try
        {
            var s = _settings.Current;
            if (s.RememberWindow)
            {
                var r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
                s.Window = new WindowPlacement
                {
                    Left = r.Left, Top = r.Top, Width = r.Width, Height = r.Height,
                    Maximized = WindowState == WindowState.Maximized,
                };
            }
            s.Columns = s.RememberColumns ? CaptureColumns() : [];
            s.Sort = s.RememberSort ? CaptureSort() : [];
            _vm.SaveState();
            _settings.Save();
        }
        catch (Exception ex)
        {
            _log.Error("Cierre", "No se pudieron guardar las preferencias al cerrar.", ex);
        }
        finally
        {
            _vm.Dispose();
        }
    }

    // ================================================================== columnas

    private List<ColumnState> CaptureColumns() =>
        TaskGrid.Columns.Select(c => new ColumnState
        {
            Key = Col.GetKey(c),
            Visible = c.Visibility == Visibility.Visible,
            Width = c.ActualWidth > 0 ? Math.Round(c.ActualWidth) : c.Width.DisplayValue,
            DisplayIndex = c.DisplayIndex,
        }).ToList();

    private void ApplyColumns(IReadOnlyList<ColumnState> states)
    {
        try
        {
            foreach (var st in states)
            {
                var col = TaskGrid.Columns.FirstOrDefault(c => Col.GetKey(c) == st.Key);
                if (col is null) continue;
                col.Visibility = st.Visible || !Col.GetCanHide(col) ? Visibility.Visible : Visibility.Collapsed;
                // Las columnas proporcionales (*) conservan su comportamiento de relleno.
                if (_starColumns.TryGetValue(st.Key, out double star)) col.Width = new DataGridLength(star, DataGridLengthUnitType.Star);
                else if (st.Width >= 30 && st.Width <= 2000 && col.CanUserResize) col.Width = new DataGridLength(st.Width);
            }
            // Orden de visualización: se aplica por índice ascendente y solo si es coherente.
            var ordered = states.Where(s => s.DisplayIndex >= 0).OrderBy(s => s.DisplayIndex).ToList();
            if (ordered.Select(o => o.DisplayIndex).Distinct().Count() == ordered.Count)
            {
                foreach (var st in ordered)
                {
                    var col = TaskGrid.Columns.FirstOrDefault(c => Col.GetKey(c) == st.Key);
                    if (col is not null && st.DisplayIndex < TaskGrid.Columns.Count) col.DisplayIndex = st.DisplayIndex;
                }
            }
        }
        catch (Exception ex)
        {
            _log.Warn("Columnas", "Configuración de columnas no válida; se usan los valores predeterminados.", ex);
        }
    }

    private void ColumnsButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = PlacementMode.Bottom };
        foreach (var col in TaskGrid.Columns.Where(Col.GetCanHide))
        {
            var item = new MenuItem
            {
                Header = Col.GetTitle(col),
                IsCheckable = true,
                IsChecked = col.Visibility == Visibility.Visible,
                StaysOpenOnClick = true,
            };
            var target = col;
            item.Click += (_, _) => target.Visibility = item.IsChecked ? Visibility.Visible : Visibility.Collapsed;
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var reset = new MenuItem { Header = "Restablecer columnas" };
        reset.Click += (_, _) => ApplyColumns(_defaultColumns);
        menu.Items.Add(reset);
        menu.IsOpen = true;
    }

    private void TaskGrid_ColumnChanged(object? sender, DataGridColumnEventArgs e)
    {
        // El estado se captura al cerrar; aquí no hace falta nada más.
    }

    // ================================================================== ordenación

    private void TaskGrid_Sorting(object sender, DataGridSortingEventArgs e)
    {
        // Se deja que el DataGrid ordene y se mantiene una única descripción de ordenación estable.
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { });
    }

    private List<SortState> CaptureSort() =>
        TaskGrid.Items.SortDescriptions
            .Select(sd => new SortState
            {
                Column = TaskGrid.Columns.FirstOrDefault(c => c.SortMemberPath == sd.PropertyName) is { } col ? Col.GetKey(col) : sd.PropertyName,
                Descending = sd.Direction == ListSortDirection.Descending,
            }).ToList();

    private void ApplySort(IReadOnlyList<SortState> sort)
    {
        try
        {
            TaskGrid.Items.SortDescriptions.Clear();
            foreach (var c in TaskGrid.Columns) c.SortDirection = null;
            foreach (var s in sort)
            {
                var col = TaskGrid.Columns.FirstOrDefault(c => Col.GetKey(c) == s.Column);
                if (col is null || string.IsNullOrEmpty(col.SortMemberPath) || !col.CanUserSort) continue;
                var dir = s.Descending ? ListSortDirection.Descending : ListSortDirection.Ascending;
                TaskGrid.Items.SortDescriptions.Add(new SortDescription(col.SortMemberPath, dir));
                col.SortDirection = dir;
            }
        }
        catch (Exception ex)
        {
            _log.Warn("Ordenación", "Ordenación guardada no válida.", ex);
        }
    }

    // ================================================================== menús y selección

    private void RowMenuButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not TaskItemViewModel item) return;
        _vm.SelectedTask = item;
        if (FindResource("RowMenu") is ContextMenu menu)
        {
            menu.DataContext = item;
            menu.PlacementTarget = fe;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }
    }

    private void BulkButton_Click(object sender, RoutedEventArgs e)
    {
        if (FindResource("BulkMenu") is ContextMenu menu)
        {
            menu.DataContext = _vm;
            menu.PlacementTarget = (UIElement)sender;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }
    }

    private void HeaderCheck_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.CheckBox cb) return;
        if (cb.IsChecked == true) _vm.SelectAllVisibleCommand.Execute(null);
        else _vm.DeselectAllCommand.Execute(null);
    }

    private void Row_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject src && IsInsideInteractiveControl(src)) return;
        if (sender is DataGridRow { DataContext: TaskItemViewModel item })
        {
            _vm.ShowDetailsCommand.Execute(item);
            e.Handled = true;
        }
    }

    private static bool IsInsideInteractiveControl(DependencyObject src)
    {
        for (var d = src; d is not null and not DataGridRow; d = System.Windows.Media.VisualTreeHelper.GetParent(d))
        {
            if (d is ButtonBase or ToggleButton) return true;
        }
        return false;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            _vm.CurrentPage = AppPage.Tasks;
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
            return;
        }

        if (!TaskGrid.IsKeyboardFocusWithin || _vm.SelectedTask is not { } item) return;
        switch (e.Key)
        {
            case Key.Enter:
                _vm.ShowDetailsCommand.Execute(item);
                e.Handled = true;
                break;
            case Key.Delete:
                _vm.DeleteTaskCommand.Execute(item);
                e.Handled = true;
                break;
            case Key.Space when Keyboard.Modifiers == ModifierKeys.None && e.OriginalSource is DataGridCell or DataGridRow:
                item.IsChecked = !item.IsChecked;
                e.Handled = true;
                break;
            case Key.Apps:
            case Key.F10 when Keyboard.Modifiers == ModifierKeys.Shift:
                if (TaskGrid.ItemContainerGenerator.ContainerFromItem(item) is DataGridRow row && row.ContextMenu is { } cm)
                {
                    cm.PlacementTarget = row;
                    cm.IsOpen = true;
                    e.Handled = true;
                }
                break;
        }
    }
}
