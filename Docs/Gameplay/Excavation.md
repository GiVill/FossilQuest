# Scavo semplificato: configurazione iniziale

Il terreno rimane invariato. Una zona comune accumula colpi e fa salire un fossile alla volta. I prefab vengono estratti casualmente senza ripetizioni nella sessione; il successivo viene generato un secondo dopo la presa del precedente. Quando il gruppo di prefab è esaurito, il sistema si ferma. Non è ancora presente un salvataggio dei progressi tra sessioni.

## Dove sono i file

| Percorso | Contenuto |
| --- | --- |
| Assets/Scripts/Excavation | Logica di scavo, emersione, particelle e presa a clic |
| Assets/Prefabs/Tools/Tool_Pickaxe.prefab | Piccone definitivo da 95 cm |
| Assets/Prefabs/Fossils | Gli otto reperti definitivi del Triceratops, con identità, presa e collider |
| Assets/Resources/Excavation/DigSoil.mat | Materiale delle particelle incluso nella build |
| Assets/Scripts/Editor/Excavation | Comandi manuali per centrare reperti, generare collider convessi, allineare e preparare il puzzle; esclusi dalla build |
| Tools/Collision | Worker CoACD, dipendenze Python isolate e licenze; esclusi dalla build |
| Assets/Generated/FossilColliders | Mesh dei collider salvate quando si preme Applica |

I file sono organizzati per funzione, conservando i GUID degli asset utilizzati. Museum contiene lo scavo e il montaggio collegati agli otto prefab definitivi. Il vecchio reperto di prova, i modelli delle mani aggiunte, il generatore a sfere e il backup superato del piccone sono stati eliminati. La compilazione di verifica produce solo file temporanei, da non usare come asset.

## Preparare un prefab fossile

1. Crea un Empty chiamato, ad esempio, Fossil_Head. Scala del contenitore: uno.
2. Metti il modello fossile al suo interno. Regola la scala del modello figlio per avere dimensioni reali; usa il prefab con il fossile completo oppure un singolo macro pezzo.
3. Sulla radice aggiungi Rigidbody (Use Gravity attivo, Is Kinematic disattivato) e XR Grab Interactable. Per la collisione usa un Box Collider semplice oppure il generatore CoACD descritto sotto. I collider fisici non devono essere trigger. Eventuali Mesh Collider devono essere convessi e validi per un Rigidbody dinamico.
4. Nel Grab imposta Select Mode Single, Track Scale disattivato e assegna il collider nella lista Colliders.
5. Conserva un solo Rigidbody e un solo XR Grab Interactable sulla radice, senza altri Rigidbody/Grab nei figli. Mantieni il prefab e la geometria visibile attivi.
6. Trascina la radice in Assets/Prefabs/Fossils. Usa l'asset del Project, non l'istanza della Hierarchy, nella lista del sito. La copia usata per prepararlo può essere rimossa dalla scena.

Gli otto macro pezzi del Triceratops hanno già wrapper separati e sono assegnati allo scavo. Questi passaggi servono per preparare eventuali nuovi reperti; non usare l'intero modello animato come singolo pezzo del puzzle.

## Collider automatici CoACD

Il nuovo generatore sostituisce l'approssimazione del cranio con molte sfere. Scompone la geometria in pochi volumi convessi, calcolati sul PC prima del build. Il Quest riceve solo Mesh Collider convessi salvati: Python e CoACD rimangono fuori da Assets e non vengono inclusi nel gioco.

1. Fuori da Play Mode selezionare il contenitore di un singolo reperto, per esempio Fossil_Head. Per un prefab asset aprirlo in Prefab Mode.
2. Aprire Tools > FossilAR > Collider fossile automatico (CoACD). Controllare Contenitore; Usa selezione della Hierarchy risale all'eventuale radice Grab/Rigidbody.
3. Impostare il massimo dei volumi, il dettaglio richiesto e la qualità di generazione. Partire da 16 volumi, 5 cm e qualità Rapida; il cranio richiede una verifica visiva di corna e corona. Un dettaglio più fine e una qualità maggiore richiedono più tempo sul PC.
4. Genera anteprima avvia un processo separato, con avanzamento e Annulla generazione. La scena resta invariata. Le linee colorate mostrano i volumi. La copertura e la sporgenza sono stime su campioni: la soglia di dettaglio non è un errore geometrico massimo garantito.
5. Se il compromesso è soddisfacente, Applica collider al fossile crea COL_FossilConvex con un Mesh Collider convesso per volume. Non aggiunge renderer né Rigidbody. Le mesh sono salvate in Assets/Generated/FossilColliders, con un file per risultato e più sottoasset; una rigenerazione identica riusa lo stesso file.
6. COL_FossilSpheres viene sostituito. Gli altri collider solidi vengono disattivati se l'opzione iniziale è attiva; i trigger rimangono. La lista Colliders del Grab sulla radice viene aggiornata automaticamente. Non aggiungere componenti propri ai gruppi riservati COL_FossilConvex e COL_FossilSpheres.
7. Ctrl+Z ripristina gruppi e riferimenti precedenti. Le mesh salvate rimangono per consentire Redo e non vengono cancellate automaticamente. Salvare scena e prefab dopo la verifica visiva.

