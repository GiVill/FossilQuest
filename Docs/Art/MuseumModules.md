# Moduli espositivi

Sorgente Blender: `ArtSource/Blender/MuseumModules.blend`.
Esportazioni indipendenti: `Assets/Models/MuseumModules/WallFrameStand.glb` e `Plaque.glb`.
Anteprima attuale: `ArtSource/Blender/MuseumModules_Preview_v3.png`.
Le versioni precedenti sono state rimosse durante la pulizia del 7 ottobre 2026; sorgente ed export definitivi sono conservati.

## WallFrameStand

- Ingombro: 1,80 × 1,40 × 0,115 m (larghezza × altezza × profondità).
- Cornice: 4 elementi separati color calcare, larghezza 0,04 m e profondità 0,035 m; angoli tagliati e giunzioni oblique. Apertura nominale 1,72 × 1,32 m, utile dopo il profilo interno grafite 1,708 × 1,308 m.
- Pannello posteriore, supporto e rinforzo separati; centro libero per il reperto.
- Pivot principale al centro del retro, sul piano di contatto con il muro.
- `SocketAnchor` è un Empty esportato: punto di riferimento per aggiungere lo XR Socket Interactor in Unity. Posizione da adattare al reperto.
- Profilo interno grafite e piccolo accento ocra. Supporto largo 0,28 m con rinforzo rastremato e sporgenza invariata.
- 12 mesh, 1.540 triangoli.

## Plaque

- Piastra: 0,65 × 0,18 × 0,015 m, inclinata di 8° verso chi osserva dall'alto.
- Con inclinazione e attacco a muro: ingombro 0,65 × 0,1795 × 0,0501 m. Lo spessore della piastra resta invariato; l'ingombro in profondità comprende inclinazione e attacco.
- Base, quattro bordi, superficie frontale e attacco a muro separati.
- Pivot principale al centro del retro dell'attacco a muro.
- Superficie senza testo; `TextCanvasAnchor` indica posizione e inclinazione per Canvas World Space e TextMeshPro. Area utile consigliata: 0,616 × 0,148 m. Orientare il fronte del Canvas verso l'osservatore.
- Angoli tagliati, bordo grafite sottile e accento ocra, coordinati alla cornice.
- 8 mesh, 1.088 triangoli.

## Unity

Unità in metri; root di entrambi i GLB all'origine, rotazione identità, scala 1.
La nuova misura è incorporata nella geometria: riportare la scala delle istanze e degli eventuali contenitori ridimensionati a (1, 1, 1), rimuovendo il precedente fattore 1,5.
I GLB hanno asse Y verticale e fronte verso +Z. Il progetto contiene già glTFast.
Materiali inclusi: calcare opaco, grafite, fondo scuro, avorio e ocra fossile. Colori e finiture sono inclusi nei GLB senza texture esterne.
Totale: 2.628 triangoli. Gli export sono verificati: un solo modello per GLB, pivot all'origine e nessun oggetto dello studio di anteprima.
Le trasformazioni geometriche e i bevel sono applicati. Mesh chiuse, normali esterne.
Nessun collider, testo o componente XR è incluso nei modelli.
Usare Box Collider sulle parti solide, evitando un unico collider che chiuda l'apertura della cornice.

La scena `Museum_Modules` presenta i modelli assemblati: Plaque si trova 0,86 m sotto WallFrameStand. Questo offset di presentazione non è incluso nel GLB indipendente.
`Museum_Preview` contiene camera, luci e parete solo per l'anteprima. La scena originale `Scene` è conservata.

Per modifiche future aprire il sorgente Blender e riesportare separatamente WallFrameStand e Plaque come GLB selezionando soltanto il rispettivo contenitore. Conservare nomi, pivot e file .meta Unity. I vecchi generatori di costruzione sono stati rimossi.
