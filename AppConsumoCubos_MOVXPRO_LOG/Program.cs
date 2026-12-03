using Microsoft.AnalysisServices.AdomdClient;
using Microsoft.Data.SqlClient;

// Log junto al .exe para capturar errores en el servidor
string logPath = Path.Combine(AppContext.BaseDirectory, "error.log");

try
{
    // ─── Configuración desde appsettings.json ─────────────────────────────────
    const string ConfigPath = @"\\t_serv-dbi01\T\App_Consumir_cubos\Mov_x_proceso_veh\config\appsettings.json";
    var cfg = AppConfig.Load(ConfigPath);

    string OlapServer       = cfg.Olap.Server;
    string OlapDatabase     = cfg.Olap.Database;
    string OlapCube         = cfg.Olap.Cube;
    int    DiasAtrasDefault = cfg.Olap.DiasAtrasDefault;

    // ─── Cadenas de conexión construidas desde la configuración ───────────────
    string olapConnStr = $"Provider=MSOLAP;Data Source={OlapServer};Initial Catalog={OlapDatabase};Integrated Security=SSPI;";
    string sqlConnStr  = new SqlConnectionStringBuilder
    {
        DataSource             = cfg.Sql.Server,
        InitialCatalog         = cfg.Sql.Database,
        IntegratedSecurity     = cfg.Sql.IntegratedSecurity,
        TrustServerCertificate = cfg.Sql.TrustServerCertificate
    }.ConnectionString;

    // ─── Resolución del rango de fechas por argumentos ────────────────────────
    // Uso:
    //   Sin args                      → hoy - DiasAtrasDefault días hasta hoy
    //   f_ini 20260501 f_fin 20260508 → rango explícito
    //   f_ini 20260501                → desde f_ini hasta hoy
    //   f_fin 20260508                → desde hoy-DiasAtrasDefault hasta f_fin
    //   dias 7                        → hoy - 7 días hasta hoy
    var appArgs = AppArgs.Parse(args, DiasAtrasDefault);
    DateTime fechaInicio = appArgs.FechaInicio;
    DateTime fechaFin    = appArgs.FechaFin;

    Console.WriteLine($"Inicio: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
    Console.WriteLine($"Rango:  {fechaInicio:yyyyMMdd} → {fechaFin:yyyyMMdd}  ({(fechaFin - fechaInicio).Days + 1} días)");

    // ─── Conexiones ───────────────────────────────────────────────────────────
    using var olapConn = new AdomdConnection(olapConnStr);
    olapConn.Open();
    Console.WriteLine($"Conectado al cubo: {OlapCube} en {OlapServer}");

    using var sqlConn = new SqlConnection(sqlConnStr);
    sqlConn.Open();
    Console.WriteLine("Conectado a SQL Server destino.");

    EnsureTargetTable(sqlConn);
    TruncateTargetTable(sqlConn);

    // ─── Bucle día a día dentro del rango ─────────────────────────────────────
    int totalFilas = 0;
    for (DateTime fecha = fechaInicio; fecha <= fechaFin; fecha = fecha.AddDays(1))
    {
        int anio = fecha.Year;
        int mes  = fecha.Month;
        int dia  = fecha.Day;

        Console.Write($"Procesando {fecha:yyyy-MM-dd}... ");

        string mdx = BuildMdx(anio, mes, dia, OlapCube);

        using var cmd    = new AdomdCommand(mdx, olapConn);
        using var reader = cmd.ExecuteReader();
        int filas = InsertRows(sqlConn, reader, anio, mes, dia);

        if (filas < 0)
            Console.WriteLine("Sin datos para esta fecha (cubo vacío).");
        else
        {
            totalFilas += filas;
            Console.WriteLine($"{filas} filas insertadas.");
        }
    }

    Console.WriteLine($"Proceso completado. Total filas: {totalFilas}  |  {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
    Environment.Exit(0);
}
catch (Exception ex)
{
    string mensaje = $"""
        ════════════════════════════════════════
        ERROR  {DateTime.Now:yyyy-MM-dd HH:mm:ss}
        Máquina : {Environment.MachineName}
        Usuario : {Environment.UserDomainName}\{Environment.UserName}
        .NET    : {Environment.Version}
        ────────────────────────────────────────
        {ex.GetType().FullName}
        {ex.Message}

        StackTrace:
        {ex.StackTrace}
        ════════════════════════════════════════
        """;

    Console.Error.WriteLine(mensaje);

    try { File.AppendAllText(logPath, mensaje + Environment.NewLine); }
    catch { /* si tampoco puede escribir el log, al menos se mostró en consola */ }

    Environment.Exit(1);
}

// ─── Construcción dinámica del MDX ───────────────────────────────────────────
// Con $$""" las llaves simples { } son literales (MDX), y {{expr}} es interpolación C#
static string BuildMdx(int anio, int mes, int dia, string cubo = "MOVIMIENTO_POR_PROCESO_VEHICULO") => $$"""
SELECT NON EMPTY
    {
        [Measures].[Cantidad Guias],
        [Measures].[Cantidad Envios]
    } ON COLUMNS,
NON EMPTY
    {(
        [TIEMPO].[Año].[Año].ALLMEMBERS *
        [TIEMPO].[Dia].[Dia].ALLMEMBERS *
        [TIEMPO].[MesDelAño].[MesDelAño].ALLMEMBERS *
        [DIM_GEOGRAFIA_PE_ZONA_GEO].[NOMBRE CPL].[NOMBRE CPL].ALLMEMBERS *
        [DIM_GEOGRAFIA_PE_ZONA_GEO].[NOMBRE REGIONAL].[NOMBRE REGIONAL].ALLMEMBERS *
        [UEN PROD SUBP].[NOMBRE UEN].[NOMBRE UEN].ALLMEMBERS *
        [PROCESO_CONCEPTO].[PROCESO_CONCEPTO].[Nombre Concepto].ALLMEMBERS *
        [PROCESO_CONCEPTO].[Nombre Proceso].[Nombre Proceso].ALLMEMBERS *
        [MODO PAGO].[MODO PADO].[MODO PADO].ALLMEMBERS *
        [ZONA_URBANA].[Nombre Zona Urba].[Nombre Zona Urba].ALLMEMBERS *
        [CATEGORIA ZONA URBANA].[NOMBRE CATEGORIA ZONA URBA].[NOMBRE CATEGORIA ZONA URBA].ALLMEMBERS *
        [HORAS].[HORA].[HORA].ALLMEMBERS *
        [HORAS].[JORNADA].[JORNADA].ALLMEMBERS *
        [VEHICULOS].[PLACA VEHICULO].[PLACA VEHICULO].ALLMEMBERS *
        [TIEMPO_ENTREGA_ENVIO].[Nombre Tiempo].[Nombre Tiempo].ALLMEMBERS *
        [ESTADO FISICO ENV].[NOMBRE ESTADO FISICO].[NOMBRE ESTADO FISICO].ALLMEMBERS *
        [DIM CARACTERISTICAS ENTREGA].[Modo Entrega].[Modo Entrega].ALLMEMBERS *
        [OPERATIVOS].[Nombre Operativo].[Nombre Operativo].ALLMEMBERS *
        [MANEJA_CLIENTE].[MANEJA CLIENTE].[MANEJA CLIENTE].ALLMEMBERS *
        [CLIENTES].[NOMBRE CLIENTE].[NOMBRE CLIENTE].ALLMEMBERS
    )}
ON ROWS
FROM (
    SELECT (
        {
            [PROCESO_CONCEPTO].[Nombre Proceso].&[DEVOLUCION ZONA URBANA],
            [PROCESO_CONCEPTO].[Nombre Proceso].&[ENTRADA DE REGIONAL],
            [PROCESO_CONCEPTO].[Nombre Proceso].&[ENTRADA DE ZONA URBANA],
            [PROCESO_CONCEPTO].[Nombre Proceso].&[ENTRADA PUNTO DE SERVICIO],
            [PROCESO_CONCEPTO].[Nombre Proceso].&[ENTREGA VERIFICADA],
            [PROCESO_CONCEPTO].[Nombre Proceso].&[REVERSION PROCESO OPERATIVO],
            [PROCESO_CONCEPTO].[Nombre Proceso].&[SALIDA A ZONA URBANA]
        }
    )
        ON COLUMNS FROM (
            SELECT ({ [TIEMPO].[Dia].&[{{dia}}] })
            ON COLUMNS FROM (
                SELECT ({ [TIEMPO].[MONTH OF YEAR].&[{{mes}}] })
                ON COLUMNS FROM (
                    SELECT ({ [TIEMPO].[Año].&[{{anio}}] })
                    ON COLUMNS FROM [{{cubo}}]
                )
            )
        )
    )
    WHERE ( [TIEMPO].[MONTH OF YEAR].&[{{mes}}] )
    CELL PROPERTIES VALUE
""";

// ─── Inserción en SQL Server via SqlBulkCopy ─────────────────────────────────
static int InsertRows(SqlConnection conn, AdomdDataReader reader, int anio, int mes, int dia)
{
    // Sin datos para este día: el cubo no retorna esquema cuando NON EMPTY elimina todo
    if (reader.FieldCount == 0) return -1;

    // Índices de las medidas en el reader (se resuelven una sola vez)
    int ordGuias  = reader.GetOrdinal("[Measures].[Cantidad Guias]");
    int ordEnvios = reader.GetOrdinal("[Measures].[Cantidad Envios]");

    var fechaCarga = DateTime.Now;

    // Cargar todas las filas del cubo en un DataTable en memoria
    var dt = new System.Data.DataTable();
    dt.Columns.Add("Anio",                 typeof(int));
    dt.Columns.Add("Mes",                  typeof(int));
    dt.Columns.Add("Dia",                  typeof(int));
    dt.Columns.Add("NombreCPL",            typeof(string));
    dt.Columns.Add("NombreRegional",       typeof(string));
    dt.Columns.Add("NombreUEN",            typeof(string));
    dt.Columns.Add("NombreConcepto",       typeof(string));
    dt.Columns.Add("NombreProceso",        typeof(string));
    dt.Columns.Add("ModoPago",             typeof(string));
    dt.Columns.Add("ZonaUrbana",           typeof(string));
    dt.Columns.Add("CategoriaZonaUrbana",  typeof(string));
    dt.Columns.Add("Hora",                 typeof(string));
    dt.Columns.Add("Jornada",              typeof(string));
    dt.Columns.Add("PlacaVehiculo",        typeof(string));
    dt.Columns.Add("TiempoEntrega",        typeof(string));
    dt.Columns.Add("EstadoFisico",         typeof(string));
    dt.Columns.Add("ModoEntrega",          typeof(string));
    dt.Columns.Add("NombreOperativo",      typeof(string));
    dt.Columns.Add("ManejaCliente",        typeof(string));
    dt.Columns.Add("NombreCliente",        typeof(string));
    dt.Columns.Add("CantidadGuias",        typeof(decimal));
    dt.Columns.Add("CantidadEnvios",       typeof(decimal));
    dt.Columns.Add("FechaCarga",           typeof(DateTime));

    while (reader.Read())
    {
        var raw = reader.GetValue(ordGuias);
        var rawE = reader.GetValue(ordEnvios);

        dt.Rows.Add(
            anio, mes, dia,
            NullSafe(reader[3]),  // NombreCPL
            NullSafe(reader[4]),  // NombreRegional
            NullSafe(reader[5]),  // NombreUEN
            NullSafe(reader[6]),  // NombreConcepto
            NullSafe(reader[7]),  // NombreProceso
            NullSafe(reader[8]),  // ModoPago
            NullSafe(reader[9]),  // ZonaUrbana
            NullSafe(reader[10]), // CategoriaZonaUrbana
            NullSafe(reader[11]), // Hora
            NullSafe(reader[12]), // Jornada
            NullSafe(reader[13]), // PlacaVehiculo
            NullSafe(reader[14]), // TiempoEntrega
            NullSafe(reader[15]), // EstadoFisico
            NullSafe(reader[16]), // ModoEntrega
            NullSafe(reader[17]), // NombreOperativo
            NullSafe(reader[18]), // ManejaCliente
            NullSafe(reader[19]), // NombreCliente
            raw  is DBNull ? DBNull.Value : (object)Convert.ToDecimal(raw),
            rawE is DBNull ? DBNull.Value : (object)Convert.ToDecimal(rawE),
            fechaCarga
        );
    }

    if (dt.Rows.Count == 0) return 0;

    // Enviar todas las filas de una sola vez con SqlBulkCopy
    using var bulk = new SqlBulkCopy(conn)
    {
        DestinationTableName = "TMP.FAC_CONSUMO_CUBO_MOVXPRO",
        BatchSize            = 5000,
        BulkCopyTimeout      = 300
    };

    // Mapeo explícito columna DataTable → columna SQL Server
    foreach (System.Data.DataColumn col in dt.Columns)
        bulk.ColumnMappings.Add(col.ColumnName, col.ColumnName);

    bulk.WriteToServer(dt);
    return dt.Rows.Count;
}

// ─── Helpers ──────────────────────────────────────────────────────────────────
static object NullSafe(object value) =>
    value is null || value is DBNull ? DBNull.Value : value;

static void TruncateTargetTable(SqlConnection conn)
{
    using var cmd = new SqlCommand("TRUNCATE TABLE TMP.FAC_CONSUMO_CUBO_MOVXPRO", conn);
    cmd.ExecuteNonQuery();
    Console.WriteLine("Tabla TMP.FAC_CONSUMO_CUBO_MOVXPRO truncada.");
}

static void EnsureTargetTable(SqlConnection conn)
{
    const string ddl = """
        -- Crear esquema TMP si no existe
        IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = 'TMP')
            EXEC('CREATE SCHEMA TMP');

        -- Crear tabla de staging para la ETL de SSIS
        IF NOT EXISTS (
            SELECT 1 FROM sys.tables WHERE name = 'FAC_CONSUMO_CUBO_MOVXPRO' AND schema_id = SCHEMA_ID('TMP')
        )
        BEGIN
            CREATE TABLE TMP.FAC_CONSUMO_CUBO_MOVXPRO
            (
                Id                    INT IDENTITY(1,1) PRIMARY KEY,
                Anio                  INT           NOT NULL,
                Mes                   INT           NOT NULL,
                Dia                   INT           NOT NULL,
                NombreCPL             NVARCHAR(200) NULL,
                NombreRegional        NVARCHAR(200) NULL,
                NombreUEN             NVARCHAR(200) NULL,
                NombreConcepto        NVARCHAR(200) NULL,
                NombreProceso         NVARCHAR(200) NULL,
                ModoPago              NVARCHAR(100) NULL,
                ZonaUrbana            NVARCHAR(200) NULL,
                CategoriaZonaUrbana   NVARCHAR(200) NULL,
                Hora                  NVARCHAR(50)  NULL,
                Jornada               NVARCHAR(100) NULL,
                PlacaVehiculo         NVARCHAR(20)  NULL,
                TiempoEntrega         NVARCHAR(100) NULL,
                EstadoFisico          NVARCHAR(100) NULL,
                ModoEntrega           NVARCHAR(100) NULL,
                NombreOperativo       NVARCHAR(200) NULL,
                ManejaCliente         NVARCHAR(100) NULL,
                NombreCliente         NVARCHAR(200) NULL,
                CantidadGuias         DECIMAL(18,2) NULL,
                CantidadEnvios        DECIMAL(18,2) NULL,
                FechaCarga            DATETIME      NOT NULL DEFAULT GETDATE()
            );
        END

        -- Agregar columnas nuevas si la tabla ya existía sin ellas
        IF NOT EXISTS (
            SELECT 1 FROM sys.columns
            WHERE object_id = OBJECT_ID('TMP.FAC_CONSUMO_CUBO_MOVXPRO') AND name = 'ManejaCliente'
        )
            ALTER TABLE TMP.FAC_CONSUMO_CUBO_MOVXPRO ADD ManejaCliente NVARCHAR(100) NULL;

        IF NOT EXISTS (
            SELECT 1 FROM sys.columns
            WHERE object_id = OBJECT_ID('TMP.FAC_CONSUMO_CUBO_MOVXPRO') AND name = 'NombreCliente'
        )
            ALTER TABLE TMP.FAC_CONSUMO_CUBO_MOVXPRO ADD NombreCliente NVARCHAR(200) NULL;
        """;

    using var cmd = new SqlCommand(ddl, conn);
    cmd.ExecuteNonQuery();
}

// ─── Configuración desde JSON ─────────────────────────────────────────────────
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

        string json = File.ReadAllText(fullPath);
        var cfg = System.Text.Json.JsonSerializer.Deserialize<AppConfig>(json,
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });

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
    public string Server                  { get; init; } = "";
    public string Database                { get; init; } = "";
    public bool   IntegratedSecurity      { get; init; } = true;
    public bool   TrustServerCertificate  { get; init; } = true;
}

