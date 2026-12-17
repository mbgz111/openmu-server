# OPEN-MU

Strumenti e dati del progetto OPEN-MU (OpenMU portato verso la Season 22).

## tools/OpenMuS22.MomuImport

Legge la cartella `Data` di un pacchetto server MOMU (solo file di configurazione
in chiaro) e scrive un catalogo JSON: oggetti, mostri, spawn, gate, impostazioni
mappa e regole di drop. Gli oggetti tengono gli stessi group/number Webzen di MOMU,
così la futura migrazione del database non deve rinumerare nulla.

```
dotnet run --project openmu-s22/tools/OpenMuS22.MomuImport -- <cartella Data> <catalogo.json> [--new-items 0|1]
```

Il catalogo contiene dati MOMU e non va messo nel repository.

## tools/OpenMuS22.MomuApply

Porta nella configurazione di OpenMU i valori del catalogo per l'equipaggiamento
(gruppi oggetto 0-11: armi, scudi, armature, più le ali del gruppo 12) e per i mostri. Cambia solo ciò che
OpenMU ha già: opzioni, skill e tabelle restano quelle di OpenMU, i numeri seguono
MOMU. Porta anche gli spawn fissi delle mappe che OpenMU ha (quelli di eventi e
invasioni restano), i gate d'ingresso con le loro uscite e il moltiplicatore di
esperienza delle mappe, e le regole di drop di ItemDrop.xml (un gruppo di drop per
riga; sulle mappe con regole proprie sostituiscono i gruppi casuali di OpenMU, lo
zen resta). Tutto il resto finisce nel resoconto per i passi successivi.

```
dotnet run --project openmu-s22/tools/OpenMuS22.MomuApply -- <catalogo.json> <resoconto.md>             # prova a secco, in memoria
dotnet run --project openmu-s22/tools/OpenMuS22.MomuApply -- <catalogo.json> <resoconto.md> --database  # salva nel database
```

Con `--database` usa `ConnectionSettings.xml` (o `DB_HOST`, `DB_ADMIN_USER`, `DB_ADMIN_PW`).
Fare un backup prima e riavviare i server dopo. Una seconda esecuzione non cambia nulla.
