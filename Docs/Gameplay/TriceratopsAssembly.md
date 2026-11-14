# Stazione di ricostruzione del Triceratops

## File definitivi

Usare `Assets/Models/TriceratopsPuzzle/Final/`.

- `Triceratops_AssemblyBase.fbx` oppure `.glb`: basamento e otto ancore `Socket_*`.
- `Triceratops_Puzzle.fbx`: otto parti separate nella posa a terra di RiseUp.
- `Triceratops_Animated.fbx`: copia della stessa scansione con sei animazioni.
- `assembly_manifest.json`: identificativi, geometria, dimensioni e verifiche.
- Texture esterne PNG; sono anche incorporate nei formati esportati.

Sorgente Blender: `ArtSource/Blender/Triceratops/Triceratops_Final.blend`.
Scena `Triceratops_Final`. Gli import originali e il prototipo precedente sono
conservati nelle altre scene. `Final_HighResolutionArchive` contiene la copia
pulita ad alta risoluzione.
La prova è già impostata in NLA: premere Spazio sulla vista 3D per vedere
alzata e ruggito sopra il basamento. Per provare una singola azione in Blender,
disattivare prima le due tracce NLA e scegliere l'azione `Final_*` nell'Action
Editor. Le clip del file FBX sono esportate separatamente.

## Dimensioni e aspetto

Base: 2,7 m di larghezza, 5,2 m di lunghezza, 0,12 m di altezza. Origine al
centro inferiore; appoggiarla alla superficie del pavimento. Pietra chiara,
piede grafite, bordo sottile color ocra; spigoli smussati.

La superficie è terreno leggermente compresso dal peso: avvallamenti reali
profondi fino a 2,7 cm, con raccordi ampi e graduali. Le zone di pressione
derivano dalla posizione dello scheletro e sono ammorbidite su circa 13 cm.
Il colore è uniforme, con una grana sottile: nessuna sagoma scura dipinta e
nessun solco netto attorno alle singole ossa. Le texture sono
`AssemblyBase_TerrainColor.png` e `AssemblyBase_TerrainNormal.png`.
Le versioni precedenti sono conservate nelle collezioni nascoste
`Final_FlatBaseArchive` e `Final_CarvedBaseArchive`.
Le ancore mantengono le posizioni tridimensionali corrette dello scheletro.
Usare un Box Collider semplice per la base, senza Mesh Collider dell'impronta.

La scala del dinosauro è ridotta uniformemente all'80% della scansione per la
fascia fra parete e panche. Le proporzioni restano uniformi. Lo scheletro ha
circa 60.000 triangoli, una mesh animata, massimo quattro pesi per vertice e
texture a 2K. Il basamento completo ha 16.036 triangoli; gli avvallamenti
sono geometria reale anche nei file FBX e GLB.

## Gerarchia Unity

Creare un parent `TriceratopsStation` e collocare sotto di esso i tre moduli:

```
TriceratopsStation
├── Triceratops_BaseRoot
│   ├── Base_Slab / Base_Foot / Base_Inlay
│   └── Socket_Head / Socket_Torso / Socket_Pelvis / Socket_Tail / ...
├── Triceratops_PuzzleRoot_Final
│   └── Piece_Head / Piece_Torso / Piece_Pelvis / Piece_Tail / ...
└── Triceratops_FinalRoot
    └── Triceratops_FinalRigOffset / Triceratops_FinalRig / Triceratops_Skeleton
```

Spostare o ruotare l'intera stazione dal parent. Conservare le trasformazioni
interne importate: un FBX può avere una rotazione di conversione degli assi
sul contenitore, diversa dal GLB. Non azzerarla alla cieca. I pivot delle parti
sono centrati; gli otto Socket definiscono la posa di ricostruzione.
Il manifest riporta coordinate Blender solo per diagnostica: non copiarle
direttamente negli assi Unity.

Per allineare il puzzle alla base già posizionata, selezionare TriceratopsStation
e usare Tools > FossilAR > Allinea puzzle Triceratops alla base, fuori da Play
Mode. Il comando confronta Piece_* e Socket_* per tutti gli otto identificativi,
calcola una trasformazione comune e procede solo se l'errore massimo è inferiore
a un millimetro. Modifica esclusivamente posizione, rotazione e scala del
contenitore del puzzle, con Undo; non modifica mesh, singoli pezzi o ancore.
Salvare la scena dopo il controllo visivo. La diagnostica temporanea è in
Temp/ExcavationCompile/triceratops_alignment.json.

Verifica Unity del 20 ottobre 2026: base GLB e puzzle FBX della scena Museum
allineati su tutte le otto ancore, con errore massimo inferiore a 0,001 mm.

La parte animata usa una posa di riposo tecnica dell'armatura. Per vederla
nella posa a terra, l'Animator deve valutare RiseUp al tempo zero.
Preparare il prefab animato sotto lo stesso parent prima di abilitarlo.

## Interazione e premio

Il montaggio e il premio vengono configurati dal comando manuale
Tools > FossilAR > Prepara puzzle Triceratops. La guida aggiornata
è [TriceratopsGameplay.md](TriceratopsGameplay.md). Il comando usa gli otto
prefab preparati in Assets/Prefabs/Fossils, senza cambiare la scala.

Il flusso configurato è:

1. Otto prefab afferrabili con identità, Rigidbody e collider già preparati.
2. Incastro al rilascio per prossimità alla corretta ancora, con guida trasparente.
3. Posizionamento in ordine libero, blocco dei doppioni e conteggio delle parti.
4. Disattivazione dei collider di raccolta dei pezzi montati.
5. Animator Generic con RiseUp seguito da Roar, raccordo di 0,12 secondi.
6. Audio del ruggito facoltativo da assegnare e verifica sul dispositivo.

Quando il puzzle è completo, il controller disabilita i renderer delle
parti montate, attiva il modello animato nella stessa stazione e avvia RiseUp dal
tempo zero. La base rimane visibile. Il modello animato è configurato per partire dalla stessa posa del puzzle.
Dopo un nuovo export controllare visivamente il passaggio in Play Mode. Gli Empty Socket restano
riferimenti e non vengono renderizzati.

Le sei clip esportate sono RiseUp, Roar, Walk, RoarToWalk, Fall e IdleGround,
a 60 fps. Ogni clip include una correzione verticale dell'oggetto per mantenere
la scansione sopra il basamento. L'audio viene gestito in Unity.

## Sorgente ed esportazioni

La rifinitura del 22 ottobre ha corretto i dettagli dei tagli senza cambiare
scala, pivot, otto parti o ancore. L'armatura conserva 139 ossa e le sei clip.
I riferimenti Unity a mesh, materiali e clip utilizzate sono stati preservati.
Non occorre ricreare i fossili dopo il riordino: prefab e asset applicati
restano quelli salvati.

Per nuovi export usare Tools/Blender/export_triceratops.py dopo avere salvato
Triceratops_Final.blend. Esporta puzzle, modello animato e base FBX/GLB negli
stessi percorsi; non ricostruisce il modello e non salva il sorgente Blender.
Prima di usarlo leggere [Tools.md](../Tools.md) e controllare le opzioni di importazione
Unity dopo un nuovo export. I vecchi script di costruzione non sono la pipeline
corrente: quelli recuperabili sono conservati nell'archivio esterno.

Le anteprime sono in ArtSource/Blender/Triceratops/Previews. Alcune precedono
l'ultima rifinitura; possono essere aggiornate con le utility di presentazione.
Il rapporto final_asset_report.json conserva il contesto artistico iniziale;
per lo stato attuale fare riferimento a [ProjectStatus.md](../ProjectStatus.md).
