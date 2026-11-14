# Teletrasporto e trasporto dei fossili

Aggiornamento 27 ottobre: su richiesta dell'utente è stato riattivato il
movimento continuo con stick sinistro a 2,5 m/s; lo snap destro resta a 45°.
Salto e world pulling sono disattivati. Le maschere delle mani ora includono
Grabbable, correggendo il mancato rilevamento degli oggetti. I punti sono
conservati. Il profilo esclusivamente teleport descritto sotto è sospeso:
non rieseguire Configura locomozione comfort se si vuole mantenere il ripristino.

La presa dei fossili è tornata a Defer To Interactor, come il cubo InteractionTest:
se presi a distanza mantengono l'aggancio a distanza, senza essere portati alla
mano. Il piccone conserva Near. Le descrizioni sotto della presa forzata alla
mano documentano la configurazione precedente e non sono più attive sui fossili.

Configurazione applicata a Museum il 26 ottobre 2026. I punti vengono piazzati
dall'utente: il comando di preparazione non ne aggiunge alla scena.

## Prefab da usare

`Assets/Prefabs/Locomotion/TeleportPoint.prefab`

1. Aprire Museum fuori da Play Mode e trascinare il prefab dal Project nella scena.
2. Spostare **TeleportPoint**, il contenitore principale, sul pavimento.
   Scala (1,1,1), rotazione X/Z zero. Non spostare il figlio LandingPoint:
   rappresenta la posizione dei piedi, non della testa.
3. Lasciare circa 0,5 m da pareti, rocce e mobili; verificare che ci sia spazio
   sopra la testa. Il controllo iniziale riserva un raggio di 25 cm e altezza
   di almeno 2 m; l'altezza cresce per un utente più alto.
4. Duplicare i punti: almeno uno allo scavo e alcuni sui diversi lati della base.
   Scegliere posizioni dalle quali si possano raggiungere gli incastri senza
   forzare il braccio o attraversare la base con il corpo.
5. Salvare la scena. Non occorre assegnare manualmente il Teleportation Provider:
   XRI trova quello del rig all'avvio.

Il pavimento di Museum e quello dello scavo sono già sul layer **Walkable**.
Il punto cerca un pavimento entro circa 20 cm sopra / 25 cm sotto LandingPoint
e corregge l'arrivo alla quota della superficie. Se si aggiunge un nuovo
pavimento, il suo collider deve essere attivo, non trigger e sul layer Walkable.
Non assegnare Walkable a pareti, reperti o marker.

Il prefab comprende un marker ocra e ComfortTeleportAnchor, una specializzazione
dell'ancora XRI. I controlli rifiutano la destinazione se manca il pavimento,
la superficie è troppo inclinata o lo spazio del giocatore interseca un ostacolo.
Il raggio continua a essere bloccato dalle pareti: questi punti non permettono
di attraversare una parete per raggiungere una stanza non visibile.

Il marker diventa azzurro quando il raggio lo aggancia. Se non è valido, il
raggio non lo seleziona: ricontrollare quota, collider del pavimento e ostacoli.
Selezionando il punto nell'Editor si vede l'ingombro riservato al giocatore.
Evitare parent con scala o inclinazione diversa dall'identità.

## Comandi nel Quest

- Spingere in avanti uno stick e mantenerlo: compare il raggio di teletrasporto.
- Puntare un marker valido; riportare lo stick al centro per confermare.
- Stick a sinistra/destra: rotazione a scatti di 45°, intervallo 0,5 s.
- Il teletrasporto conserva la direzione di sguardo: ruotare un punto non forza
  il giocatore a guardare altrove. Usare lo snap per orientarsi.
- Il Grip continua ad afferrare oggetti. Non trascina più il mondo.
- Il piccone conserva la presa a clic: un clic equipaggia, il secondo lascia.
  I fossili conservano la presa normale, mantenendo il Grip.

Il salto e il movimento continuo sono disabilitati. Senza punti piazzati si
può soltanto muoversi fisicamente nella propria area e ruotare con lo snap.

## Ciclo di trasporto

Lasciare il piccone allo scavo, prendere il fossile con una mano e usare la
mano libera per puntare il marker del museo. Mantenere il Grip del fossile
durante il teletrasporto, poi portarlo al suo incastro e rilasciarlo.
Dal ripristino del 27 ottobre, la presa a distanza mantiene il comportamento
del cubo; non forza più gli otto fossili alla mano.

Il trasporto e la correzione delle velocità di lancio sono gestiti dal normale
XR Grab Interactable di XRI, che conosce teletrasporto e snap turn. Non è stato
aggiunto un inventario né un secondo sistema che sposta gli oggetti.
I collider e le dimensioni delle mesh non sono stati rigenerati.

## Comfort e struttura

- L'origine usa Floor; l'altezza della capsula segue il visore, senza animare
  o filtrare la posa della testa. Raggio 20 cm, gradino massimo 10 cm.
- Breve dissolvenza prima e dopo il teletrasporto. Il cambio di posizione è
  istantaneo sotto oscuramento; non c'è un volo della camera.
- Avvicinando la testa agli ostacoli statici, la vista si oscura e ritorna
  normale arretrando. I reperti impugnati e il pavimento sono esclusi dal controllo.
- Walkable separa gli appoggi; Grabbable identifica strumenti e fossili;
  TeleportTarget identifica i marker. La capsula non collide con reperti e marker.
  Le Interaction Layer Mask XRI restano separate dai layer fisici.
- Nessuna modifica al fondale, nessun audio o modello di mani aggiunto.

`ComfortRig.cs` gestisce dissolvenza e capsula.
`ComfortTeleportAnchor.cs` aggiunge i controlli di pavimento/ingombro e il colore
del marker all'ancora XRI. Shader/materiali in Assets/Shaders e
Assets/Materials/Locomotion. Le impostazioni del rig sono override nella scena:
gli Starter Assets condivisi non sono stati riscritti.

Il comando manuale **Tools > FossilAR > Configura locomozione comfort** serve
per ripristinare la configurazione di Museum, non va eseguito a ogni apertura.
Modifica la scena con Undo e aggiorna layer/presa dei prefab degli oggetti;
le modifiche agli asset non fanno parte dell'Undo della scena. Non aggiunge
punti e non salva la scena quando lanciato dal menu.

## Verifica nel visore

Provare inizialmente un punto in museo e uno allo scavo, poi il percorso con un
fossile. Verificare conferma al rilascio dello stick, dissolvenza in entrambi gli
occhi, mantenimento della presa e rilascio senza lancio involontario, snap,
spazio per raggiungere gli incastri e ritorno alla visione normale dalle pareti.
Il controllo geometrico del punto non sostituisce la scelta di posizioni comode
per braccia e oggetti grandi. La prova senza visore non misura nausea o fluidità
dell'APK Quest.

Verifica nativa del 26 ottobre: 50 controlli passati in Unity Play Mode senza
display XR, inclusi trasporto e rilascio degli otto prefab reali, copertura
durante il salto, arrivi bloccati/senza pavimento, oscuramento vicino alla
testa e ritorno alla visione normale. Le impostazioni XR originali sono state
ripristinate; codice e scena temporanei di prova sono stati rimossi.
Rapporto locale non versionato: Logs/Comfort/native_verification.txt.

Riferimenti: [ancora XRI 3.3](https://docs.unity3d.com/Packages/com.unity.xr.interaction.toolkit@3.3/manual/teleportation-anchor.html),
[analisi precedente](../Reference/VRComfortAudit.md).
