# Strumenti conservati

## Editor Unity

In `Assets/Scripts/Editor/Excavation`, esclusi dalla build:

| File | Funzione |
| --- | --- |
| TriceratopsAssemblySetup | Tools → FossilAR → Prepara puzzle Triceratops, configurazione manuale con Undo |
| AlignTriceratopsAssembly | Allineamento alle otto ancore della base |
| CenterFossilModel | Centratura nel contenitore del reperto |
| FossilConvexColliderWindow | Finestra del generatore CoACD |
| FossilConvexGeometry | Lettura mesh e preparazione input |
| FossilConvexJob | Processo Python cancellabile |
| FossilConvexApply | Salvataggio e collegamento dei collider al Grab |

Gli Editor IA sono in `Assets/Scripts/Editor/AI`, la preparazione del pannello in
`Assets/Scripts/Editor/Analysis` e la diagnostica Link in
`Assets/Scripts/Editor/Diagnostics`. Sono conservati il controllo della connessione
al provider IA selezionato e la diagnostica Link facoltativa. I validatori dedicati e Tools/Tests sono rimossi.

FossilMuseumSetup offre **Tools → FossilAR → Collega Canvas analisi** (anche
**Prepara analisi fossili 3D**) per collegare un'istanza del nuovo prefab
FossilAnalysisCanvas allo scanner e al rig della scena aperta. Con Undo, senza
salvare automaticamente. Rimuove UIDocument/UIRenderer dal sistema precedente,
mantiene manager e impostazioni IA e prepara l'EventSystem XR. Non modifica
i prefab dei fossili. **Seleziona prefab Canvas analisi** crea il prefab se
manca e lo seleziona; preserva le modifiche gia fatte a un prefab esistente.
L'authoring avviene in Prefab Mode con i componenti uGUI; la vecchia finestra
di anteprima UXML e stata rimossa. Guida: [Interfaccia Quest](Gameplay/Interfaccia-Quest.md).

`Assets/Scripts/Editor/Locomotion/ComfortSetup.cs` aggiunge il comando manuale
Tools → FossilAR → Configura locomozione comfort. Prepara i layer, gli override
del rig e il prefab TeleportPoint; non piazza destinazioni e non parte da solo.
Uso e limiti: [TeleportLocomotion.md](Gameplay/TeleportLocomotion.md).
Il comando nello stesso file **Tools → FossilAR → Ripristina movimento libero**
riabilita lo stick sinistro e corregge le maschere Grabbable con Undo. Non
riabilita salto o world pulling e non elimina i punti di teletrasporto.

## Blender

In `Tools/Blender`:

| File | Funzione |
| --- | --- |
| export_triceratops.py | Esporta i quattro moduli dal sorgente corrente, senza ricostruire o salvare il blend |
| export_museum_environment_current.py | Esporta i sette moduli museo/grotta accettati |
| fit_cave_collision_skins.py | Guide sottili delle rocce e controllo del passaggio |
| render_triceratops_parts_catalogue.py | Tavola dei pezzi |
| render_triceratops_profile.py | Vista laterale del dinosauro |

Salvare prima il relativo sorgente. Per eseguire uno script dalla radice:

```powershell
& 'C:/percorso/blender.exe' --background --python Tools/Blender/export_triceratops.py
```

Gli exporter e i renderer aprono il file salvato; non leggono modifiche non salvate di
un'altra istanza Blender. Dopo modifiche ai pezzi, mantenere coerenti mesh
statiche e animata: l'export non ricostruisce rig, separazioni o pesi.
fit_cave_collision_skins.py è una libreria di supporto dell'export museo:
eseguirla da sola non modifica il modello.

## Altri strumenti

- `Tools/Collision`: worker, installazione, requirements e licenza CoACD.
- `Tools/LinkDiagnostics/Watch-Link.ps1`: monitor host facoltativo.
- `Tools/Maintenance/git-manual.ps1`: operazioni Git solo su richiesta esplicita.
- `Tools/Maintenance/set-git-manual-mode.ps1`: modalità manuale su un nuovo clone.

Le vecchie ricette di costruzione, resize, importazione e riordino sono rimosse.
Link è disabilitato per impostazione iniziale sui nuovi PC e si abilita da
Tools → Link Diagnostics → Record on Play. Preferenze già scelte dall'utente
sul PC attuale restano valide.

## Ricette storiche esterne

19 script recuperati sono indicizzati in Documents/FOSSILREVIVE_Archivio/BlenderTools_2026-10-23/README.md, con ZIP accanto. Non sono parte del commit Unity e vanno trasferiti separatamente. Alcuni richiedono input superati: leggere l’indice prima di riutilizzarli. Dieci ricette non sono risultate recuperabili; l’elenco è nell’archivio.
