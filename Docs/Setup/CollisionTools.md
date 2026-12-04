# Collider automatici offline

Unity: **Tools > FossilAR > Collider fossile automatico (CoACD)**.
Selezionare il contenitore di un solo reperto nella Hierarchy o in Prefab Mode.
L'anteprima non cambia il modello. Applica salva le mesh in
Assets/Generated/FossilColliders e aggiorna i collider e la lista XR Grab.

## Installazione su un altro PC

Python 3.10 a 64 bit. Dalla radice del progetto:

```powershell
& ./Tools/Collision/Setup-CoACD.ps1 -Python 'C:/percorso/python.exe'
```

Lo script installa le versioni di requirements.txt in Tools/Collision/.venv
(CoACD, NumPy e fast-simplification), senza Git né installazioni globali.
Rieseguire il comando per aggiornare una precedente installazione del tool.
Non trasferire la .venv: ricrearla e, se necessario, scegliere il nuovo python.exe
nelle opzioni della finestra. Python serve solo per generare nuovi collider;
le mesh già applicate sono pronte e non richiedono dipendenze nella build Quest.

## Uso e limiti

Partire da 8–16 volumi, qualità Rapida, 32–64 vertici per volume e soglia 5 cm;
controllare l'anteprima soprattutto su corna e cavità. Meno volumi e vertici
semplificano la collisione ma possono perdere precisione. La soglia CoACD non
è una garanzia di errore massimo. Copertura e sporgenza sono stime su campioni.
Usare il minimo sufficiente e misurare le prestazioni nel visore.

Oltre 200.000 triangoli o 500.000 vertici il tool usa una copia temporanea
della mesh, semplificata per CoACD. La qualità Rapida, Standard e Dettagliata
punta rispettivamente a 15.000, 30.000 e 60.000 triangoli sulla copia.
La finestra mostra i conteggi prima e dopo la preparazione. La copertura usa
campioni del modello sorgente e la sporgenza è stimata sulla copia.
Il limite d'ingresso è di tre milioni di triangoli o vertici per reperto.

I collider applicati sono convessi e accompagnano il Rigidbody del reperto.
La geometria visibile e le impostazioni di importazione rimangono intatte.
Il gruppo COL_FossilConvex sostituisce quello precedente; gli altri collider
solidi vengono disattivati se l'opzione è attiva. I trigger sono conservati.
Ctrl+Z ripristina la configurazione. Salvare il prefab dopo il controllo visivo.

Lavori temporanei in Temp/ColliderJobs. Il calcolo parte solo su richiesta;
chiudere la finestra o annullare termina il worker avviato dal tool.
I mesh asset restano dopo Undo per consentire Redo: non cancellarli se usati
da scene o prefab. I collider dei pezzi montati vengono disattivati dal puzzle.
Le vecchie suite di test e i comandi di verifica dedicati sono stati rimossi.

CoACD è MIT: Tools/Collision/ThirdParty/CoACD_LICENSE.txt.
Dettagli del gioco: [Excavation.md](../Gameplay/Excavation.md).
