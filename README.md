



### Compado BASH .para publicar 

dotnet publish -c Release -r win-x64 -p:PublishSingleFile=true --self-contained false



`Para inicializar la APP`

Formas de llamarlo

### Rango explícito (desde ETL/SSIS)
AppConsumoCubos_MOVXPRO_LOG.exe f_ini 20260501 f_fin 20260508

### Solo fecha inicio → hasta hoy
AppConsumoCubos_MOVXPRO_LOG.exe f_ini 20260501

### Solo fecha fin → desde hoy-30días hasta esa fecha
AppConsumoCubos_MOVXPRO_LOG.exe f_fin 20260508

### Días hacia atrás desde hoy
AppConsumoCubos_MOVXPRO_LOG.exe dias 7

### Sin args → hoy - DiasAtrasDefault (10) días hasta hoy
AppConsumoCubos_MOVXPRO_LOG.exe

 
## Publicar APP en ejecutable 
 dotnet publish -c Release -o .\publish