// ─── Parser de argumentos con nombre ─────────────────────────────────────────
// Patrón:  f_ini 20260501 f_fin 20260508
//          f_ini 20260501
//          f_fin 20260508
//          dias  7
// Claves (case-insensitive):
//   f_ini  YYYYMMDD  → fecha inicio del rango
//   f_fin  YYYYMMDD  → fecha fin del rango
//   dias   N         → hoy - N días hasta hoy (alternativa a f_ini/f_fin)
// Si no vienen args se usa el default configurado en DiasAtrasDefault.
sealed class AppArgs
{
    const string Fmt = "yyyyMMdd";

    public DateTime FechaInicio { get; private init; }
    public DateTime FechaFin    { get; private init; }

    public static AppArgs Parse(string[] args, int diasDefault)
    {
        var hoy   = DateTime.Today;
        var tabla = BuildTable(args);

        DateTime? ini  = Fecha(tabla, "f_ini");
        DateTime? fin  = Fecha(tabla, "f_fin");
        int?      dias = Entero(tabla, "dias");

        if (dias.HasValue)
        {
            if (dias.Value < 1) Abort("'dias' debe ser un número positivo. Ej: dias 7");
            ini = hoy.AddDays(-dias.Value);
            fin ??= hoy;
        }

        ini ??= fin.HasValue ? fin.Value.AddDays(-diasDefault) : hoy.AddDays(-diasDefault);
        fin ??= hoy;

        if (ini > fin)
            Abort($"f_ini ({ini:yyyyMMdd}) no puede ser mayor que f_fin ({fin:yyyyMMdd}).");

        return new AppArgs { FechaInicio = ini.Value, FechaFin = fin.Value };
    }

