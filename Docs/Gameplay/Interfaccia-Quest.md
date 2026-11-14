# Analisi dei fossili virtuali — 13 novembre 2026

## Come si usa

1. Prendere un fossile emerso con una delle due mani. Soltanto durante la presa
   compare vicino al controller **Premi A per analizzare**. A mani vuote o con
   il solo piccone, A non apre schermate. Puntare un reperto da lontano non basta:
   deve essere selezionato da una delle mani XR (vale anche la presa a distanza).
2. Premere A destro. Il pannello compare e una copia visiva delle ossa si muove
   dalla posizione del reperto al riquadro del modello, riducendosi e ruotando.
   Durante il trasferimento i pulsanti di analisi e rotazione sono disabilitati.
3. Al termine parte l'analisi. Ruotare il modello con grilletto/trascinamento,
   stick sopra il modello o frecce. Reset ripristina l'orientamento iniziale.
   La chat propone tre domande: **Com'era da vivo?**, **Come lo sappiamo?** e
   **Raccontami una curiosità**. Si possono scegliere in qualsiasi ordine;
   ciascuna viene disabilitata dopo una risposta riuscita. Non ci sono domande libere.
   **Analizza reperto** permette di ritentare soltanto un'analisi iniziale fallita;
   dopo l'introduzione il pulsante di ritentativo scompare.
4. Dopo A si può lasciare il Grip: il fossile resta in custodia e la chat resta
   aperta. Anche una pressione del Grip durante la lettura non lascia il pezzo.
   **B destro/Chiudi** chiude il pannello; X sinistro/Centra lo ricentra.
5. Alla chiusura il fossile torna visibile, ancora equipaggiato. Una nuova
   pressione del **Grip della mano che lo tiene** lo lascia. Se il Grip era
   premuto al momento di B, rilasciarlo e poi premerlo di nuovo. Fino al rilascio
   di questa pressione si blocca una nuova presa, evitando di riafferrare il
   pezzo immediatamente. Gli altri fossili continuano a usare la normale presa
   mantenendo premuto il Grip, finché non vengono aperti nell'analisi.

Durante la consultazione si sospende la selezione XR, si nascondono i renderer
originali e si ferma la fisica del reperto; il pannello usa copie senza collider.
La sessione appartiene al fossile, quindi un controller che si disattiva o perde
la connessione non chiude la chat e non annulla la domanda in corso. Alla
chiusura il reperto torna equipaggiato; se la mano è assente, attende il suo
ritorno senza cadere. Non vengono usate interazioni manuali XRI.
Chiudendo, disattivando lo scanner o interrompendo l'animazione,
la visibilità originale viene ripristinata. La camera non viene animata.
La locomozione e la manipolazione a distanza degli oggetti sono sospese durante
la lettura; tracking della testa e gravità restano attivi. Mediatori di input e
raggi XRI restano attivi per click, hover, trascinamento e scorrimento del Canvas.

## Quali fossili sono ancora da analizzare

I reperti emersi non analizzati hanno una sovrapposizione olografica ciano:
linee animate, bordo luminoso e piccole variazioni d'intensità. Non cambia i
materiali originali e non aggiunge collider. L'effetto non appare durante
l'emersione sotterranea, sui pezzi montati o sulle copie nel pannello.

**Analizzato** significa che è arrivata una risposta IA riuscita, non che è
stato premuto A. Errori di rete, chiave mancante e annullamenti non completano
l'analisi. Alla prima risposta riuscita il reperto conserva una descrizione e
perde l'effetto; riprendendolo, l'hint propone di rivedere l'analisi.
Ogni istanza di fossile conserva in memoria l'introduzione, le domande con
risposta riuscita e il loro ordine. Alla riapertura viene ricostruita tutta la
chat senza chiamate automatiche e restano disponibili soltanto le domande
non completate. Dopo tutte e tre, la chat è consultabile in sola lettura.

La chiusura durante una richiesta la annulla: la domanda non viene consumata.
Anche errori e timeout lasciano la domanda ritentabile. I messaggi di errore e
le richieste rimaste senza risposta sono temporanei e non vengono aggiunti allo
storico riuscito né inviati come contesto al modello. Ogni domanda successiva
riceve l'intero storico di quel fossile, inclusa l'introduzione; nessuno scambio
passa a un altro reperto. Tutto dura solo nella partita corrente, senza file,
PlayerPrefs o salvataggi. Il normale requisito di tenere un reperto non montato
per aprire il pannello resta valido.

## Prefab Canvas: installazione e modifica

Il pannello e un prefab uGUI World Space:
`Assets/Prefabs/UI/FossilAnalysisCanvas.prefab`. Museum non viene modificata
alla creazione del prefab. Per installarlo, fuori da Play:

1. Trascinare una sola istanza del prefab nella scena Museum.
2. Usare **Tools > FossilAR > Collega Canvas analisi**.
3. Controllare il risultato e salvare Museum con Ctrl+S. Ctrl+Z annulla il collegamento.