Il contenitore e i suoi parent devono avere scala positiva uniforme. Posizioni, orientamenti e geometria visibile restano invariati, anche con Read/Write dell'FBX disabilitato. Le mesh skinned vengono elaborate nella posa corrente: i collider finali sono statici rispetto al reperto e non seguono un'animazione dello scheletro. Se il modello cambia durante o dopo il calcolo, rigenerare l'anteprima.

Il limite iniziale di 16 volumi è un valore di prova, non una garanzia di prestazioni: confrontare l'aderenza di 8/16/24 volumi, mantenere il minimo sufficiente e provare nel Quest con il numero previsto di fossili contemporaneamente attivi. Un singolo Mesh Collider concavo non è adatto ai reperti con Rigidbody dinamico. Il montaggio disattiva i collider del reperto appena incastrato; il premio animato non usa questi collider composti.

Il processo è limitato a dieci minuti dalla finestra; chiudere la finestra, ricompilare o annullare termina solo il worker avviato dal tool. Nessun calcolo parte automaticamente. I report dell'ultimo calcolo e i log sono in Temp/ColliderJobs. I file temporanei di ciascun job vengono rimossi al termine o alla cancellazione.

Installazione e dipendenze: [CollisionTools.md](../Setup/CollisionTools.md). Le vecchie suite di test sono state rimosse. Il tool conserva la conversione dei gruppi COL_FossilSpheres delle vecchie prove.

## Collegamenti nella scena Museum

Su ExcavationSystem aggiungi Dig Site:

| Campo | Riferimento |
| --- | --- |
| Dig Zone | Box Collider dell'oggetto DigZone |
| Fossil Spawn Point | FossilSpawnPoint |
| Fossil Reveal Point | FossilRevealPoint |
| Ground Collider | Mesh Collider del pavimento Cave_Earth, consigliato per rilevare la quota reale |
| Fossil Prefabs | Gli otto prefab Fossil_* definitivi, assegnati dalla preparazione del puzzle |

Lascia Strokes Required a 12, Emergence Speed a 0.5 e Next Fossil Delay a 1. Il progresso sale soltanto con colpi validi, non col tempo trascorso.

Sul Tool_Pickaxe in scena aggiungi Dig Tool:

| Campo | Riferimento |
| --- | --- |
| Dig Site | Dig Site di ExcavationSystem |
| Tool Tip | ToolTip, sulla punta del piccone |
| Motion | Downward Strike |

Il riferimento Dig Site è un collegamento di scena: assegnalo sull'istanza del piccone in scena, non dentro il prefab asset. Quando salvi modifiche al prefab dello strumento, conserva questo collegamento come override della scena.

La pala può usare lo stesso componente con Motion Sweeping. La taratura iniziale del piccone richiede almeno 6 cm di discesa a 0,2 m/s, poi 5 cm di risalita prima del colpo successivo. Vengono ignorati movimenti da oggetto non impugnato, piccole oscillazioni e salti di tracciamento superiori a 50 cm per campione.

## Quote del sito

DigZone deve essere un Box Collider trigger, scala Transform uno, con altezza iniziale circa 0,5 m, centrato sulla superficie. Il suo collider serve per il rilevamento; non sostituisce il collider solido del terreno. Il rilevamento verifica anche i segmenti percorsi dalla punta: un colpo veloce può attraversare il volume tra due fotogrammi.

FossilSpawnPoint e FossilRevealPoint dovrebbero avere le stesse coordinate X/Z. RevealPoint indica la superficie; SpawnPoint sta sotto. Con Ground Collider assegnato il sistema misura l'altezza del pavimento sotto RevealPoint. La profondità iniziale viene aumentata automaticamente se necessario per seppellire interamente anche fossili grandi. La geometria viene centrata sul punto, indipendentemente dal pivot del modello importato.