    static Dictionary<string, string> BuildTable(string[] args)
    {
        var dic = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i + 1 < args.Length; i += 2)
            dic[args[i]] = args[i + 1];
        return dic;
    }

    static DateTime? Fecha(Dictionary<string, string> t, string key)
    {
        if (!t.TryGetValue(key, out var raw)) return null;
        if (!DateTime.TryParseExact(raw, Fmt, null,
                System.Globalization.DateTimeStyles.None, out var d))
            Abort($"'{key}' tiene formato inválido: '{raw}'. Use {Fmt}. Ej: {key} 20260501");
        return d;
    }

    static int? Entero(Dictionary<string, string> t, string key)
    {
        if (!t.TryGetValue(key, out var raw)) return null;
        if (!int.TryParse(raw, out int n))
            Abort($"'{key}' debe ser un número entero. Ej: {key} 7");
        return n;
    }

    static void Abort(string msg)
    {
        Console.Error.WriteLine($"[ERROR] {msg}");
        Console.Error.WriteLine("Uso: AppConsumoCubos_MOVXPRO_LOG.exe [f_ini YYYYMMDD] [f_fin YYYYMMDD] [dias N]");
        Environment.Exit(1);
    }
}





/*
Notas importantes:

Formas de llamarlo

# Rango explícito (desde ETL/SSIS)
AppConsumoCubos_MOVXPRO_LOG.exe f_ini 20260501 f_fin 20260508

# Solo fecha inicio → hasta hoy
AppConsumoCubos_MOVXPRO_LOG.exe f_ini 20260501

# Solo fecha fin → desde hoy-30días hasta esa fecha
AppConsumoCubos_MOVXPRO_LOG.exe f_fin 20260508

# Días hacia atrás desde hoy
AppConsumoCubos_MOVXPRO_LOG.exe dias 7

# Sin args → hoy - DiasAtrasDefault (10) días hasta hoy
AppConsumoCubos_MOVXPRO_LOG.exe


*/