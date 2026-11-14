# Comfort VR: ricerca e confronto con Museum

26 ottobre 2026. Unity 6000.3.10f1, XRI 3.3.2, Quest.
Analisi dei file salvati: non è una misura delle prestazioni o del comfort nel visore.
La scena, il prefab del rig, gli input e il gameplay non sono stati modificati.

Questa è la fotografia precedente all'intervento. La successiva configurazione
con teletrasporto, trasporto e verifiche è in [TeleportLocomotion.md](../Gameplay/TeleportLocomotion.md).

## Indicazioni delle fonti ufficiali

- Per un'esperienza accessibile a utenti nuovi, offrire teletrasporto e rotazione
  a scatti come impostazione iniziale. Lasciare movimento e rotazione continui
  come scelte dell'utente. Meta suggerisce opzioni di snap a 30, 45 o 90 gradi;
  il teletrasporto può comunque disorientare, perciò la destinazione e il suo
  orientamento devono essere leggibili. [Meta: preferenze di locomozione](https://developers.meta.com/vr/design/locomotion-user-preferences/).
- Limitare accelerazioni artificiali, variazioni verticali e flusso visivo
  periferico. La vignetta durante la locomozione e la regolarità dei frame
  aiutano; non è opportuno aggiungere lunghe rampe di accelerazione per rendere
  il movimento genericamente «morbido». [Meta: best practices](https://developers.meta.com/vr/design/locomotion-best-practices/).
- Il tracking fisico deve mantenere corrispondenza 1:1: niente ritardo aggiunto,
  oscillazione della camminata, rollio, rinculo o camera shake della testa.
  Spostamenti artificiali vanno applicati all'origine del rig. [Meta: tipi di locomozione](https://developers.meta.com/vr/design/locomotion-types/).
- Un corpo che collide con il mondo non impedisce automaticamente alla testa
  tracciata di attraversare una parete. Bloccare la testa mentre l'utente si
  muove fisicamente può essere sgradevole: considerare oscuramento guidato in
  caso di penetrazione e ritorno alla visione normale quando si arretra.
  Superfici piatte e spazio dalle pareti riducono i problemi.
  [Meta: ambiente e collisioni](https://developers.meta.com/vr/design/locomotion-virtual-environments/).
- XRI offre già TunnelingVignetteController, con intensità, bordi sfumati e tempi
  di entrata/uscita associabili ai provider. Non serve cambiare il FOV ottico
  del visore o installare un altro sistema XR.
  [Unity 3.3: vignetta](https://docs.unity3d.com/Packages/com.unity.xr.interaction.toolkit@3.3/manual/tunneling-vignette-controller.html).

## Cosa usa davvero il progetto

Museum istanzia il prefab degli Starter Assets
`Assets/ThirdParty/XRInteractionToolkit/Prefabs/XR Origin (XR Rig).prefab`.
Gli override della scena riguardano nome/posa della radice e il componente URP
della camera, non i parametri di locomozione. I dati sotto derivano quindi da
questo prefab e dal suo ControllerInputActionManager, inclusi i controlli che
abilita/disabilita all'avvio o durante le interazioni.

| Aspetto | Stato verificato | Valutazione e proposta |
| --- | --- | --- |
| Traslazione | Stick sinistro, DynamicMoveProvider a 2,5 m/s; strafe attivo | Per il museo proporrei 1,2 m/s come prima taratura del movimento continuo e un'alternativa tramite teletrasporto. Non è una soglia universale. |
| Direzione | Head-relative per entrambe le mani; movimento proiettato sul piano, volo disattivato | Conservare inizialmente: la mano del piccone non deve deviare il cammino. Guardare di lato mentre si tiene avanti cambia però direzione; eventuale direzione iniziale bloccata è un'opzione successiva. |
| Rotazione | Destra in snap a 45°, ripetizione 0,5 s; Turn Around abilitato | Snap già appropriato. Mantenere 45° e offrire eventualmente 30°; disabilitare il mezzo giro indietro per evitare inversioni accidentali. |
| Rotazione continua | Provider presente a 60°/s, ma azioni Turn disabilitate dai manager nella configurazione iniziale | La presenza del componente non significa che stiamo usando smooth turn. Mantenerla esclusa dal profilo comfort. |
| Salto | JumpProvider attivo, altezza 1,25 m, riferimento all'azione Jump | Il binding è il primary button destro, cioè A sul Quest. InputActionManager abilita l'asset intero; i manager non disabilitano Jump. Rimuovere questa possibilità dal museo. |
| Movimento con Grip | Due GrabMoveProvider più TwoHandedGrabMoveProvider attivi; binding Grip di entrambe le mani | Possono trascinare il rig quando non c'è una selezione. Non serve afferrare una parete. Disabilitare l'intero gruppo Grab Move; conservare il Grip degli XR Grab degli strumenti. |
| Selezione e Grip | Enable Move While Selecting = false; la sessione del piccone modifica temporaneamente la selezione della mano | Il world pulling è bloccato per la mano che seleziona, ma l'altra mano libera può ancora attivarlo. Non attribuire automaticamente il problema al codice del piccone. |
| Teletrasporto | Provider e raggi presenti, Delay Time 0; nessuna TeleportationArea o TeleportationAnchor negli asset della scena | La predisposizione non è un sistema utilizzabile completo. Definire destinazioni sul pavimento, margini dalle pareti e controllo dell'ingombro del giocatore. Nessun attraversamento della parete museo/grotta. |
| Vignetta | Asset importato ma nessuna istanza nel rig/scena | Collegare quella XRI al solo movimento artificiale; visione libera quando si è fermi, si guarda attorno o si scava sul posto. |
| Camera | TrackedPoseDriver: posizione + rotazione, Update And Before Render; scala del rig 1 | Impostazione da conservare. Nessuna animazione della camera o alterazione del tracking trovata negli script di gameplay. Il premio anima il dinosauro. |
| Altezza | Tracking Origin = Not Specified; Camera Y Offset 1,36144 m | Dipende dalla modalità scelta dal runtime; non dimostra che gli occhi siano a 1,36 m nel Quest. Rendere esplicita la modalità Floor e verificare il pavimento; eventuale modalità seduta deve essere distinta. |
| Capsula | Altezza 1,36144 m, raggio 0,10 m, Skin Width 0,08 m, Step Offset 0,50 m | La capsula è molto stretta e ammette gradini alti per un museo. Proporrei raggio iniziale 0,20 m, skin 0,02 m, step 0,10 m, controllando il passaggio nella grotta. Sono valori progettuali, non prescrizioni del produttore. |
| Gravità | GravityProvider attivo; centro X/Z della capsula aggiornato dalla testa; nessun adattamento dell'altezza in quel metodo | Mantenere gravità e appoggi prevedibili; controllare avvio, passaggio museo/grotta e avvicinamento alla base. Non inferire doppia gravità dalla presenza del parametro anche sul Move: il codice XRI gestisce questo caso. |
| Layer fisici | Rig su Ignore Raycast, reperti e piccone su Default; la matrice permette collisioni fra i due | Separare Player, superficie camminabile e reperti: evitare che gli oggetti mobili vengano trattati come gradini/appoggi o interferiscano con la capsula. Le Interaction Layer Mask XRI sono un'altra cosa rispetto ai layer fisici. |
| Rilevamento appoggi | Sphere Cast Layer Mask della gravità = 51, comprendente Default | Può vedere anche i reperti. Limitare il controllo alle superfici statiche camminabili; è un rischio da correggere/verificare, non un sobbalzo misurato. |
| Testa nelle pareti | Collider corporeo presente, nessun sistema dedicato di oscuramento trovato | Aggiungere rilevamento della penetrazione della testa e fade senza spingere o fermare la posa del visore. Usare solo gli ostacoli ambientali, evitando che il proprio strumento oscuri lo schermo. |

Il salto e Grab Move sono dedotti da componenti attivi, riferimenti, binding e
codice di abilitazione degli input. Vanno verificati in esecuzione; non sono stati
osservati direttamente con il visore durante questa analisi.

## Feedback di scavo e premio

Conservare le particelle nel mondo e la vibrazione sul colpo accettato. Per dare
peso al piccone animare eventualmente lo strumento, mantenendo la testa sotto
tracking. Non associare i colpi o il ruggito a shake, zoom o inclinazione della
camera. Evitare polvere a tutto schermo e grandi flash. La vignetta riguarda
lo spostamento artificiale, non ogni oscillazione del braccio.
Queste sono scelte proposte per il nostro gioco, basate sul principio di camera
tracciata e sul controllo del flusso visivo delle fonti sopra.

## Due profili proposti

I numeri sono punti di partenza da provare, non impostazioni che garantiscono
assenza di motion sickness per tutte le persone.

| Parametro | Comfort iniziale | Movimento continuo facoltativo |
| --- | --- | --- |
| Traslazione | Teletrasporto fra superfici/destinazioni valide, movimento fisico libero | Stick sinistro a massimo 1,2 m/s iniziali |
| Turn | Snap 45°, opzione 30°; 0,5 s fra scatti | Stesso snap; smooth turn eventualmente separata e volontaria |
| Mezzo giro con stick indietro | Disattivato | Disattivato |
| Strafe | Non necessario al teletrasporto | Opzione; per utenti sensibili partire disattivato |
| Transizione teleport | Breve fade, circa 0,10 s prima + 0,10 s dopo, senza volo della camera | Identica se si usa il teletrasporto |
| Vignetta | Normalmente libera da fermi | Aperture Size iniziale 0,70, Feathering 0,30, entrata 0,15 s, uscita 0,20 s; regolabile/disattivabile |
| Salto, volo, Grab Move | Disattivati | Disattivati |
| Accelerazione | Nessuna corsa o inerzia aggiunta | Input analogico diretto; niente lunghe rampe o deriva al rilascio |

Non usare il vignette numerico come un angolo in gradi: in XRI Aperture Size è
un parametro normalizzato dell'effetto. Evitare di aggiungere librerie Meta
ISDK di locomozione sopra il rig XRI esistente per ottenere la stessa funzione.
La predisposizione XRI è già sufficiente.

## Rendering e prestazioni

Android usa il profilo Mobile: Render Scale 0,8, MSAA 4x, HDR disattivato.
La camera di Museum ha post processing disattivato. Sono scelte ragionevoli
da conservare fino alla misura, non una prova che il frame rate sia stabile.
Application SpaceWarp risulta disattivato in entrambe le relative feature Android.
Non è stata trovata negli script del progetto una richiesta esplicita di frequenza.
La frequenza effettiva va letta dal runtime: Application.targetFrameRate da solo
non sostituisce la configurazione del display XR.

Per il nostro MVP propongo un primo obiettivo di 72 fps nativi stabili, oppure
90 se sostenibili, misurando CPU/GPU e frame persi con gli strumenti del Quest.
I budget corrispondenti sono circa 13,9 e 11,1 ms. Non confondere questo obiettivo
di comfort con il requisito minimo dello store: il VRC corrente indica almeno
60 fps renderizzati e una frequenza ammessa del display per le app interattive,
con eccezioni specifiche per AppSW. [Meta: requisito performance e strumenti](https://developers.meta.com/vr/resources/vrc-quest-performance-1/).

Una prova in Editor tramite Link/Air Link coinvolge pipeline PC e trasmissione;
non certifica i tempi dell'APK Android. Misurare il ciclo con fossili liberi,
guide trasparenti e premio animato, non soltanto la stanza vuota.

## Ordine di intervento proposto

1. Disabilitare salto e world pulling, mantenendo presa degli oggetti e tracking.
2. Preparare un profilo comfort con teletrasporto valido e snap; aggiungere
   eventualmente movimento lento con vignetta. Non basta spegnere Move se
   poi non sono disponibili destinazioni di teleport.
3. Sistemare Floor, appoggi, layer, step della capsula e protezione testa/pareti.
   Una capsula più grande richiede di ricontrollare porte e spazio operativo.
4. Provare in brevi sessioni separate: fermo e tracking; teleport/snap;
   eventuale smooth con vignetta; poi scavo e montaggio. Interrompere se compare
   disagio e annotare l'azione che lo precede; non attendere che diventi forte.
5. Scegliere la taratura finale e le preferenze accessibili durante il gioco;
   salvare le preferenze di comfort separatamente dai progressi del puzzle.

Il fondale presenta già difetti noti, ma il suo rifacimento non sostituisce gli
interventi su input, camera e stabilità dei frame. Nessuna modifica del fondale
è stata effettuata da questa analisi.

## Riferimenti locali per applicare i cambiamenti

- Rig prefab: manager sinistro righe 42–66, destro 225–249; Move 633–685;
  Turn 776–868; XROrigin/capsula 906–947; Grab Move 1238–1394;
  Jump 1426–1468; InputActionManager 948–960.
- `Assets/Scripts/ThirdParty/XRInteractionToolkit/ControllerInputActionManager.cs`:
  UpdateLocomotionActions distingue correttamente snap e smooth.
- `Assets/ThirdParty/XRInteractionToolkit/XRI Default Input Actions.inputactions`:
  XRI Left/Right Locomotion, binding Grab Move e Jump.
- `Assets/Scenes/Museum.unity`: istanza XR Origin a riga 1535 circa; componenti
  URP della camera a riga 438 circa. Nessun override comfort applicato.
- `ProjectSettings/QualitySettings.asset`, `ProjectSettings/DynamicsManager.asset`,
  `Assets/Settings/Mobile_RPAsset.asset`, `Assets/XR/Settings/OpenXRPackageSettings.asset`.

Le righe valgono per i file salvati al momento dell'analisi. Quando si interviene,
preferire override dell'istanza o un prefab del progetto senza modificare i sample
condivisi. Non è stata eseguita alcuna operazione Git.