## Prova senza visore

1. Avvia Play Mode. Nel sito compare una copia del prefab, inizialmente sotto terra e non afferrabile.
2. Nell'Inspector di Dig Site usa il menu con i tre puntini: Test > Simula un colpo (solo Play Mode). Ripeti 12 volte, lasciando almeno un breve intervallo tra un comando e l'altro.
3. Controlla l'emersione in Scene View. La Console riporta colpi e stato. Attendi il completamento della salita: diventano attivi presa e collider del fossile.
4. Questa prova verifica la salita, ma non simula la mano XR: raccolta, successivo spawn tramite presa e taratura del piccone andranno provati con il visore o un simulatore XR già configurato.
5. Fuori da Play Mode salva i collegamenti della scena. Non salvare i fossili generati in Play Mode come nuovi oggetti permanenti.

Se un reperto non raccolto viene distrutto da un altro sistema, viene ritentata l'estrazione: non viene considerato completato. I reperti già raccolti rimangono indipendenti dal sito e non vengono distrutti dalla generazione successiva. Per questa prima versione la presa conta come raccolta, senza attendere il posizionamento sul socket del museo.

Gli eventi On Progress, On Fossil Ready, On Fossil Collected e On All Fossils Collected permettono di collegare audio, vibrazione e UI in un passaggio successivo. Il terreno resta invariato; i colpi validi producono già un piccolo effetto particellare di terriccio.

## Presa fissa sul manico

Il prefab Tool_Pickaxe mantiene GripAttach assegnato, Use Dynamic Attach disattivato e Select Mode Single. Far Attach Mode è ora Near: anche quando il piccone viene selezionato a distanza dal Near/Far Interactor, deve raggiungere la mano e allinearsi al punto fisso sul manico.

Il piccone misura 0,95 m, con contenitore a scala uno e ridimensionamento del solo modello importato. GripAttach ha posizione locale (0, 0, 0.595333333) e rotazione (0, 180, 90), quaternion (0.7071068, 0.7071068, 0, 0). Rispetto a una posa neutra del controller, il manico va in avanti e la punta scende verso il terreno, pronta allo scavo. La presa è a una mano, destra o sinistra, per lasciare l'altra libera per i fossili. La seconda mano non modifica orientamento o scala dello strumento.

XR Grab Interactable gestisce direttamente l'allineamento usando GripAttach. Il movimento Instantaneous segue la posa della mano a ogni fotogramma; il breve allineamento iniziale dura 0,08 secondi. Due Box Collider seguono testa e manico. Il Rigidbody pesa 0,65 kg e usa Continuous Speculative quando viene lasciato. ToolTip è al centro dell'estremità appuntita, non sulla lama larga. Dig Tool ignora i primi 0,2 secondi della presa per evitare colpi causati dall'allineamento e produce una breve vibrazione sui colpi accettati, se il dispositivo la supporta.

Il piccone usa la visualizzazione già gestita dal rig: non crea mani aggiuntive e non nasconde i controller. Nel rig salvato in Museum sono collegati i controller dello Starter Assets; i riferimenti alle mani articolate sono vuoti. La chiusura delle dita delle eventuali mani native non è implementata da questo strumento. Le mesh della mano precedentemente create, il loro script e i relativi sorgenti/anteprime sono stati rimossi.

Per tarare la posa dopo la prova nel Quest, regolare GripAttach in Prefab Mode senza ruotare modello, contenitore o ToolTip. Enable Haptics su Dig Tool consente di disattivare la vibrazione.

Le istanze prive di override sulle proprietà interessate ereditano la modifica dal prefab. Se una vecchia istanza mantiene un comportamento diverso, controllare sull'XR Grab Interactable Attach Transform = GripAttach, Use Dynamic Attach disattivato e Far Attach Mode = Near. Non fare Revert All: conserva i riferimenti di scena di Dig Tool.

Il prefab da usare è Assets/Prefabs/Tools/Tool_Pickaxe.prefab. Il backup precedente alla presa fissa è stato eliminato durante il riordino; non ci sono prefab alternativi del piccone da usare in scena.

## Equipaggiare e lasciare con un clic

Dig Tool ha ora Toggle Equip attivo per impostazione iniziale. Non aggiungere altri componenti e non cambiare Select Action Trigger sui controller o sugli interactor della mano.

