# Museo e grotta in Unity

Aprire Assets/Scenes/Museum.unity. La scena è già configurata e il passaggio
museo/grotta è stato provato nel visore. In MuseumEnvironment i sei modelli
visivi e Cave_Collision sono fratelli. Non fare Reset sui figli delle rocce,
del vetro o dei collider: le loro trasformazioni conservano i pivot centrati.

## Collisioni

- Cave_Collision nel prefab MuseumEnvironment: 14 Box Collider statici non trigger, senza Rigidbody
  e con renderer disabilitati; due lastre sottili per roccia e due chiusure verso il museo.
- Cave_Earth: Mesh Collider statico non convesso per seguire il pavimento ondulato.
- Vetro: Box Collider.
- Fondale e scenografia esterna: senza collider.

Non aggiungere Mesh Collider complessi alle rocce. Il GLB Cave_Collision_Guides
serve come guida modificabile; da solo non configura collider Unity.
Il vecchio modulo ThresholdRocks rimane escluso.

## Ritocchi da Blender

Salvare ArtSource/Blender/MuseumCaveOriginal/Museum_OriginalCave_Window.blend.
Eseguire manualmente Tools/Blender/export_museum_environment_current.py in
Blender in background. Esporta il file salvato, senza ricostruire le rocce;
controlla le geometrie e aggiorna i sette GLB in Assets/Models/MuseumEnvironment,
conservandone i .meta. I file temporanei sono in Temp/MuseumEnvironmentExport.
L'utility non modifica o salva Museum.unity.

Attendere l'importazione Unity. Se cambiano le guide dei collider, aggiornare
anche dimensioni/pose dei Box Collider nel prefab Cave_Collision: l'export GLB
non rigenera automaticamente i componenti del prefab. Controllare sempre che
il percorso sia libero all'altezza degli occhi e che non ci siano vie verso il vuoto.

## Fondale

L'immagine resta piatta: la profondità stereoscopica viene dalle rocce e dal
piano vicini. Nel Quest sono stati osservati sgranatura e bordo dell'immagine
nel cielo. L'utente ha rimandato questi ritocchi; non sono parte del lavoro attuale.
