using System.Text.Json;

// ─── Configuración cargada desde appsettings.json ────────────────────────────
sealed class AppConfig
{
    public OlapConfig Olap { get; init; } = new();
    public SqlConfig  Sql  { get; init; } = new();

    public static AppConfig Load(string path = "appsettings.json")
    {
        string fullPath = Path.IsPathRooted(path)
            ? path
            : Path.Combine(AppContext.BaseDirectory, path);

        if (!File.Exists(fullPath))
        {
            Console.Error.WriteLine($"[ERROR] No se encontró el archivo de configuración: {fullPath}");
            Environment.Exit(1);
        }

        var cfg = JsonSerializer.Deserialize<AppConfig>(
            File.ReadAllText(fullPath),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        if (cfg is null)
        {
            Console.Error.WriteLine("[ERROR] El archivo appsettings.json está vacío o mal formado.");
            Environment.Exit(1);
        }

        cfg.Validate();
        return cfg;
    }

    void Validate()
    {
        if (string.IsNullOrWhiteSpace(Olap.Server))   Abort("Olap.Server");
        if (string.IsNullOrWhiteSpace(Olap.Database)) Abort("Olap.Database");
        if (string.IsNullOrWhiteSpace(Olap.Cube))     Abort("Olap.Cube");
        if (string.IsNullOrWhiteSpace(Sql.Server))    Abort("Sql.Server");
        if (string.IsNullOrWhiteSpace(Sql.Database))  Abort("Sql.Database");

        static void Abort(string campo)
        {
            Console.Error.WriteLine($"[ERROR] El campo '{campo}' es obligatorio en appsettings.json.");
            Environment.Exit(1);
        }
    }
}

sealed class OlapConfig
{
    public string Server           { get; init; } = "";
    public string Database         { get; init; } = "";
    public string Cube             { get; init; } = "";
    public int    DiasAtrasDefault { get; init; } = 30;
}

sealed class SqlConfig
{
    public string Server                 { get; init; } = "";
    public string Database               { get; init; } = "";
    public bool   IntegratedSecurity     { get; init; } = true;
    public bool   TrustServerCertificate { get; init; } = true;
}