Il comando mette il Canvas sotto il sistema FossilAnalysis esistente, collega
camera, scanner e rig, rimuove UIDocument/UIRenderer dal vecchio contenitore
e prepara un unico EventSystem con XR UI Input Module. Provider, System Prompt,
profili, storico dei fossili e modelli non vengono riscritti. Non eliminare
FossilAnalysis: contiene ancora il manager IA e lo scanner. Non aggiungere un
secondo sistema di analisi o un secondo XR Origin.

Aprire il prefab in Prefab Mode per cambiare pannelli, colori, testi e pulsanti:
sono GameObject con Image, Button, ScrollRect e TextMeshPro. Il componente
FossilMuseumView contiene i riferimenti espliciti; conservarli quando si
rinominano gli oggetti. Il Template messaggio e un esempio modificabile del
layout: a runtime viene nascosto e clonato per ciascun messaggio. Cambiare il
testo dimostrativo non modifica i prompt IA.

Il prefab misura 1440 x 960 unita Canvas, con scala 0,001: 1,44 x 0,96 metri.
Il contenitore FossilAnalysis usa Distance 1,5 m e Panel Scale 1. Il pannello
resta fermo nel mondo dopo l'apertura; X lo ricentra, senza animare la camera.
Il corpo dei messaggi ha dimensione fissa 32, senza riduzione automatica;
i tre approfondimenti sono sempre visibili in verticale. Le conversazioni
lunghe scorrono invece di rimpicciolire il testo. Ogni risposta si apre dalla
sua prima riga. Pulsanti da almeno 60 unita Canvas, circa 6 cm.

I testi sono disegnati direttamente con TMP SDF: non passano piu attraverso
la vecchia texture globale 1200 x 720. La sola anteprima 3D usa una texture
quadrata di 768 x 768, aggiornata solo quando cambia, fino a 30 volte al secondo.
**Presentation > Preview Resolution** consente 512 per ridurre il carico o
1024 per una prova di maggiore dettaglio; il valore non governa il testo.
Il profilo Android attuale usa Render Scale 0,8 e MSAA 4x: sono conservati
per non aumentare il costo dell'intera scena senza misure sul visore.
Confrontare 0,8 e 1,0 solo controllando FPS e tempo GPU nella build installata.
Foveation e risoluzione dinamica richiedono una taratura separata sul dispositivo.
Non e stata aggiunta una camera UI a pieno schermo ne un compositor layer.

Consegna verificata con 34 controlli nativi Unity, inclusi raycast/drag e
collegamento al rig di una copia preview di Museum. Compilazione Editor e
Player superata. I controlli non sono misure di FPS o nitidezza nel Quest 3:
quelle vanno fatte sulla build dopo il posizionamento del prefab.

I vecchi asset UXML/USS/PanelSettings restano referenziati dalla versione di
Museum non ancora migrata. Il nuovo prefab non li usa; il collegamento rimuove
il componente che li referenzia nella scena. Non usarli per modificare il Canvas.
## Modificare gli effetti del reperto da Unity, senza codice

Selezionare **FossilAnalysis** nella Hierarchy. In **Fossil Model Scanner**,
aprire il riferimento **Presentation**:
`Assets/Settings/Analysis/FossilAnalysisSettings.asset`.

| Campo | Cosa cambia |
| --- | --- |
| Analyse Hint / Reviewed Hint | Testo prima e dopo l'analisi |
| Hint Offset | Posizione vicino al controller, in metri rispetto all'orientamento della testa |
| Hint Size / Font Size / colori | Dimensioni fisiche e leggibilità |
| Transfer Duration | Durata del viaggio; iniziale 0,75 s |
| Transfer Arc | Altezza dell'arco; iniziale 10 cm |
| Transfer Ease | Curva della velocità, da 0 a 1 |
| Hologram Material | Materiale condiviso dagli otto prefab |
| Preview Resolution | Risoluzione della sola anteprima 3D, iniziale 768 |

Aprire `Assets/Materials/Analysis/UnanalysedHologram.mat` per cambiare **Colore
luminoso**, **Intensita**, densità/spessore/velocità delle linee, concentrazione
del contorno e interferenza. Un solo materiale governa tutti i reperti.
Le modifiche fatte in Play vanno riportate fuori da Play se Unity le ripristina.
Per iniziare, provare una durata di 1,2 s e poi tornare a 0,75 s: è un modo
semplice di vedere cosa governa la curva senza toccare la logica.

Su Fossil Museum Preview, Distance e Panel Scale controllano distanza e
dimensione del pannello. I riferimenti Hands e Suspend While Open fanno parte
dei collegamenti al rig: non occorre modificarli per cambiare l'aspetto.

## Dove intervenire nel codice

I percorsi degli script seguenti partono da `Assets/Scripts/`.

