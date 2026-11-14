# Moduli dell'ambiente

Cartella: Assets/Models/MuseumEnvironment.
Sorgente: ArtSource/Blender/MuseumCaveOriginal/Museum_OriginalCave_Window.blend.

| Asset | Contenuto |
| --- | --- |
| Museum_SingleEntrance.glb | Museo e aperture. |
| Cave_Original_Connected.glb | Sei rocce separate nella forma approvata. |
| Cave_Earth.glb | Pavimento continuo dello scavo. |
| Museum_FixedWindow.glb | Solo vetro, origine sulla geometria. |
| Window_Exterior_Parallax.glb | Terra scenografica e rocce vicine. |
| Window_Landscape_Backdrop.glb | Fondale curvo, materiale unlit. |
| Cave_Collision_Guides.glb | Quattordici cubi guida per i collider. |
| Cave_Collision.prefab | Guide con Box Collider e renderer disabilitati. |

In scena usare il prefab Cave_Collision, non il GLB delle guide:
il GLB non contiene componenti fisici Unity. Non azzerare i Transform dei
figli di pietre, vetro e collider: mantengono l'allineamento e i pivot centrati.
Il modulo ThresholdRocks è escluso dalla configurazione attuale.
Guida di modifica: [MuseumExcavation.md](MuseumExcavation.md).
