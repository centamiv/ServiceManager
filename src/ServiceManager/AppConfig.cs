using System.Text.Json;

namespace ServiceManager;

/// <summary>The whole user configuration, stored as JSON in %APPDATA%\ServiceManager\config.json.</summary>
public sealed class AppConfig
{
    public List<ServiceGroup> Groups { get; set; } = [];

    public AppConfig Clone() => new() { Groups = Groups.Select(g => g.Clone()).ToList() };
}

/// <summary>One entry of the tray menu: a named set of Windows services handled together.</summary>
public sealed class ServiceGroup
{
    public string Name { get; set; } = "New group";

    /// <summary>Service names (not display names). Started top to bottom, stopped bottom to top.</summary>
    public List<string> Services { get; set; } = [];

    /// <summary>Start this group automatically when the app is launched at Windows sign-in.</summary>
    public bool StartAtLogon { get; set; }

    public ServiceGroup Clone() => new() { Name = Name, Services = [.. Services], StartAtLogon = StartAtLogon };

    public override string ToString() => Name;
}

public static class ConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string Directory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ServiceManager");

    public static string FilePath { get; } = Path.Combine(Directory, "config.json");

    public static AppConfig Load()
    {
        if (!File.Exists(FilePath))
        {
            var initial = CreateDefault();
            TrySave(initial);
            return initial;
        }

        try
        {
            var config = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(FilePath), JsonOptions) ?? new AppConfig();
            config.Groups ??= [];
            foreach (var group in config.Groups)
            {
                group.Name ??= "Unnamed group";
                group.Services ??= [];
            }
            return config;
        }
        catch (Exception ex)
        {
            // Keep the broken file for the user and start from an empty configuration.
            var backup = FilePath + ".invalid";
            try { File.Copy(FilePath, backup, overwrite: true); } catch { /* best effort */ }
            MessageBox.Show(
                $"The configuration file could not be read and has been reset.\n\n{ex.Message}\n\nA copy was saved to:\n{backup}",
                "Service Manager", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return new AppConfig();
        }
    }

    public static void Save(AppConfig config)
    {
        System.IO.Directory.CreateDirectory(Directory);
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(config, JsonOptions));
        File.Move(temp, FilePath, overwrite: true);
    }

    private static void TrySave(AppConfig config)
    {
        try { Save(config); } catch { /* not fatal: the user can save from the configuration window */ }
    }

    /// <summary>First run: pre-fill a "SQL Server" group when the default SQL Server instance is installed.</summary>
    private static AppConfig CreateDefault()
    {
        var config = new AppConfig();
        if (ServiceOperations.Query("MSSQLSERVER").IsInstalled)
        {
            var group = new ServiceGroup { Name = "SQL Server", Services = ["MSSQLSERVER"] };
            if (ServiceOperations.Query("SQLWriter").IsInstalled)
                group.Services.Add("SQLWriter");
            config.Groups.Add(group);
        }
        return config;
    }
}
