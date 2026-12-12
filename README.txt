Fossil Quest
Esperienza VR per Meta Quest 3

Apri il progetto con Unity 6000.3.10f1 e avvia Assets/Scenes/StartMenu.unity.
Il pulsante Inizia carica Museum. Per compilare l’APK servono Android Build
Support, SDK, NDK e OpenJDK. L’ordine delle scene è StartMenu, Museum.

Comandi
Stick sinistro per muoversi, stick destro per girarsi.
Grip per prendere e lasciare gli oggetti, grilletto per usare i pannelli.
Con un reperto pulito in mano, premi A per aprire l’analisi e B per chiuderla.
A pannello aperto, tieni premuto A per fare una domanda a voce.

Guida IA
La guida usa Internet. Per creare le chiavi Groq e Azure Speech,
configurare Unity e provare la voce leggi Docs/Setup/README-IA.txt.
Il modello Groq si imposta nel componente LLM Manager di FossilAnalysis,
in Museum > UI > AnalysisUI.

Codice
In Assets/Scripts le cartelle seguono i namespace FossilAR.
Excavation gestisce scavo e pulizia, Triceratops il montaggio dello scheletro
ed Exhibition le teche e il quiz. Analysis gestisce l’analisi del reperto
e AI i servizi di testo e voce. UI contiene menu, tutorial e pannelli.
Audio, Locomotion e VR gestiscono suoni, movimento e grafica del visore.

Crediti e fonti
Assets/Settings/UI/Credits.txt è il file ufficiale letto a fine visita.
Le righe con # riportano link, licenze, adattamenti e fonti delle schede.
