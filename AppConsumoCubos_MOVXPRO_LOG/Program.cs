// ─── Punto de entrada ────────────────────────────────────────────────────────
// Uso:
//   Sin args                      → hoy - DiasAtrasDefault días hasta hoy
//   f_ini 20260501 f_fin 20260508 → rango explícito
//   f_ini 20260501                → desde f_ini hasta hoy
//   f_fin 20260508                → desde hoy-DiasAtrasDefault hasta f_fin
//   dias 7                        → hoy - 7 días hasta hoy

public class Program
{
    public static void Main(string[] args)
    {
        string logPath = Path.Combine(AppContext.BaseDirectory, "error.log");
        try
        {
            const string ConfigPath = @"\\t_serv-dbi01\T\App_Consumir_cubos\Mov_x_proceso_veh\config\appsettings.json";
            var cfg     = AppConfig.Load(ConfigPath);
            var appArgs = AppArgs.Parse(args, cfg.Olap.DiasAtrasDefault);

            Console.WriteLine($"Inicio: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            Console.WriteLine($"Rango:  {appArgs.FechaInicio:yyyyMMdd} → {appArgs.FechaFin:yyyyMMdd}  ({(appArgs.FechaFin - appArgs.FechaInicio).Days + 1} días)");

            using var cubo = new CuboReader(cfg.Olap);
            cubo.Open();

            using var sql = new SqlDestino(cfg.Sql);
            sql.Open();
            sql.EnsureTable();
            sql.Truncate();

            int totalFilas = 0;
            for (DateTime fecha = appArgs.FechaInicio; fecha <= appArgs.FechaFin; fecha = fecha.AddDays(1))
            {
                Console.Write($"Procesando {fecha:yyyy-MM-dd}... ");

                var dt = cubo.LeerFecha(fecha.Year, fecha.Month, fecha.Day);

                if (dt is null)
                {
                    Console.WriteLine("Sin datos para esta fecha (cubo vacío).");
                    continue;
                }

                int filas = sql.BulkInsert(dt);
                totalFilas += filas;
                Console.WriteLine($"{filas} filas insertadas.");
            }

            Console.WriteLine($"Proceso completado. Total filas: {totalFilas}  |  {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            // return limpio: los using cierran conexiones ADOMD y SQL antes de salir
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
            catch { /* si no puede escribir el log, al menos se mostró en consola */ }

            Environment.ExitCode = 1;
        }
        // El proceso termina aquí: .NET ejecuta los finalizadores y cierra
        // conexiones/recursos de los using antes de devolver el control a SSIS.
    }
}