1. Fuori da Play Mode, attendere la compilazione Unity. Se necessario usare Assets > Refresh.
2. Selezionare Tool_Pickaxe nella scena e verificare Dig Tool > Toggle Equip attivo. Conservare Dig Site e Tool Tip già assegnati.
3. Nel visore premere il Grip laterale per prendere il piccone. Rilasciare il pulsante: lo strumento rimane equipaggiato e si può scavare muovendo il braccio.
4. Premere di nuovo il Grip per lasciare il piccone; rilasciare il pulsante prima di una nuova presa.
5. Prendere un normale prefab fossile: mantiene il comportamento precedente, con rilascio quando si smette di premere Grip.

La modalità del pulsante viene modificata temporaneamente solo sulla mano che ha selezionato uno strumento con Dig Tool e Toggle Equip attivo. ToolEquipToggleSession viene creato a runtime sulla mano e mantiene il target valido anche quando non è più puntato. Dopo la caduta attende il rilascio del secondo clic prima di ripristinare la modalità precedente: ripristinarla sullo stesso fotogramma potrebbe far riafferrare subito lo strumento. Il ripristino avviene anche in caso di cancellazione/disattivazione; un passaggio ad altro strumento riutilizza la stessa configurazione originale della mano.

Il comportamento è indipendente dalla posa: orientamento e punto sul manico restano regolati da GripAttach. Per usare la pala allo stesso modo aggiungere Dig Tool, assegnare Dig Site e Tool Tip e lasciare Toggle Equip attivo; Motion può essere Sweeping. Usare Select Mode Single sugli strumenti di questa prima versione.

## Particelle di scavo

Dig Site ha Show Dig Particles attivo e Particles Per Stroke a 10. Non occorre aggiungere un Particle System nella scena né collegare gli eventi a mano: lo script crea al primo utilizzo un solo emettitore riutilizzabile chiamato Dig_SoilParticles.

Ogni colpo accettato produce dieci minuscoli frammenti marroni che si restringono e spariscono in circa 0,18–0,30 secondi. L'effetto appare nel punto della punta proiettato sul Ground Collider, con direzione di emissione orientata sulla normale del terreno. Un movimento fuori zona, da strumento non impugnato o rifiutato dal filtro non emette particelle e non aumenta il progresso.

Il sistema ha un limite di 64 particelle, materiale opaco unlit URP, senza collider, ombre, luci, scie o nuove istanze per ogni colpo. Il materiale predefinito è Assets/Resources/Excavation/DigSoil.mat, referenziato come risorsa per conservarlo anche nel build Quest. Soil Particle Material permette un eventuale override.

Per una prova visiva senza visore: avviare Play Mode, selezionare ExcavationSystem e aprire il menu con i tre puntini del componente Dig Site > Test > Anteprima particelle (solo Play Mode). Questo comando mostra soltanto l'effetto, senza aumentare il progresso. Anche Simula un colpo mostra le particelle quando il colpo viene accettato. La resa e la presa restano da verificare nel Quest.

## Controllo nel visore

Prima di considerare chiusa la taratura nel visore:

1. Prendere il piccone con la destra e poi con la sinistra, vicino e a distanza: il manico deve raggiungere la mano e andare in avanti, con la punta rivolta verso il basso e il polso comodo.
2. Rilasciare il primo clic: deve rimanere in mano. Il secondo clic deve lasciarlo senza riprenderlo immediatamente. La visualizzazione del rig deve rimanere presente.
3. Prenderlo mentre la punta attraversa DigZone: l'allineamento iniziale non deve aumentare il progresso.
4. Scavare con colpi deliberati: particelle e vibrazione solo sui colpi accettati. L'altra mano deve poter raccogliere un fossile normalmente.
5. Lasciare lo strumento, riprenderlo e disattivarlo mentre è impugnato: controllare visibilità e fluidità anche nella build Quest.

Nessuna operazione Git o Git LFS è richiesta.

## Montaggio collegato

Gli otto prefab definitivi sono collegati a scavo, montaggio e premio nella scena Museum salvata. Tools > FossilAR > Prepara puzzle Triceratops resta disponibile per una nuova preparazione: assegna gli otto prefab al Dig Site e prepara gli incastri sulla stazione senza cambiare scala o collider di raccolta. Salvare Museum dopo l'esito positivo. Guida: [TriceratopsGameplay.md](TriceratopsGameplay.md).

La prossima prova sul Quest deve coprire emersione, presa, trasporto, incastro e completamento di tutti gli otto pezzi, poi RiseUp e Roar. I collider dei reperti montati vengono disattivati per evitare il costo di otto corpi fisici sulla base. La scala rimane quella attuale del museo e del puzzle. L'audio del ruggito è facoltativo e va assegnato separatamente.
