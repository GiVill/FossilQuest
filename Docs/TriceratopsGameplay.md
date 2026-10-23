# Scavo, montaggio e premio del Triceratops

La scala degli asset rimane quella esistente. Il sistema utilizza gli otto prefab
in Assets/Prefabs/Fossils e le ancore Socket_* del basamento definitivo. Non
aggiunge collider alle ancore né usa i collider complessi dei fossili per cercare
un incastro: confronta il pivot del pezzo con l'ancora del suo identificativo.

## Preparazione manuale in Unity

1. Fuori da Play Mode, aprire Museum e attendere la compilazione.
2. Tools > FossilAR > Prepara puzzle Triceratops.
3. Attendere TRICERATOPS_ASSEMBLY_READY e salvare Museum con Ctrl+S.

Il comando trova TriceratopsStation nella scena aperta e:

- assegna FossilAssemblyPiece con identità e riferimento al pivot a ciascun prefab;
- verifica mesh, dimensioni, Rigidbody, XR Grab e collider degli otto prefab;
- crea materiale della guida e controller del premio se non esistono già;
- allinea il contenitore originale del puzzle a tutte le otto ancore, senza
  spostare singole ossa o modificare la geometria;
- prepara AssemblyGameplay sotto la stazione, con otto Slot_* e il premio;
- mantiene nascosti i renderer del puzzle non ancora montato e il premio animato;
- assegna tutti gli otto prefab a Dig Site > Fossil Prefabs;
- disattiva le copie di preparazione in scena collegate a quegli otto prefab,
  così la raccolta avviene dallo scavo senza duplicati già disponibili.

I collegamenti Dig Zone, Ground Collider, punti di spawn e parametri dello scavo
rimangono conservati. Il comando non salva la scena. Ctrl+Z annulla la
configurazione della scena; le identità salvate nei prefab e i due asset di
supporto rimangono. Se la preparazione fallisce, le modifiche alle identità dei
prefab vengono ripristinate. Non viene eseguita alcuna operazione Git.

Ripetere il comando aggiorna le identità e i collegamenti allo scavo, senza creare
una seconda stazione. Una configurazione già presente deve essere completa e
allineata; non viene eliminata per nascondere eventuali errori.

## Comportamento nel visore

1. Scavare e raccogliere un pezzo, come prima.
2. Portarlo vicino alla sua posizione sul basamento: entro 80 cm dal pivot
   appare una guida azzurra trasparente della sola parte corretta.
3. Avvicinare il pezzo e rilasciare la presa entro 35 cm dall'ancora. Non è
   richiesta una rotazione precisa: l'incastro ripristina la posa anatomica.
4. Il pezzo rimane montato, non è più afferrabile e i suoi collider di raccolta
   vengono disattivati. Pezzi errati o duplicati non vengono montati.
5. Le otto parti possono essere posizionate in qualsiasi ordine. Al completamento,
   dopo 0,75 secondi, il puzzle viene sostituito dal modello animato. RiseUp è
   seguito da Roar con un raccordo di 0,12 secondi, poi viene conservata la posa
   finale in piedi. Il premio parte una sola volta.

Il rilascio viene valutato dopo 0,08 secondi, per lasciare completare a XRI il
distacco dalla mano, ed entro 0,8 secondi. Un vecchio fossile caduto e rotolato
casualmente vicino alla base non viene attratto. Una selezione annullata, un
reperto mai preso o uno ancora sepolto con Grab disabilitato non si montano.

Il gioco mostra la geometria canonica Piece_* già allineata quando un fossile
viene montato. La copia libera viene disattivata sotto il relativo Slot_* solo
durante Play Mode. Questo garantisce il raccordo con la posa iniziale di RiseUp
ed evita otto corpi fisici con collider composti nell'esemplare già ricostruito.
La visualizzazione montata usa i materiali dei prefab preparati dall'utente.

## Regolazioni

- Su ciascun Slot_*: Snap Distance e Guide Distance, in metri. Cambiare solo
  questi valori se l'incastro è troppo facile o difficile; non spostare le ancore.
- Su AssemblyGameplay > Triceratops Assembly Station: Reward Delay ed eventi
  On Piece Placed (conteggio, totale) e On Assembly Completed.
- Su AssemblyGameplay > Triceratops Reward Sequence: Roar Sound facoltativo,
  On Roar Started e On Reward Finished. Il modello contiene l'animazione del
  ruggito, non un file audio. Senza Roar Sound assegnato il premio è silenzioso.

Per spostare l'insieme, usare TriceratopsStation. Base, ancore, puzzle e modello
animato devono mantenere lo stesso riferimento e la stessa scala dei prefab.

## File

- Assets/Scripts/Excavation/FossilAssemblyPiece.cs: identità, presa e rilascio.
- Assets/Scripts/Excavation/TriceratopsAssemblySocket.cs: riconoscimento, guida e posa.
- Assets/Scripts/Excavation/TriceratopsAssemblyStation.cs: conteggio e completamento.
- Assets/Scripts/Excavation/TriceratopsRewardSequence.cs: avvio e conclusione del premio.
- Assets/Scripts/Editor/Excavation/TriceratopsAssemblySetup.cs: configurazione manuale.
- Assets/Materials/Triceratops/AssemblyGuide.mat: guida condivisa, creata dal comando.
- Assets/Animations/Triceratops/Triceratops_AssemblyReward.controller: due stati e raccordo.

## Stato e prova sul Quest

Museum è già salvata con gli otto prefab e AssemblyGameplay configurati.
Il comando di preparazione conserva i controlli strutturali necessari per
applicare la configurazione, ma non avvia più una suite di test separata.
Non ripetere la preparazione solo perché si cambia PC.

Prima della pulizia sono stati superati i controlli nativi della stazione
e della rifinitura del 22 ottobre; i validatori dedicati e i report temporanei
non sono necessari per usare il gioco e sono stati rimossi dal progetto.
I dettagli del modello sono stati aggiornati negli stessi percorsi,
conservando pivot, scala, GUID e riferimenti locali delle mesh e delle clip.
Non occorre ricreare i prefab.

La prossima prova nel Quest deve coprire il ciclo completo degli otto pezzi:
emersione, presa, trasporto, guida, incastro e infine RiseUp seguito da Roar.
Verificare comfort delle distanze, continuità della posa e prestazioni.
Il progresso dura solo nella sessione corrente; non è implementato un salvataggio.
Nessun audio è assegnato al premio.
