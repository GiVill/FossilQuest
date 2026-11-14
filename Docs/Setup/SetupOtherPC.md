# Continuare su un altro PC

## Consegna del 14 novembre 2026

Il branch di lavoro è `mvp`, remoto `origin`:
`https://github.com/GiVill/FOSSILREVIVE-AR.git`.
Il commit locale deve essere seguito dal push prima di partire: il solo commit
non rende disponibili i file sul portatile. Salvare prima le modifiche aperte
in Unity e Blender; Git trasferisce soltanto i file salvati su disco.

Sul portatile installare Git e Git LFS. Per una copia già in modalità manuale,
con directory di lavoro pulita e branch `mvp`, dalla radice:

```powershell
& ./Tools/Maintenance/git-manual.ps1 lfs install --local
if ($LASTEXITCODE -ne 0) { throw 'Installazione Git LFS non riuscita' }
& ./Tools/Maintenance/git-manual.ps1 pull --ff-only origin mvp
if ($LASTEXITCODE -ne 0) { throw 'Aggiornamento del progetto non riuscito' }
& ./Tools/Maintenance/git-manual.ps1 lfs pull origin
if ($LASTEXITCODE -ne 0) { throw 'Download degli asset LFS non riuscito' }
```

Per un nuovo clone selezionare `mvp`, scaricare gli oggetti LFS e applicare
manualmente `Tools/Maintenance/set-git-manual-mode.ps1 -Apply` prima di aprire
il progetto nelle integrazioni automatiche. Vedi [GitManualMode.md](GitManualMode.md).
Completare download di pacchetti e importazione Unity prima di rimanere offline.
Le richieste IA richiedono comunque Internet.

Sono inclusi documentazione, tool operativi e sorgenti Blender correnti.
Le 19 ricette storiche esterne restano facoltative e vanno copiate separatamente.
Le chiavi Google/Groq non sono nel commit: trasferire privatamente i file
locali indicati sotto oppure ricrearli dai template. Il token locale del
debugger Meta è lasciato vuoto nell'asset condiviso; il debugger è disabilitato.

La scena salvata usa ancora il pannello precedente. Per proseguire la migrazione,
posizionare `Assets/Prefabs/UI/FossilAnalysisCanvas.prefab` in Museum e usare
**Tools → FossilAR → Collega Canvas analisi**, quindi salvare la scena dopo
aver verificato il risultato. Non rigenerare fossili, scala o collider.
Le prove su Quest e la build Android restano da eseguire: stato e limiti in
[ProjectStatus.md](../ProjectStatus.md).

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

## Provider IA e credenziali private

Copiare il template del servizio che si vuole usare e inserire la propria chiave:

| Template | Configurazione locale |
| --- | --- |
| `Docs/Setup/GoogleAIStudioCredentials.example.json` | `Assets/Resources/Local/GoogleAIStudioCredentials.json` |
| `Docs/Setup/GroqCredentials.example.json` | `Assets/Resources/Local/GroqCredentials.json` |

La cartella Local e i relativi meta sono ignorati. Entrambe le configurazioni
sono presenti sul PC attuale; non viaggiano con il commit. Serve soltanto la
chiave del provider selezionato.

Nel prototipo questa risorsa viene inclusa nella build per le richieste dal
Quest: conservare le build che la contengono per uso privato. Non inserire
la chiave nei sorgenti, nelle scene o nei prefab. Il campo temporaneo non viene serializzato.

Selezionare **FossilAnalysis → LLM Manager**: provider, modello del provider,
thinking e budget token sono tutti qui. I client contengono solo il trasporto.
La scena mantiene `gemma-4-31b-it`; il valore predefinito per nuove configurazioni
è `gemma-4-26b-a4b-it`. Groq mantiene `qwen/qwen3.8-27b`.
Se mancano i client, usare **Configura client Google AI Studio e Groq**;
in Play sono aggiunti automaticamente. Non ripetere la preparazione dell'analisi.

Le credenziali vengono cercate in ordine: override di sessione impostato nel
manager, variabile d'ambiente `GEMINI_API_KEY` / `GROQ_API_KEY`, file Resources
locale indicato sopra. Riavviare Unity/Hub dopo aver cambiato l'ambiente del
processo. Nessun parser `.env` è incluso: il file da solo non viene caricato.
Guida al refactor, API per la futura UI e ricerca sul salvataggio:
[AIConfiguration.md](AIConfiguration.md).

