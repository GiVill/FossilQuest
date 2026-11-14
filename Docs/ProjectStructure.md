# Struttura del progetto

Riordino del 10 novembre 2026. La cartella Unity è **Assets** e la radice del
codice è **Assets/Scripts**: non creare cartelle parallele `Asset` o `Script`.

## Codice Unity

| Cartella | Contenuto |
| --- | --- |
| Assets/Scripts/AI | Manager, interfacce, messaggi e client Google AI Studio/Groq |
| Assets/Scripts/Analysis | Scanner, custodia del reperto e configurazione dell'analisi |
| Assets/Scripts/UI/Analysis | Pannello, viewer, hint, overlay e trasferimento |
| Assets/Scripts/Excavation | Scavo, utensili e ricostruzione del Triceratops |
| Assets/Scripts/Locomotion | Rig comfort e ancore di teletrasporto |
| Assets/Scripts/Diagnostics | Registrazione Link facoltativa |
| Assets/Scripts/Editor | Comandi di authoring, suddivisi in AI, Analysis, Diagnostics, Excavation e Locomotion; esclusi dalla build |
| Assets/Scripts/ThirdParty/XRInteractionToolkit | Cinque componenti Starter Assets usati dal rig, con namespace e assembly originali |

Tutti i file C# presenti in Assets appartengono a questa struttura. Il codice
installato dal Package Manager rimane nei pacchetti, gestito da Unity.
Python e PowerShell sono strumenti esterni e rimangono in Tools: non vengono
importati come asset né inclusi nel gioco.

## Asset e sorgenti

| Cartella | Contenuto |
| --- | --- |
| Assets/Scenes | Museum, unica scena supportata |
| Assets/Prefabs | Ambiente, fossili, piccone, teletrasporto e UI Canvas in Prefabs/UI |
| Assets/Models | Moduli definitivi di museo e Triceratops; Tools contiene il piccone |
| Assets/Generated/FossilColliders | Collider convessi salvati e referenziati dai prefab |
| Assets/Animations | Controller del premio Triceratops |
| Assets/Materials e Assets/Shaders | Materiali e shader del progetto |
| Assets/UI/FossilMuseum | Layout UI Toolkit precedente, ancora referenziato da Museum prima della migrazione manuale al Canvas |
| Assets/Settings/Analysis | Presentation e otto profili dei fossili |
| Assets/Settings/Input | Azioni di input del progetto |
| Assets/ThirdParty/XRInteractionToolkit | Prefab del rig e sole dipendenze Starter Assets ancora referenziate |
| Assets/TextMesh Pro | Risorse e licenze TMP, mantenute nella posizione standard |
| Assets/Resources | Risorse caricate a runtime e configurazioni SDK; Local contiene le chiavi private |
| Assets/XR, Assets/XRI, Assets/Oculus e Assets/CompositionLayers | Configurazioni richieste dai sistemi XR e Meta |
| Assets/Plugins e Assets/StreamingAssets | Manifest Android e binding runtime SDK |
| ArtSource/Blender | Sorgenti modificabili, originali di provenienza e immagini di presentazione |

I moduli cornice e targhetta sono conservati come componenti di authoring
documentati, anche se non sono istanziati nella scena corrente. Gli export
FBX/GLB e le texture del Triceratops restano coerenti con l'exporter e la guida.

## Strumenti, guide e file generati

Tools contiene solo exporter/render Blender, generatore CoACD, diagnostica Link
e comandi di manutenzione manuale. L'elenco è in [Tools.md](Tools.md).
Le guide sono in Docs/Gameplay, Docs/Art, Docs/Setup e Docs/Reference;
README, stato, struttura e workflow restano facilmente raggiungibili in Docs.
AGENTS.md resta nella radice del progetto.

Library, Temp, Logs, UserSettings e i file di soluzione/progetto IDE sono dati
locali generati. Non sono sorgenti e non vanno trasferiti insieme al progetto.
I file trattenuti dall'Editor aperto non vengono forzatamente eliminati.
Le cache Unity non vengono cancellate per provocare una reimportazione completa.
I metadati `.git-manual` restano preservati e Git si usa solo su richiesta.

## Pulizia eseguita

Rimossi il tutorial URP, Readme.asset, Test.mat, due materiali senza riferimenti,
le scene SampleScene/PhotoAnalysisMVP, esempi e componenti XRI non utilizzati,
sette modelli senza riferimenti e i dati generati PerformanceTestRun.
Eliminate otto copie Blender di backup/ispezione dopo aver verificato che i
quattro sorgenti conservati non usano librerie collegate o immagini esterne.
Consolidati i crediti; eliminati i vecchi rapporti e codici di prova accessibili.

Rimosse quattro dipendenze dirette indipendenti, prive di utilizzi nel progetto:
Collaborate, Multiplayer Center, Visual Scripting e Timeline. Navigation resta
perché richiesto da MR Utility Kit; AR Foundation, pacchetti XR, strumenti IDE
e framework richiesti dalle altre dipendenze restano installati.
Il manifest AR Foundation è allineato a **6.5.0**, versione già presente nel
lock e installata, richiesta da Meta OpenXR 2.5.0. Il precedente pin 6.3.5
non corrispondeva alla risoluzione effettiva; non sono stati sostituiti i binari.

Ogni spostamento di asset conserva il relativo `.meta`. La pulizia non rigenera
modelli o collider e non salva la scena utente aperta.

## Verifica del riordino

Compilati con il compilatore Roslyn distribuito con Unity 6000.3.10f1 e i
riferimenti locali dell'Editor i tre assembly: Starter Assets (5 sorgenti),
runtime del progetto (30) e strumenti Editor (12), senza errori.
Il controllo dei metadati non rileva GUID duplicati, `.meta` mancanti/orfani
o riferimenti rimasti verso asset eliminati. Risolti i collegamenti locali
delle guide. Le impronte dei file confermano che scena Museum, prefab e modelli
conservati non sono stati riscritti. I quattro sorgenti Blender sono stati
aperti in background senza salvarli per controllarne le dipendenze esterne.

Questa verifica usa i riferimenti già installati sul PC; non è una build Android
né una prova nel Quest. Unity aperto deve completare la normale reimportazione
dei percorsi e la risoluzione del manifest aggiornato.
