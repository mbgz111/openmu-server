# MU Trueborn

Strumenti e dati di MU Trueborn sopra OpenMU.

## tools/MuTrueborn.MomuImport

Legge la cartella `Data` di un pacchetto server MOMU (solo file di configurazione
in chiaro) e scrive un catalogo JSON: oggetti, mostri, spawn, gate, impostazioni
mappa e regole di drop. Gli oggetti tengono gli stessi group/number Webzen di MOMU,
così la futura migrazione del database non deve rinumerare nulla.

```
dotnet run --project trueborn/tools/MuTrueborn.MomuImport -- <cartella Data> <catalogo.json> [--new-items 0|1]
```

Il catalogo contiene dati MOMU e non va messo nel repository.
