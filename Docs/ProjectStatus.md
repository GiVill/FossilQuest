# Stato del progetto — 13 novembre 2026

Unity **6000.3.10f1**, URP, XR Interaction Toolkit **3.3.2**, Meta XR SDK **205**.
Target Quest; unica scena di gioco e di build: `Assets/Scenes/Museum.unity`.
La mappa delle cartelle è in [ProjectStructure.md](ProjectStructure.md).

## Ambiente e locomozione

Museo collegato alla grotta originale con un ingresso e una finestra di vetro.
Rocce separate, pavimento continuo e collider sottili. Il fondale resta sgranato
e mostra un bordo nel cielo: intervento rimandato dall'utente.

È attivo il movimento continuo con stick sinistro a **2,5 m/s**, snap di **45°**
sul destro. Salto, climb e world pulling tramite Grip sono disabilitati.
Teletrasporto con dissolvenza, punti già piazzati e prefab `TeleportPoint`
sono conservati, ma il profilo comfort non è quello corrente.
Layer Walkable, TeleportTarget e Grabbable separano appoggi, marker e reperti.
I fossili mantengono la presa a distanza XRI; il piccone usa la presa vicina fissa.
Guida: [TeleportLocomotion](Gameplay/TeleportLocomotion.md).

## Scavo e Triceratops

Un punto genera un fossile alla volta, senza ripetizioni. Dodici colpi validi
nella zona lo fanno emergere; la raccolta avvia il successivo. Nessuna deformazione
del terreno. Particelle leggere e vibrazione accompagnano i colpi.
Piccone da **95 cm**, una mano, Grip a clic per equipaggiare e lasciare.
Il rig mostra i controller, senza modelli aggiunti di mani.

Otto prefab definitivi con collider composti e incastri configurati.
**Scala approvata: non ridimensionare.** Base **2,7 × 5,2 m**.
Sagoma visibile dall'inizio, rilascio entro **35 cm** per montare il pezzo corretto.
Ordine libero, duplicati bloccati, fisica disattivata sul pezzo montato.
Al completamento: **RiseUp → Roar**, poi posa finale in piedi.
Nessun audio del ruggito assegnato; nessun salvataggio fra sessioni.
La riparazione della lista collider del torso è già applicata e confermata
dall'utente. Non rigenerare mesh, scala o collider durante un riordino.

Guide: [Excavation](Gameplay/Excavation.md),
[TriceratopsAssembly](Gameplay/TriceratopsAssembly.md),
[TriceratopsGameplay](Gameplay/TriceratopsGameplay.md).

## Analisi IA corrente

Il modello riceve testo e **nessuna immagine**. Ogni pezzo usa il proprio
`FossilAnalysisProfile` in `Assets/Settings/Analysis/FossilProfiles`.
Schema: profilo + System Prompt generale in `AISettings` → `LLMManager` →
`ILLMClient` → provider scelto. Il System Prompt è modificabile nell'Inspector
del manager e guida un dialogo naturale da visita museale; è inviato a ogni
analisi e approfondimento. Le modifiche valgono per le prossime richieste,
conservando lo storico già prodotto sui reperti.
Provider: **Google AI Studio diretto** e **Groq**; OpenRouter è sostituito.
Nessun fallback automatico. `LLMManager.Settings` è l'unica configurazione: provider,
modelli, thinking e budget token si modificano nell'Inspector del manager.
Ogni `FossilAssemblyPiece` possiede una `FossilDialogueSession` solo in memoria:
introduzione e tre domande (**Com'era da vivo?**, **Come lo sappiamo?**,
**Raccontami una curiosità**). Le domande si disabilitano dopo una risposta
riuscita, in qualsiasi ordine. La riapertura ripristina tutta la chat e le
domande rimaste, senza chiamate automatiche. L'introduzione non si rigenera;
a tre risposte restano disponibili le domande vocali. Errori/annullamenti non consumano
domande. Ogni richiesta riceve l'intero storico del reperto, isolato dagli
altri fossili e conservato anche cambiando provider/modello. Nessun salvataggio.

Google usa l'endpoint compatibile OpenAI, thinking Minimal predefinito e
`include_thoughts: false`. Il modello già scelto nella scena viene conservato;
per nuovi componenti il valore iniziale è `gemma-4-26b-a4b-it`.
Le chiavi si risolvono da override di sessione, ambiente (`GEMINI_API_KEY` /
`GROQ_API_KEY`) e infine `Assets/Resources/Local`, esclusa dalla condivisione
ma ancora inclusa nelle build private del prototipo. Nessun salvataggio di
chiavi utente implementato; architettura e fonti in [AIConfiguration](Setup/AIConfiguration.md).
La chiave Google è stata verificata; l'utente ha successivamente provato Groq
con successo, riportando maggiore velocità e stabilità, e lo preferisce per ora.
Android Internet Access è Require. Nessun SDK Google/Firebase aggiunto.

A destro apre l'analisi solo con un fossile impugnato. Viewer 3D e trasferimento
sono locali; il reperto non analizzato mostra un overlay ciano.
Con il pannello aperto, una nuova pressione prolungata di A registra una
domanda libera. Al rilascio Groq trascrive in italiano, il modello corrente
risponde in chat e Azure Speech la legge con Isabella. La configurazione della
chiave è in [AIConfiguration](Setup/AIConfiguration.md).
La versione di Museum salvata contiene ancora UIDocument/UIRenderer del pannello
precedente. Su richiesta dell'utente la migrazione Canvas si consegna come
prefab separato da posizionare manualmente: non modificare Museum automaticamente.
Il nuovo pannello usa uGUI World Space e TMP diretto, senza texture dell'intera
interfaccia. La sola anteprima 3D e mono, 768 x 768, aggiornata se cambia fino a
30 volte al secondo. Movimento e manipolazione degli oggetti vengono sospesi;
raggi e mediatori XRI restano attivi per l'interazione nativa con la UI.

