# Stato del progetto — 23 ottobre 2026

Unity 6000.3.10f1, URP, XR Interaction Toolkit 3.3.2, Meta XR SDK 205.
Scena principale: `Assets/Scenes/Museum.unity`. Target: Quest.

## Ambiente

Museo collegato alla grotta originale con un ingresso e una finestra di vetro.
Rocce separate, pavimento continuo e collider a cubi sottili. Il fondale rimane
sgranato e ne è visibile il bordo nel cielo: intervento rimandato dall'utente.

## Scavo e strumenti

Un punto genera casualmente un fossile alla volta senza ripetizioni. Dodici
colpi validi nella zona fanno emergere il reperto; la raccolta avvia il
successivo. Il terreno non viene deformato. Particelle leggere e vibrazione
accompagnano i colpi. Piccone da 95 cm, una mano, presa fissa sul manico e punta
in basso: Grip prende/equipaggia, il secondo clic lascia. Il rig mostra i
controller, senza modelli di mani aggiunti.

## Triceratops

Otto prefab definitivi, collider composti, stazione e incastri configurati.
Scala attuale approvata: non ridimensionare. Base 2,7 × 5,2 m.
Guida entro 80 cm; rilascio entro 35 cm per montare il pezzo corretto.
Ordine libero, blocco dei duplicati e disattivazione della fisica sul pezzo
montato. Al completamento: RiseUp → Roar, poi posa finale in piedi.
Nessun audio del ruggito assegnato; nessun salvataggio fra sessioni.

Il 22 ottobre sono stati rifiniti i tagli e tre piccole porzioni del sacro
assegnate alle zampe. Pivot, scala, nomi e riferimenti dei prefab sono conservati.
Collider posteriori: otto volumi a sinistra e sette a destra. La consegna aveva
superato 18 pose delle sei clip e 131 controlli Unity. Le suite e i rapporti
temporanei sono stati rimossi nella successiva pulizia richiesta dall'utente.

## Prossimo lavoro

Provare nel Quest il ciclo completo degli otto pezzi, il raccordo al premio,
comfort e prestazioni. Poi decidere gli aggiustamenti di interazione. Fondale,
audio e persistenza restano attività successive, non autorizzazioni a
implementarle automaticamente.

## Configurazioni locali

La chiave OpenRouter è in una risorsa locale ignorata, senza credenziali nel
sorgente. Python CoACD va ricreato su ciascun PC solo se serve generare collider;
quelli già salvati funzionano senza Python. Git è esclusivamente manuale.

## Riordino per il trasferimento — 23 ottobre

Guide centralizzate in Docs; AGENTS.md rimane l'ingresso nella radice.
Rimossi test personalizzati, validatori dedicati, ricette superate e backup
obsoleti. Conservati gli strumenti operativi descritti in Tools.md.
La chiave OpenRouter è ora una risorsa locale ignorata: riconfigurarla sull'altro PC.
I sorgenti artistici, la scena, i prefab e gli asset definitivi sono conservati.

19 ricette storiche sono recuperate e indicizzate fuori dal progetto:
Documents/FOSSILREVIVE_Archivio/BlenderTools_2026-10-23, con ZIP accanto.
Dieci script eliminati non sono risultati recuperabili; l'elenco è nell'indice
esterno. Non sono necessari per usare i modelli finali salvati.
La sintassi dei file recuperati è verificata; non sono stati eseguiti.
