# Continuare su un altro PC

## File da conservare

`Assets` con tutti i `.meta`, `Packages` (manifest e lock), `ProjectSettings`,
`ArtSource`, `Tools`, `Docs`, `AGENTS.md`, `.gitattributes` e `.gitignore`.
Non rinominare i `.meta`: contengono i GUID dei collegamenti.
I modelli Blender e FBX usano Git LFS: il checkout deve contenere i binari
effettivi, non piccoli file puntatore.

`Library`, `Temp`, `Logs`, `obj`, `UserSettings`, progetti IDE generati,
`.venv` e credenziali locali sono esclusi. Unity ricrea le proprie cache.
Se una cartella generata era già versionata, `.gitignore` da solo non la
rimuove dall'indice: controllarlo nell'operazione Git manuale successiva.

## Unity

1. Installare Unity **6000.3.10f1**, con Android Build Support, SDK/NDK e OpenJDK
   per compilare sul Quest.
2. Aggiungere la cartella a Unity Hub, aprirla e attendere pacchetti/importazione.
3. Aprire `Assets/Scenes/Museum.unity`; selezionare Android quando serve.
4. Stazione, prefab e collider sono già salvati: non ricrearli e non ripetere
   la preparazione solo per cambiare PC.

Conservare le dipendenze SDK del manifest, compreso il registro Meta.
I loro strumenti non sono i test personalizzati rimossi dal progetto.

## OpenRouter privato

Copiare `Docs/OpenRouterCredentials.example.json` in
`Assets/Resources/Local/OpenRouterCredentials.json` e inserire lì la propria
chiave. La cartella Local e i relativi meta sono ignorati. Il file sul PC
attuale è mantenuto, ma non viaggia con il commit.

Nel prototipo questa risorsa viene inclusa nella build per le richieste dal
Quest: conservare le build che la contengono per uso privato. Non inserire
la chiave nei sorgenti, nelle scene o nei prefab. Il campo temporaneo usato dallo script non viene serializzato.

## Blender e collider

Usare Blender **5.2.x**, versione del sorgente attuale. I modelli esportati
sono già inclusi; Blender serve solo per modificarli. Gli script conservati
ricavano la radice dalla propria posizione, senza dipendere dal vecchio utente.

Python non serve per giocare o compilare. Per rigenerare collider installare
Python 3.10 a 64 bit ed eseguire dalla radice:

```powershell
& ./Tools/Collision/Setup-CoACD.ps1 -Python 'C:/percorso/python.exe'
```

Ricreare `.venv`, senza copiarla dal vecchio PC. Vedi [CollisionTools.md](CollisionTools.md).

## Git

La pulizia non crea commit né push. Per un repository trasferito conservare
`.git-manual`. Su un nuovo clone con `.git` leggere [GitManualMode.md](GitManualMode.md)
prima di abilitare integrazioni automatiche. Non usare `git init` sul progetto.

## Archivio facoltativo degli script storici

Copiare anche Documents/FOSSILREVIVE_Archivio/BlenderTools_2026-10-23.zip se si vogliono conservare le 19 ricette recuperate. È esterno al progetto e non viaggia con il commit. L’indice distingue ricette e verifiche storiche dagli strumenti attuali; elenca anche i dieci script non recuperati.
