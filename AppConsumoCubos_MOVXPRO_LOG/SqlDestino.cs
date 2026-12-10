using Microsoft.Data.SqlClient;
using System.Data;

// ─── Destino SQL Server ───────────────────────────────────────────────────────
// Encapsula la conexión, la creación/truncado de la tabla staging y el BulkCopy.
sealed class SqlDestino : IDisposable
{
    const string Tabla = "[SIG_COL_LOGISTICA_DW].[TMP].[TMP_CONSUMO_CUBO_MOVXPRO]";

    readonly SqlConnection _conn;

    public SqlDestino(SqlConfig cfg)
    {
        _conn = new SqlConnection(new SqlConnectionStringBuilder
        {
            DataSource             = cfg.Server,
            InitialCatalog         = cfg.Database,
            IntegratedSecurity     = cfg.IntegratedSecurity,
            TrustServerCertificate = cfg.TrustServerCertificate
        }.ConnectionString);
    }

    public void Open()
    {
        _conn.Open();
        Console.WriteLine("Conectado a SQL Server destino.");
    }

    public void EnsureTable()
    {
        const string ddl = """
            USE [SIG_COL_LOGISTICA_DW];

            IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = 'TMP')
                EXEC('CREATE SCHEMA TMP');

            IF NOT EXISTS (
                SELECT 1 FROM sys.tables t
                JOIN sys.schemas s ON t.schema_id = s.schema_id
                WHERE t.name = 'TMP_CONSUMO_CUBO_MOVXPRO' AND s.name = 'TMP'
            )
            BEGIN
                CREATE TABLE [TMP].[TMP_CONSUMO_CUBO_MOVXPRO]
                (
                    Id                  INT IDENTITY(1,1) PRIMARY KEY,
                    Anio                INT           NOT NULL,
                    Mes                 INT           NOT NULL,
                    Dia                 INT           NOT NULL,
                    NombreCPL           NVARCHAR(200) NULL,
                    NombreRegional      NVARCHAR(200) NULL,
                    NombreUEN           NVARCHAR(200) NULL,
                    NombreConcepto      NVARCHAR(200) NULL,
                    NombreProceso       NVARCHAR(200) NULL,
                    ModoPago            NVARCHAR(100) NULL,
                    ZonaUrbana          NVARCHAR(200) NULL,
                    CategoriaZona       NVARCHAR(200) NULL,
                    Hora                NVARCHAR(50)  NULL,
                    Jornada             NVARCHAR(100) NULL,
                    PlacaVehiculo       NVARCHAR(20)  NULL,
                    TiempoEntrega       NVARCHAR(100) NULL,
                    EstadoFisico        NVARCHAR(100) NULL,
                    ModoEntrega         NVARCHAR(100) NULL,
                    NombreOperativo     NVARCHAR(200) NULL,
                    ManejaCliente       NVARCHAR(100) NULL,
                    NombreCliente       NVARCHAR(200) NULL,
                    CantidadGuias       DECIMAL(18,2) NULL,
                    CantidadEnvios      DECIMAL(18,2) NULL,
                    FechaCarga          DATETIME      NOT NULL DEFAULT GETDATE()
                );
            END

            IF NOT EXISTS (
                SELECT 1 FROM sys.columns
                WHERE object_id = OBJECT_ID('TMP.TMP_CONSUMO_CUBO_MOVXPRO') AND name = 'ManejaCliente'
            )
                ALTER TABLE [TMP].[TMP_CONSUMO_CUBO_MOVXPRO] ADD ManejaCliente NVARCHAR(100) NULL;

            IF NOT EXISTS (
                SELECT 1 FROM sys.columns
                WHERE object_id = OBJECT_ID('TMP.TMP_CONSUMO_CUBO_MOVXPRO') AND name = 'NombreCliente'
            )
                ALTER TABLE [TMP].[TMP_CONSUMO_CUBO_MOVXPRO] ADD NombreCliente NVARCHAR(200) NULL;
            """;

        using var cmd = new SqlCommand(ddl, _conn);
        cmd.ExecuteNonQuery();
    }

    public void Truncate()
    {
        using var cmd = new SqlCommand($"TRUNCATE TABLE {Tabla}", _conn);
        cmd.ExecuteNonQuery();
        Console.WriteLine($"Tabla {Tabla} truncada.");
    }

    // Mapeo por índice ordinal saltando Id (IDENTITY en posición 0 de la tabla destino).
    // DataTable[i] → SQL[i+1], así los nombres de columna en destino son irrelevantes.
    public int BulkInsert(DataTable dt)
    {
        if (dt.Rows.Count == 0) return 0;

        using var bulk = new SqlBulkCopy(_conn)
        {
            DestinationTableName = Tabla,
            BatchSize            = 5000,
            BulkCopyTimeout      = 300
        };

        for (int i = 0; i < dt.Columns.Count; i++)
            bulk.ColumnMappings.Add(i, i + 1);

        bulk.WriteToServer(dt);
        return dt.Rows.Count;
    }

    public void Dispose() => _conn.Dispose();
}