Il vecchio componente OpenRouter è sostituito conservando il GUID. Gli ID
salvati vengono convertiti nel formato Google: `google/gemma-4-31b-it:free`
diventa `gemma-4-31b-it`, conservando la scelta precedente. Per confrontare la
variante MoE selezionare `gemma-4-26b-a4b-it`; per Flash-Lite usare l'ID stabile
`gemini-3.1-flash-lite`. Thinking Mode e Max Output Tokens sono nello stesso
Inspector del manager. `Minimal` disattiva il thinking di Gemma 4; per i modelli
Flash compatibili riduce il ragionamento, senza garantire una latenza fissa.

Endpoint comune OpenAI: `https://generativelanguage.googleapis.com/v1beta/openai/chat/completions`.
Il trasporto resta UnityWebRequest, con parsing Newtonsoft Json 3.2.2 già
presente e dichiarato direttamente nel manifest. Nessun SDK Google o
Firebase aggiunto. Android Internet Access è impostato su Require.

Ogni prefab Fossil_* ha **Fossil Assembly Piece → Analysis Profile** già assegnato.
Per cambiare le istruzioni interne, aprire il relativo asset in
`Assets/Settings/Analysis/FossilProfiles` e modificare **Prompt**.
Per nuovi fossili: Create → FossilAR → Fossil Analysis Profile, compilare il
prompt e assegnare l'asset al prefab. Il profilo non viene mostrato nella chat;
viene inviato come messaggio system, seguito dalla domanda del giocatore.
Il modello 3D rimane un'anteprima locale e ruotabile: nessuna cattura o immagine
viene inviata alle API.

Il manager seleziona un solo client tramite ILLMClient, senza fallback fra
servizi. Ogni fossile possiede il proprio storico completo nella partita:
introduzione e tre domande preimpostate, disabilitate dopo una risposta riuscita.
La chiusura conserva tutto; alla riapertura si ritrovano chat e domande rimaste,
senza nuove richieste automatiche. Errori e annullamenti non consumano domande.
Cambiare provider/modello non cancella gli scambi del reperto. Per cambiare
provider durante Play, attendere la fine della richiesta o chiudere prima il pannello.

Il pulsante **Test provider selezionato - solo testo** funziona in Play e invia
una richiesta reale al servizio scelto, senza aggiungerla alla chat del fossile.
Il campo API Key del manager è un override per il provider selezionato, solo in
Play e non serializzato. Svuotarlo ripristina la ricerca ambiente/file locale.

Il manager mostra durata, HTTP e token di ingresso/uscita dell'ultima richiesta;
la Console conserva la durata senza stampare chiavi o conversazioni. Il test
OK controlla solo la connessione: per confrontare i modelli sullo stesso fossile
ripartire con una nuova partita e la medesima domanda. Il pulsante Analizza non
rigenera introduzioni già riuscite. I prompt rimangono nei profili.

I limiti effettivi dipendono dal modello e dal progetto Google, non dalla
singola chiave. Si misurano soprattutto in richieste/minuto (RPM), token di
ingresso/minuto (TPM) e richieste/giorno (RPD). Il pulsante **Apri utilizzo e
limiti Google AI Studio** apre la dashboard: controllare lì le quote attive
del proprio progetto. Un errore 429 indica quota o limite raggiunto.
Riferimenti: [compatibilità OpenAI](https://ai.google.dev/gemini-api/docs/openai),
[Gemma e thinking](https://ai.google.dev/gemma/docs/core/gemma_on_gemini_api),
[limiti Google](https://ai.google.dev/gemini-api/docs/rate-limits).

La vecchia credenziale OpenRouter è archiviata in Logs/GoogleAIStudioMigration,
fuori da Resources e dalla build. Dopo il precedente errore 401 del 9 novembre,
l'utente ha provato Groq con successo e lo preferisce per ora.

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

Copiare anche Documents/FOSSILREVIVE_Archivio/BlenderTools_2026-10-23.zip se si vogliono conservare le 19 ricette recuperate. È esterno al progetto e non viaggia con il commit. L'indice distingue ricette e verifiche storiche dagli strumenti attuali; elenca anche i dieci script non recuperati.
