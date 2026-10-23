# Diagnostica Link

Nessuna dipendenza aggiuntiva. In Unity il menu **Tools > Link Diagnostics > Record on Play**
è disattivato inizialmente sui nuovi PC; abilitarlo solo per una diagnosi.
Le preferenze già salvate sul PC corrente sono conservate. Quando attivo, Play crea una cartella univoca in
`Logs/LinkDiagnostics/` (gia esclusa da Git).

## Uso

1. Avvia Link via cavo o Air Link e premi Play normalmente.
2. Riproduci il problema. Se Unity risponde, usa **Mark problem now** appena lo noti.
3. Ferma Play. Il monitor esterno raccoglie ancora 10 secondi di chiusura.
4. **Open latest recording** apre la cartella. Condividi quella cartella per la diagnosi.

- `unity.jsonl`: un campione al secondo e gli eventi OVR di presenza, tracking e focus;
  stato dei sottosistemi XR e della camera, tempi frame medi/massimi, conteggio warning/errori.
- `host.jsonl`: processi ogni 2 secondi, GPU NVIDIA ogni 10 secondi quando disponibile,
  eventi classificati dai log Meta e crash del registro Applicazione di Windows.
- `markers.txt`: istanti UTC segnati manualmente.
- `stop.request`: segnale di arresto; non e un errore.

Ogni riga JSON ha un timestamp UTC. Gli eventi Meta mantengono anche l'ora locale
scritta dal produttore del log: il timestamp UTC del monitor e l'ora di lettura,
che puo essere ritardata dal buffering di Link. Si leggono solo righe nuove;
la rotazione dei log durante la sessione e gestita.

Il monitor PowerShell e nascosto e indipendente da Unity: resta vivo se l'Editor
si blocca o termina senza notificare la chiusura. Si arresta comunque entro un'ora
o 32 MiB di output. Il file Unity e limitato a 16 MiB. Per terminare anticipatamente
usa **Stop host monitor** oppure crea `stop.request` nella cartella della sessione.
Se PowerShell non parte, il file Unity resta disponibile; l'assenza di `host.jsonl`
indica che la parte esterna non e stata avviata.

## Interpretazione

- `process_changed`: un processo e sparito/ripartito; non prova da solo un crash.
- `windows_application_crash`: Windows ha registrato un crash, con modulo e codice.
- `usb_lost`: perdita USB; puo essere anche uno scollegamento volontario.
- `link_stream_metrics`: contatore Glitches, Deadline e Transmission in millisecondi
  riportati da Link. Non sono un test ping e non identificano da soli la causa dei ritardi.
- `video_timing_error`: Link non trova il riferimento temporale di decodifica video.
- `unity_heartbeat_state: stale`: Unity non scrive da oltre 10 secondi; puo essere
  pausa, fine Play, finestra bloccata o crash, non necessariamente perdita di Link.
- Perdita di focus/presenza puo essere normale togliendo il visore o aprendo un menu.
- `updatedCameras` e una fotografia al momento del campionamento, non una misura
  del framerate della camera; `IsPlaying` non distingue camera reale e mock.
- Il logger copre USB e Air Link, ma non presume quale trasporto sia attivo.
  Il test USB e i dettagli della rete restano verifiche separate.

Non vengono salvati foto, coordinate della testa, account, token, chiavi API,
contenuti dei messaggi Unity o risposte AI. Dei log Meta vengono estratti solo
categorie, timestamp, codici e le tre metriche numeriche dello stream, non le righe
complete. I file restano locali.
Non vengono riavviati servizi o modificate impostazioni del visore/rete.

Il recorder viene creato solo in Play dall'integrazione Editor: non modifica le
scene e non si avvia automaticamente nelle build Android.