La custodia dell'analisi vive sul fossile: sospende la selezione una volta,
ferma la fisica e mantiene aperta la chat anche se il controller si disconnette.
B o Chiudi ripristinano il modello; il riaggancio attende una mano attiva
e registrata. Una nuova pressione Grip consente poi il rilascio e il montaggio.
Non si usano più StartManualInteraction/EndManualInteraction per la custodia.

Guide: [Interfaccia Quest](Gameplay/Interfaccia-Quest.md),
[SetupOtherPC](Setup/SetupOtherPC.md).

## Verifiche e lavoro successivo

Il 13 novembre e stato generato `Assets/Prefabs/UI/FossilAnalysisCanvas.prefab`:
1,44 x 0,96 m, distanza iniziale 1,5 m, corpo messaggi TMP 32 senza autosizing,
tre domande visibili in verticale, chat con ScrollRect e puntamento/drag XRI.
`Tools > FossilAR > Collega Canvas analisi` collega l'istanza piazzata dall'utente
al sistema IA corrente con Undo, rimuovendo solo i vecchi componenti UI.
Il comando preserva provider e prompt e prepara un solo EventSystem XR.
Non salva la scena automaticamente. Il vecchio codice del quad, il suo shader
e il materiale non referenziato sono rimossi; gli asset UXML restano finche
Museum salvata li referenzia. Guide e cartelle restano nei percorsi correnti.

Compilazione offline Editor e Player con opzioni/riferimenti Unity superata.
Superati 34 controlli nativi Unity: rendering e layout, raycast del controller
sul pulsante previsto, drag del modello, messaggi lunghi con scorrimento,
errori e ritentativi, conservazione della chat, stato finale in sola lettura,
ripristino delle opzioni UI XR e collegamento al rig reale. Il collegamento e
stato verificato su una copia preview di Museum, con Undo ripristinato e scene
temporanee chiuse. Immagine renderizzata controllata; rifinito il padding dei
pulsanti compatti per evitare etichette a capo. Compilazione finale Editor e
Player superata. Codice temporaneo e richiesta di esecuzione rimossi da Assets;
rapporto e immagine sono soltanto nella cache Temp/CanvasDelivery. Nessuna
chiamata IA. L'impronta SHA-256 di Museum e invariata.
MSAA 4x e Render Scale Android 0,8 conservati: il confronto con 1,0 e il tempo
GPU vanno misurati nel visore, dopo l'installazione del prefab. L'utente conferma
di usare Meta Quest 3. Non sono state misurate prestazioni o nitidezza nel visore.

Il 12 novembre sono state abilitate nel profilo OpenXR Android le feature
**Meta Quest: Session** (dipendenza del passthrough già attivo) e
**Composition Layers Support** (richiesta dal pacchetto Composition Layers).
Entrambe erano disattivate e bloccavano la build nella validazione preliminare.
Verificati i valori salvati e i riferimenti del profilo Android rispetto alle
regole dei pacchetti installati. Build APK e prova sul Quest ancora da eseguire.

Le modifiche del 10 novembre hanno superato compilazione, 71 controlli del
protocollo IA con confini simulati e 26 controlli nativi Unity/XRI della custodia.
Queste verifiche non sostituiscono una prova nel visore. I codici e i rapporti
temporanei delle prove precedenti sono stati eliminati durante la pulizia.

Il refactor della configurazione IA è stato compilato separatamente contro le
assembly Unity installate (runtime e Inspector), con 22 controlli della
configurazione superati e verifica della migrazione dei valori in Museum.
Nessuna chiamata reale ai provider o prova Play/Quest eseguita per questo refactor.

L'11 novembre il System Prompt della guida è stato centralizzato e riscritto
per un dialogo da visita museale. Ricompilati tutti i sorgenti runtime e Editor
con compiler, riferimenti e opzioni Unity correnti, senza errori o warning.
Il tono delle nuove risposte resta da valutare nel gioco; nessuna chiamata API
eseguita durante questa modifica.

Il flusso delle tre domande e dello storico per reperto ha superato la
compilazione completa runtime/Editor e 38 controlli della logica di sessione
(ordine libero, isolamento, storico completo, duplicati, risposte vuote e stato
finale). Il tentativo di prova nativa UI in Unity batch si è arrestato prima
dell'esecuzione dei controlli, anche fuori dalla sandbox. Nessuna chiamata API
eseguita. Resta da provare nel visore: due domande → chiusura → altro fossile →
ritorno al primo → terza domanda → rilettura, oltre a errore/retry e chiusura
con richiesta in corso.

Da confermare sul Quest: domanda di approfondimento con disconnessione e
riconnessione del controller, resa stereo e leggibilità del pannello, intensità
dell'overlay, taratura del teletrasporto e ciclo completo fino al premio.
Fondale, audio e persistenza sono attività successive, non autorizzazioni
a implementarli automaticamente.

## Manutenzione

Codice Unity raccolto in `Assets/Scripts`; UI e impostazioni fuori dall'area MVP.
Guide suddivise in Docs, strumenti operativi esterni in Tools.
Sorgenti Blender correnti, originali, presentazioni e licenze sono conservati.
CoACD Python si ricrea su ciascun PC solo se occorre rigenerare collider.
Gli archivi storici già esterni restano in
`Documents/FOSSILREVIVE_Archivio/BlenderTools_2026-10-23` e non sono necessari al gioco.
Git è esclusivamente manuale; `.git-manual` conserva i metadati.