| File | Responsabilità e punto da leggere |
| --- | --- |
| Analysis/FossilModelScanner.cs | FindHeld sceglie il fossile; Scan apre e avvia il trasferimento; Ask gestisce la richiesta e il completamento; ReleaseSpecimen ripristina la visibilità |
| Analysis/FossilAnalysisGripSession.cs | Custodia e fisica del reperto durante la chat, riaggancio alla mano anche dopo una disconnessione, rilascio al successivo Grip e ripristino degli input |
| Analysis/FossilDialogueSession.cs | Catalogo delle tre domande, storico completo e disponibilità per ciascun reperto; CreateHistory ricostruisce il contesto IA |
| Analysis/FossilAnalysisSettings.cs | Parametri esposti nell'asset Presentation |
| UI/Analysis/FossilAnalysisHint.cs | Creazione, testo e posizione del suggerimento |
| UI/Analysis/FossilAnalysisVisual.cs | Copie delle mesh con materiale olografico; LateUpdate decide quando mostrarle |
| UI/Analysis/FossilAnalysisTransfer.cs | Tick interpola posizione, rotazione e scala fino al riquadro del modello |
| UI/Analysis/FossilModelPreview.cs | Copia delle sole mesh, centratura e render della preview locale; non acquisisce immagini per l'IA |
| UI/Analysis/FossilMuseumPreview.cs | Comandi del pannello, coordinate del riquadro e sospensione/ripristino degli input |
| UI/Analysis/FossilModelViewport.cs | Eventi pointer e drag uGUI per ruotare il modello con il raggio XR |
| UI/Analysis/FossilChatMessage.cs | Riferimenti del template dei messaggi nel prefab |
| UI/Analysis/FossilMuseumView.cs | Messaggi, pulsanti e blocco dei controlli durante il trasferimento |
| AI/LLMManager.cs / AI/AIProvider.cs | Scelta esplicita del provider, Analyze con prompt testuale e storico fornito dal reperto; SendChat inoltra a ILLMClient |
| AI/GroqClient.cs / AI/GoogleAIStudioClient.cs | Endpoint, credenziali e modello; Google usa l'endpoint compatibile OpenAI con thinking configurabile |
| AI/ChatCompletionClient.cs | Trasporto comune solo testo: UnityWebRequest, parsing Newtonsoft, annullamento, durata e token |
| AI/ILLMClient.cs / AI/OllamaData.cs | Interfaccia e tipo messaggio ripresi da The Guest; OllamaMessage conserva il nome del sorgente |

`Assets/Scripts/Excavation/FossilAssemblyPiece.cs` possiede la `Dialogue` non
serializzata. IsAnalyzed e AnalysisSummary derivano dalla sua introduzione.
`TryComplete` viene chiamato solo dopo una risposta riuscita della richiesta
ancora valida: duplicati, risposte vuote e domande fuori stato non consumano slot.
Il campo Analysis Profile collega `FossilAnalysisProfile.cs`, sul modello dei
profili di The Guest. Gli otto prompt si modificano negli asset
`Assets/Settings/Analysis/FossilProfiles`. Il comportamento comune della guida si
modifica in **FossilAnalysis → LLM Manager → System Prompt** (`AISettings`).
Lo scanner passa il contesto del profilo al manager, che antepone le istruzioni
generali in un unico messaggio system a ogni analisi e approfondimento.
Cambiare il System Prompt modifica le istruzioni delle richieste successive,
conservando chat e domande completate. Lo stesso vale cambiando provider o modello.
Il prompt guida una conversazione naturale, come con un esperto accanto al
visitatore, senza attribuire al modello capacità visive o dettagli non forniti.
`Assets/Shaders/FossilUnanalysed.shader` disegna linee, bordo e interferenze:
Vert prepara le coordinate, Frag calcola la luminosità.

Le etichette e i testi completi delle domande hanno un'unica fonte in
`FossilDialogueSession.GetLabel/GetPrompt`; la UI invia l'identificativo della
domanda e mostra un contatore delle tre risposte. Le istruzioni sono comuni,
contestualizzate dal profilo del fossile e dalla conversazione già svolta.
Per cambiare disposizione e stile, aprire il prefab Canvas e modificare i
suoi componenti uGUI. Conservare i riferimenti nel componente FossilMuseumView. Il flusso è: presa → hint → A → trasferimento
→ richiesta IA → stato analizzato → B ripristina l'originale equipaggiato →
nuova pressione Grip lo lascia.

## Collegamenti e limiti

Museum contiene il sistema IA. Per collegare il nuovo Canvas usare la procedura
descritta sopra; il comando non salva automaticamente la scena o i prefab dei fossili.

Non si usano immagini reali né passthrough. All'IA sono inviati solo il prompt
testuale del reperto, la domanda e tutto lo storico riuscito di quel reperto
(introduzione e fino a tre approfondimenti); nessun rendering.
Le configurazioni locali Google AI Studio e Groq sono descritte in [SetupOtherPC](../Setup/SetupOtherPC.md).
Viewer/animazione non richiedono rete. Il timeout online è 90 secondi.
Rotazione, leggibilità dell'hint, intensità dell'effetto e costo GPU devono
essere confermati sul Quest.
