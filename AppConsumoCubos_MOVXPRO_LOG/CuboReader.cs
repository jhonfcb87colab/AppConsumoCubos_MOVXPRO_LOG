using Microsoft.AnalysisServices.AdomdClient;
using System.Data;

// ─── Lectura del cubo OLAP ────────────────────────────────────────────────────
// Encapsula la conexión ADOMD, la construcción del MDX y la extracción de filas.
// LeerFecha devuelve null cuando el cubo no tiene datos para ese día (FieldCount = 0).
sealed class CuboReader : IDisposable
{
    readonly AdomdConnection _conn;
    readonly string          _cubo;

    public CuboReader(OlapConfig cfg)
    {
        _cubo = cfg.Cube;
        _conn = new AdomdConnection(
            $"Provider=MSOLAP;Data Source={cfg.Server};Initial Catalog={cfg.Database};Integrated Security=SSPI;");
    }

    public void Open()
    {
        _conn.Open();
        Console.WriteLine($"Conectado al cubo: {_cubo}");
    }

    // Retorna null si NON EMPTY eliminó todos los datos (reader sin esquema).
    public DataTable? LeerFecha(int anio, int mes, int dia)
    {
        using var cmd    = new AdomdCommand(BuildMdx(anio, mes, dia), _conn);
        using var reader = cmd.ExecuteReader();

        if (reader.FieldCount == 0) return null;

        // Resolver índices por nombre exacto — inmune a columnas extra del reader ADOMD.
        // [PROCESO_CONCEPTO].[PROCESO_CONCEPTO] es jerarquía multinivel (Nombre Proceso → Nombre Concepto)
        // y expone [06] como nivel padre extra; por eso se omite [06] y se mapea por nombre.
        // Columnas [00]-[02]: Año, Dia, MesDelAño — se usan los parámetros C# en su lugar.
        int ordCPL        = reader.GetOrdinal("[DIM_GEOGRAFIA_PE_ZONA_GEO].[NOMBRE CPL].[NOMBRE CPL].[MEMBER_CAPTION]");                              // [03]
        int ordRegional   = reader.GetOrdinal("[DIM_GEOGRAFIA_PE_ZONA_GEO].[NOMBRE REGIONAL].[NOMBRE REGIONAL].[MEMBER_CAPTION]");                    // [04]
        int ordUEN        = reader.GetOrdinal("[UEN PROD SUBP].[NOMBRE UEN].[NOMBRE UEN].[MEMBER_CAPTION]");                                          // [05]
        // [06] = [PROCESO_CONCEPTO].[PROCESO_CONCEPTO].[Nombre Proceso] — nivel padre extra (omitido)
        int ordConcepto   = reader.GetOrdinal("[PROCESO_CONCEPTO].[PROCESO_CONCEPTO].[Nombre Concepto].[MEMBER_CAPTION]");                            // [07]
        int ordProceso    = reader.GetOrdinal("[PROCESO_CONCEPTO].[Nombre Proceso].[Nombre Proceso].[MEMBER_CAPTION]");                               // [08]
        int ordModoPago   = reader.GetOrdinal("[MODO PAGO].[MODO PADO].[MODO PADO].[MEMBER_CAPTION]");                                               // [09]
        int ordZona       = reader.GetOrdinal("[ZONA_URBANA].[Nombre Zona Urba].[Nombre Zona Urba].[MEMBER_CAPTION]");                                // [10]
        int ordCategoria  = reader.GetOrdinal("[CATEGORIA ZONA URBANA].[NOMBRE CATEGORIA ZONA URBA].[NOMBRE CATEGORIA ZONA URBA].[MEMBER_CAPTION]"); // [11]
        int ordHora       = reader.GetOrdinal("[HORAS].[HORA].[HORA].[MEMBER_CAPTION]");                                                              // [12]
        int ordJornada    = reader.GetOrdinal("[HORAS].[JORNADA].[JORNADA].[MEMBER_CAPTION]");                                                        // [13]
        int ordPlaca      = reader.GetOrdinal("[VEHICULOS].[PLACA VEHICULO].[PLACA VEHICULO].[MEMBER_CAPTION]");                                      // [14]
        int ordTiempo     = reader.GetOrdinal("[TIEMPO_ENTREGA_ENVIO].[Nombre Tiempo].[Nombre Tiempo].[MEMBER_CAPTION]");                             // [15]
        int ordEstado     = reader.GetOrdinal("[ESTADO FISICO ENV].[NOMBRE ESTADO FISICO].[NOMBRE ESTADO FISICO].[MEMBER_CAPTION]");                  // [16]
        int ordEntrega    = reader.GetOrdinal("[DIM CARACTERISTICAS ENTREGA].[Modo Entrega].[Modo Entrega].[MEMBER_CAPTION]");                        // [17]
        int ordOperativo  = reader.GetOrdinal("[OPERATIVOS].[Nombre Operativo].[Nombre Operativo].[MEMBER_CAPTION]");                                 // [18]
        int ordManeja     = reader.GetOrdinal("[MANEJA_CLIENTE].[MANEJA CLIENTE].[MANEJA CLIENTE].[MEMBER_CAPTION]");                                 // [19]
        int ordCliente    = reader.GetOrdinal("[CLIENTES].[NOMBRE CLIENTE].[NOMBRE CLIENTE].[MEMBER_CAPTION]");                                       // [20]
        int ordGuias      = reader.GetOrdinal("[Measures].[Cantidad Guias]");                                                                         // [21]
        int ordEnvios     = reader.GetOrdinal("[Measures].[Cantidad Envios]");                                                                        // [22]

        var dt = CrearEsquema();
        var fechaCarga = DateTime.Now;

        while (reader.Read())
        {
            var rawG = reader.GetValue(ordGuias);
            var rawE = reader.GetValue(ordEnvios);

            dt.Rows.Add(
                anio, mes, dia,
                NullSafe(reader[ordCPL]),
                NullSafe(reader[ordRegional]),
                NullSafe(reader[ordUEN]),
                NullSafe(reader[ordConcepto]),
                NullSafe(reader[ordProceso]),
                NullSafe(reader[ordModoPago]),
                NullSafe(reader[ordZona]),
                NullSafe(reader[ordCategoria]),
                NullSafe(reader[ordHora]),
                NullSafe(reader[ordJornada]),
                NullSafe(reader[ordPlaca]),
                NullSafe(reader[ordTiempo]),
                NullSafe(reader[ordEstado]),
                NullSafe(reader[ordEntrega]),
                NullSafe(reader[ordOperativo]),
                NullSafe(reader[ordManeja]),
                NullSafe(reader[ordCliente]),
                rawG is DBNull ? DBNull.Value : (object)Convert.ToDecimal(rawG),
                rawE is DBNull ? DBNull.Value : (object)Convert.ToDecimal(rawE),
                fechaCarga
            );
        }

        return dt;
    }

