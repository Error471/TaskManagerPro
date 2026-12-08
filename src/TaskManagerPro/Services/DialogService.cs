using System.IO;
using System.Windows;
using Microsoft.Win32;
using TaskManagerPro.Core.Models;
using TaskManagerPro.Core.Services;
using TaskManagerPro.Views;

namespace TaskManagerPro.Services;

/// <summary>Opciones de un diálogo de confirmación.</summary>
public sealed class DialogRequest
{
    public required string Title { get; init; }
    public required string Message { get; init; }
    public string PrimaryText { get; init; } = "Aceptar";
    public string? CancelText { get; init; } = "Cancelar";
    public bool IsDanger { get; init; }
    public DialogIcon Icon { get; init; } = DialogIcon.Question;
    public string? Check1Text { get; init; }
    public bool Check1 { get; set; }
    public string? Check2Text { get; init; }
    public bool Check2 { get; set; }
    public string? Details { get; init; }
    public string? DetailsHeader { get; init; } = "Detalles técnicos";
}

public enum DialogIcon
{
    Question,
    Info,
    Warning,
    Error,
    Danger,
}

public interface IDialogService
{
    bool Confirm(DialogRequest request);
    bool Confirm(string title, string message, string primary = "Aceptar", bool danger = false);
    void ShowError(TranslatedError error);
    void ShowInfo(string title, string message);
    void ShowBulkReport(BulkOperationReport report);
    string? AskPassword(string user);
    string? SaveFile(string defaultName, string filter, string title);
    string? OpenFile(string filter, string title, string? initialDirectory = null);
    string? OpenFolder(string title, string? initialDirectory = null);
}

/// <summary>Ventanas modales propias, reservadas a acciones sensibles, errores e informes.</summary>
public sealed class DialogService : IDialogService
{
    private static Window? Owner =>
        Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
        ?? Application.Current?.MainWindow;

    public bool Confirm(DialogRequest request)
    {
        var dlg = new MessageDialog(request) { Owner = Owner };
        return dlg.ShowDialog() == true;
    }

    public bool Confirm(string title, string message, string primary = "Aceptar", bool danger = false) =>
        Confirm(new DialogRequest
        {
            Title = title,
            Message = message,
            PrimaryText = primary,
            IsDanger = danger,
            Icon = danger ? DialogIcon.Warning : DialogIcon.Question,
        });

    public void ShowError(TranslatedError error)
    {
        var dlg = new MessageDialog(new DialogRequest
        {
            Title = error.Title,
            Message = error.Message,
            PrimaryText = "Cerrar",
            CancelText = null,
            Icon = DialogIcon.Error,
            Details = error.TechnicalDetails,
        }) { Owner = Owner };
        dlg.ShowDialog();
    }

    public void ShowInfo(string title, string message)
    {
        var dlg = new MessageDialog(new DialogRequest
        {
            Title = title,
            Message = message,
            PrimaryText = "Aceptar",
            CancelText = null,
            Icon = DialogIcon.Info,
        }) { Owner = Owner };
        dlg.ShowDialog();
    }

    public void ShowBulkReport(BulkOperationReport report)
    {
        var dlg = new BulkReportWindow(report) { Owner = Owner };
        dlg.ShowDialog();
    }

    public string? AskPassword(string user)
    {
        var dlg = new PasswordDialog(user) { Owner = Owner };
        return dlg.ShowDialog() == true ? dlg.TakePassword() : null;
    }

    private static bool? Show(CommonDialog dlg) => Owner is { } o ? dlg.ShowDialog(o) : dlg.ShowDialog();

    public string? SaveFile(string defaultName, string filter, string title)
    {
        var dlg = new SaveFileDialog
        {
            FileName = defaultName,
            Filter = filter,
            Title = title,
            AddExtension = true,
            OverwritePrompt = true,
        };
        return Show(dlg) == true ? dlg.FileName : null;
    }

    public string? OpenFile(string filter, string title, string? initialDirectory = null)
    {
        var dlg = new OpenFileDialog
        {
            Filter = filter,
            Title = title,
            CheckFileExists = true,
            Multiselect = false,
        };
        if (!string.IsNullOrEmpty(initialDirectory) && Directory.Exists(initialDirectory))
            dlg.InitialDirectory = initialDirectory;
        return Show(dlg) == true ? dlg.FileName : null;
    }

    public string? OpenFolder(string title, string? initialDirectory = null)
    {
        var dlg = new OpenFolderDialog { Title = title, Multiselect = false };
        if (!string.IsNullOrEmpty(initialDirectory) && Directory.Exists(initialDirectory))
            dlg.InitialDirectory = initialDirectory;
        return Show(dlg) == true ? dlg.FolderName : null;
    }
}
