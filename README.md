# Fossil Quest

Fossil Quest è un’esperienza VR per **Meta Quest 3** ambientata in un museo. Durante la visita scavi e pulisci i reperti, ricomponi lo scheletro di un triceratopo e partecipi a un quiz espositivo. Puoi anche fare domande a voce sui reperti a una guida IA.

## Avviare il progetto

1. Se hai clonato il repository, scarica gli asset con `git lfs pull`.
2. Apri il progetto con **Unity 6000.3.10f1**.
3. Apri la scena `Assets/Scenes/StartMenu.unity` e premi **Play**. Il pulsante **Inizia** carica la scena `Museum`.

## Comandi sul visore

| Comando | Azione |
| --- | --- |
| Stick sinistro | Muoversi |
| Stick destro | Girarsi |
| Grip | Prendere o lasciare un oggetto |
| Grilletto | Interagire con i pannelli |
| A, con un reperto pulito in mano | Aprire il pannello di analisi |
| B | Chiudere il pannello di analisi |
| A, tenuto premuto a pannello aperto | Registrare una domanda. Rilascia A per inviarla. |

## Creare l’APK

Installa **Android Build Support** da Unity Hub, con **Android SDK & NDK Tools** e **OpenJDK**.

1. In Unity, apri **File → Build Profiles** e attiva **Android**.
2. Verifica che le scene abilitate siano `StartMenu` e `Museum`, in quest’ordine.
3. Lascia disattivati **Export Project**, **Build App Bundle (Google Play)** e **Development Build**. Premi **Build** e salva l’APK nella cartella `Builds`.

## Guida vocale IA

La guida richiede una connessione a Internet. Groq trascrive le domande e genera le risposte. Azure Speech le legge con la voce italiana Isabella. La [guida alla configurazione](Docs/Setup/README-IA.txt) spiega come impostare le chiavi e provare la voce su Quest.

Per cambiare il modello Groq, apri `Museum → UI → AnalysisUI → FossilAnalysis` e seleziona il componente **LLM Manager**.

## Codice

Il codice Unity si trova in [`Assets/Scripts`](Assets/Scripts).

| Cartelle | Funzionalità |
| --- | --- |
| `Excavation`, `Triceratops`, `Exhibition` | Scavo e pulizia dei reperti, montaggio dello scheletro, teche e quiz |
| `Analysis`, `AI` | Analisi dei reperti e servizi di testo e voce |
| `UI` | Menu, tutorial e pannelli |
| `Audio`, `PlayerRig`, `VR` | Suoni, movimento e grafica del visore |

## Crediti e fonti

Il [file dei crediti](Assets/Settings/UI/Credits.txt) contiene le attribuzioni mostrate nel visore. Le righe precedute da `#` riportano le fonti, le licenze e gli adattamenti degli asset.
