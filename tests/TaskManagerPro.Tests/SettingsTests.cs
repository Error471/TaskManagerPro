using TaskManagerPro.Core.Models;
using TaskManagerPro.Core.Services;

namespace TaskManagerPro.Tests;

public class SettingsTests
{
    [Fact]
    public void Defaults_AreSafe()
    {
        var s = new AppSettings();
        Assert.True(s.SystemProtectionEnabled);
        Assert.Equal(30, s.AutoRefreshSeconds);
        Assert.Equal(TaskCategory.Custom, s.DefaultCategory);
        Assert.Equal(ThemePreference.System, s.Theme);
    }

    [Fact]
    public void MissingFile_LoadsDefaults_WithoutWarning()
    {
        using var dir = new TempDir();
        var svc = new SettingsService(dir.Path);
        Assert.Null(svc.LoadWarning);
        Assert.True(svc.Current.SystemProtectionEnabled);
    }

    [Fact]
    public void SaveAndReload_RoundTrips()
    {
        using var dir = new TempDir();
        var svc = new SettingsService(dir.Path);
        svc.Current.Theme = ThemePreference.Dark;
        svc.Current.AutoRefreshSeconds = 60;
        svc.Current.CustomTaskPaths.Add(@"\MiTarea");
        svc.Current.ClassificationRules.Add(new ClassificationRule { Field = RuleField.Folder, Pattern = @"\Mis*", Origin = TaskOrigin.Custom });
        svc.Current.Columns.Add(new ColumnState { Key = "Name", Width = 300, Visible = true, DisplayIndex = 1 });
        svc.Save();

        var again = new SettingsService(dir.Path);
        Assert.Equal(ThemePreference.Dark, again.Current.Theme);
        Assert.Equal(60, again.Current.AutoRefreshSeconds);
        Assert.Contains(@"\MiTarea", again.Current.CustomTaskPaths);
        Assert.Single(again.Current.ClassificationRules);
        Assert.Equal(300, again.Current.Columns[0].Width);
    }

    [Fact]
    public void SavedJson_ContainsNoPasswordFields()
    {
        using var dir = new TempDir();
        var svc = new SettingsService(dir.Path);
        svc.Save();
        string json = File.ReadAllText(svc.SettingsFilePath);
        Assert.DoesNotContain("password", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("contraseña", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SecondSave_CreatesBackup()
    {
        using var dir = new TempDir();
        var svc = new SettingsService(dir.Path);
        svc.Save();
        svc.Current.AutoRefreshSeconds = 10;
        svc.Save();
        Assert.True(File.Exists(svc.SettingsFilePath + ".bak"));
        Assert.False(File.Exists(svc.SettingsFilePath + ".tmp"));
    }

    [Fact]
    public void CorruptFile_WithoutBackup_RestoresDefaults_AndKeepsCopy()
    {
        using var dir = new TempDir();
        File.WriteAllText(Path.Combine(dir.Path, "settings.json"), "{ esto no es JSON válido");
        var svc = new SettingsService(dir.Path);

        Assert.NotNull(svc.LoadWarning);
        Assert.True(svc.Current.SystemProtectionEnabled);
        Assert.NotEmpty(Directory.GetFiles(dir.Path, "settings.corrupt-*.json"));
    }

    [Fact]
    public void CorruptFile_WithBackup_RestoresBackup()
    {
        using var dir = new TempDir();
        var svc = new SettingsService(dir.Path);
        svc.Current.AutoRefreshSeconds = 300;
        svc.Save();
        svc.Save(); // la primera versión pasa a .bak
        File.WriteAllText(svc.SettingsFilePath, "###");

        var again = new SettingsService(dir.Path);
        Assert.NotNull(again.LoadWarning);
        Assert.Equal(300, again.Current.AutoRefreshSeconds);
    }

    [Fact]
    public void Sanitize_FixesOutOfRangeValues()
    {
        var s = new AppSettings
        {
            AutoRefreshSeconds = 7,
            FontScale = 9,
            Theme = (ThemePreference)99,
            CustomTaskPaths = [@"\a", @"\A", " ", ""],
            Window = new WindowPlacement { Width = 10, Height = 10 },
        };
        var r = SettingsService.Sanitize(s);
        Assert.Equal(30, r.AutoRefreshSeconds);
        Assert.Equal(1.0, r.FontScale);
        Assert.Equal(ThemePreference.System, r.Theme);
        Assert.Single(r.CustomTaskPaths);
        Assert.Null(r.Window);
    }

    [Fact]
    public void UnknownProperties_AreIgnored()
    {
        using var dir = new TempDir();
        File.WriteAllText(Path.Combine(dir.Path, "settings.json"), """{ "autoRefreshSeconds": 10, "propiedadFutura": 1 }""");
        var svc = new SettingsService(dir.Path);
        Assert.Null(svc.LoadWarning);
        Assert.Equal(10, svc.Current.AutoRefreshSeconds);
    }

    [Fact]
    public void Reset_RestoresDefaults_AndReenablesProtection()
    {
        using var dir = new TempDir();
        var svc = new SettingsService(dir.Path);
        svc.Current.SystemProtectionEnabled = false;
        svc.Current.CustomTaskPaths.Add(@"\x");
        bool changed = false;
        svc.Changed += (_, _) => changed = true;

        svc.Reset();

        Assert.True(svc.Current.SystemProtectionEnabled);
        Assert.Empty(svc.Current.CustomTaskPaths);
        Assert.True(changed);
    }
}
