using System.Text;
using System.Windows;
using TaskManagerPro.Core.Models;
using Wpf.Ui.Controls;

namespace TaskManagerPro.Views;

/// <summary>Informe individualizado de una operación masiva.</summary>
public partial class BulkReportWindow : FluentWindow
{
    private sealed record Row(string OutcomeText, string Name, string Path, string Message);

    private readonly BulkOperationReport _report;

    public BulkReportWindow(BulkOperationReport report)
    {
        InitializeComponent();
        _report = report;
        HeaderText.Text = report.OperationName;
        OkText.Text = $"{report.Succeeded} correctas";
        FailText.Text = $"{report.Failed} con error";
        SkipText.Text = $"{report.Skipped} omitidas";
        Grid.ItemsSource = report.Items
            .OrderBy(i => i.Outcome switch { BulkItemOutcome.Failed => 0, BulkItemOutcome.Skipped => 1, _ => 2 })
            .Select(i => new Row(OutcomeName(i.Outcome), i.Name, i.Path, i.Message))
            .ToList();
    }

    private static string OutcomeName(BulkItemOutcome o) => o switch
    {
        BulkItemOutcome.Succeeded => "Correcta",
        BulkItemOutcome.Failed => "Error",
        _ => "Omitida",
    };

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        var sb = new StringBuilder();
        sb.AppendLine(_report.OperationName);
        sb.AppendLine($"Correctas: {_report.Succeeded} · Con error: {_report.Failed} · Omitidas: {_report.Skipped}");
        foreach (var i in _report.Items)
            sb.AppendLine($"{OutcomeName(i.Outcome)}\t{i.Path}\t{i.Message}");
        ClipboardHelper.TrySetText(sb.ToString());
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