    public void Dispose() => _conn.Dispose();

    // ─── MDX dinámico ────────────────────────────────────────────────────────
    // Con $$""" las llaves simples { } son literales (MDX), y {{expr}} es interpolación C#
    string BuildMdx(int anio, int mes, int dia) => $$"""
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
            [PROCESO_CONCEPTO].[Nombre Proceso].&[SALIDA A ZONA URBANA],
            [PROCESO_CONCEPTO].[Nombre Proceso].&[CONTROL DE INVENTARIOS],
            [PROCESO_CONCEPTO].[Nombre Proceso].&[SALIDA A REGIONAL]
        }
    )
        ON COLUMNS FROM (
            SELECT ({ [TIEMPO].[Dia].&[{{dia}}] })
            ON COLUMNS FROM (
                SELECT ({ [TIEMPO].[MONTH OF YEAR].&[{{mes}}] })
                ON COLUMNS FROM (
                    SELECT ({ [TIEMPO].[Año].&[{{anio}}] })
                    ON COLUMNS FROM [{{_cubo}}]
                )
            )
        )
    )
    WHERE ( [TIEMPO].[MONTH OF YEAR].&[{{mes}}] )
    CELL PROPERTIES VALUE
""";

    static DataTable CrearEsquema()
    {
        var dt = new DataTable();
        dt.Columns.Add("Anio",               typeof(int));
        dt.Columns.Add("Mes",                typeof(int));
        dt.Columns.Add("Dia",                typeof(int));
        dt.Columns.Add("NombreCPL",          typeof(string));
        dt.Columns.Add("NombreRegional",     typeof(string));
        dt.Columns.Add("NombreUEN",          typeof(string));
        dt.Columns.Add("NombreConcepto",     typeof(string));
        dt.Columns.Add("NombreProceso",      typeof(string));
        dt.Columns.Add("ModoPago",           typeof(string));
        dt.Columns.Add("ZonaUrbana",         typeof(string));
        dt.Columns.Add("CategoriaZona",      typeof(string));
        dt.Columns.Add("Hora",               typeof(string));
        dt.Columns.Add("Jornada",            typeof(string));
        dt.Columns.Add("PlacaVehiculo",      typeof(string));
        dt.Columns.Add("TiempoEntrega",      typeof(string));
        dt.Columns.Add("EstadoFisico",       typeof(string));
        dt.Columns.Add("ModoEntrega",        typeof(string));
        dt.Columns.Add("NombreOperativo",    typeof(string));
        dt.Columns.Add("ManejaCliente",      typeof(string));
        dt.Columns.Add("NombreCliente",      typeof(string));
        dt.Columns.Add("CantidadGuias",      typeof(decimal));
        dt.Columns.Add("CantidadEnvios",     typeof(decimal));
        dt.Columns.Add("FechaCarga",         typeof(DateTime));
        return dt;
    }

    static object NullSafe(object value) =>
        value is null || value is DBNull ? DBNull.Value : value;
}
