# Interfaccia FossilRevive: uso e modifiche

## Prova nel visore

1. Esci da Play e attendi la compilazione degli script.
2. Se i collegamenti non sono ancora configurati, usa **FossilRevive > UI > Collega foto e controller** e salva la scena. Per aggiornare solo script e stile non occorre ripetere il collegamento.
3. Avvia Play: vedi il passthrough e il quadrato di selezione.
4. **A destro** acquisisce e invia la foto. Il pannello compare solo dopo lo scatto.
5. Punta un pulsante: il cursore diventa dorato e il pulsante si illumina. Premi il **grilletto destro sotto l'indice** per selezionarlo.
6. Punta il pannello e tieni il **grip laterale destro, sotto il medio**: sposta e ruota il controller per riposizionarlo. Rilascia per lasciarlo fermo.
7. Mentre tieni il grip, lo **stick orizzontale** cambia la dimensione e lo **stick verticale** avvicina/allontana il pannello.
8. Senza grip, lo stick scorre le domande orizzontalmente e la conversazione verticalmente.
9. **X sinistro** ricentra il pannello; **B destro** lo chiude e annulla un'eventuale richiesta in corso.

Le domande suggerite inviano nuovamente la foto corrente a OpenRouter con la domanda scelta. Attualmente ogni domanda è indipendente: i messaggi visibili non costituiscono ancora una cronologia inviata al modello. Il campo per la domanda libera resta un segnaposto.

## Parametri che puoi cambiare nell'Inspector

Seleziona l'oggetto **FossilMuseum UI Preview** o **FossilMuseum UI** nella Hierarchy, quindi il componente **Fossil Museum Preview**.

| Campo | Effetto |
|---|---|
| Distance | Distanza in metri alla comparsa del pannello e quando premi X. Valore iniziale: 1.35. |
| Panel Scale | Dimensione complessiva. 1 è la dimensione base; 1.2 ingrandisce del 20%. Intervallo 0.6–1.6. |
| Move Smoothing | Velocità di inseguimento durante il grip. Un valore maggiore riduce il ritardo. |
| Ray Length | Distanza massima di puntamento in metri. |
| Scroll Speed | Velocità di scorrimento con lo stick. |
| Show Pointer Diagnostics | Mostra temporaneamente valore del grilletto, coordinate del cursore e nome del pulsante puntato. |

Puoi provare Panel Scale, Move Smoothing e Scroll Speed durante Play. Le modifiche fatte in Play normalmente si perdono quando esci: annota i valori e reinseriscili fuori da Play, poi salva la scena. Distance ha effetto alla successiva ricentratura. La posizione modificata con il grip è solo per la sessione attuale.

## File e responsabilità

| File | Cosa modificare |
|---|---|
| `Assets/FossilAR/MVP/UI/FossilMuseum/FossilMuseum.uxml` | Struttura: pannelli, etichette, pulsanti e contenitori scorrevoli. |
| `Assets/FossilAR/MVP/UI/FossilMuseum/FossilMuseum.uss` | Aspetto: colori, bordi, caratteri, spaziature, stato hover e transizioni. |
| `Assets/FossilAR/MVP/Scripts/UI/FossilMuseumView.cs` | Presentazione di foto e messaggi, stato di attesa, suggerimenti e selezione dei pulsanti. |
| `Assets/FossilAR/MVP/Scripts/UI/FossilMuseumPreview.cs` | Apertura dopo lo scatto, controller, raggio, grip, dimensione e posizionamento nello spazio. |
| `Assets/FossilAR/MVP/Scripts/FossilPhotoCapture.cs` | Lettura camera e ritaglio quadrato. |
| `Assets/FossilAR/MVP/Scripts/OpenRouterPhotoClient.cs` | Invio HTTP e gestione della risposta. |
| `Assets/FossilAR/MVP/Scripts/Editor/FossilMuseumSetup.cs` | Configurazione della scena e finestra di anteprima desktop. |

Non rinominare gli attributi `name` nel file UXML senza aggiornare i riferimenti `Q(...)` e `Bind(...)` nel C#: collegano i pulsanti al codice. Per cambiare la scritta di un pulsante usa l'attributo `text`. Le domande effettivamente inviate sono definite anche nei corrispondenti `Bind` del presenter: aggiorna entrambi per cambiarne il significato.

Per questa versione mantieni il layout base a **1200 × 720**: modifica la dimensione fisica tramite Panel Scale. Cambiare risoluzione richiede di aggiornare anche UIDocument e configurazione della scena.

## Esempi di stile

Nel file USS puoi cambiare:

```css
/* Colore dei due pannelli */
.card { background-color: rgb(20, 29, 34); }

/* Testo delle risposte */
.message-text { font-size: 23px; }

/* Testo delle domande suggerite */
.suggestion { font-size: 18px; }
```

Modifica le regole esistenti, evitando di duplicarle. Salva il file e riapri l'anteprima desktop; per confermare il risultato nel visore, esci e rientra in Play. Per vedere UXML visivamente puoi aprirlo con **Window > UI Toolkit > UI Builder**.

## Come funziona il puntamento

Il controller genera un raggio 3D. Il codice converte quel raggio nello spazio locale del documento e trova l'intersezione con il piano della UI. Usa le matrici effettive del documento, che comprendono scala, pivot e inversione dell'asse verticale; non presume più un numero fisso di pixel per metro. La conversione segue il [sorgente Unity 6.3 di UIDocument](https://github.com/Unity-Technologies/UnityCsReference/blob/6000.3/Modules/UIElements/Core/GameObjects/UIDocument.cs).

Il punto viene confrontato con i pulsanti e con l'area visibile delle domande: i pulsanti fuori dalla zona scorrevole non sono cliccabili. Il grilletto usa il valore analogico fisico destro: la selezione parte superando 0.65 e si riarma sotto 0.25, evitando ripetizioni mentre resta premuto. È un'interazione dedicata ai pulsanti di questa UI, non un sistema generale di input XR per tastiere, slider o altri controlli.

## Contorni scuri e diagnosi

Le ombre proiettate/ricevute sono disattivate su UIRenderer, laser e quadrato. I pannelli sono opachi a riposo e il laser termina poco prima della superficie per evitare sovrapposizioni di profondità. Le scrollbar sono stilizzate in colori scuri.

Queste modifiche non dimostrano che ogni sdoppiamento sia eliminato: occorre verificare nel Quest. Se rimane, confronta visore fermo e in movimento, e poi una build sul dispositivo rispetto ad Air Link.

Se il grilletto non seleziona, abilita **Show Pointer Diagnostics**:

- Il valore Trigger deve salire oltre 0.65 premendo l'indice destro.
- Il cursore deve coincidere con la fine del raggio sul pannello.
- Sul pulsante deve comparire il suo nome, per esempio `recenter` o `question-1`.
- Se manca il cursore, controlla Right Controller e Center Eye nel componente.

Verifica lo spostamento e i clic anche dopo aver cambiato la scala: raggio e cursore devono continuare a coincidere.
