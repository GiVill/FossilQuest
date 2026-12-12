Fossil Quest — Configurare la guida IA

Groq genera le risposte e trascrive le domande registrate dal microfono.
Azure Speech legge le risposte con la voce italiana Isabella.

1. Crea la chiave Groq

Accedi a GroqCloud, seleziona il progetto da usare e apri API Keys.
Premi Create API Key, dai alla chiave il nome Fossil Quest e copiala.
Console Groq — https://console.groq.com/keys

2. Crea la chiave Azure Speech

Accedi al portale Azure con una sottoscrizione attiva. Cerca Speech
nel Marketplace e crea la risorsa. Scegli la sottoscrizione, il gruppo
di risorse, il nome e il piano tariffario. Imposta la regione
su France Central, perché il gioco usa l’endpoint francecentral.
Quando la risorsa è pronta, aprila e vai in Keys and Endpoint
(Chiavi ed endpoint). Copia KEY 1 oppure KEY 2.
Portale Azure — https://portal.azure.com/
Guida Microsoft — https://learn.microsoft.com/azure/ai-services/speech-service/get-started-text-to-speech

3. Configura Unity

Per sviluppare in Editor puoi creare in Windows le variabili utente
GROQ_API_KEY e AZURE_SPEECH_KEY, poi riavviare Unity Hub e l’Editor.

Per creare un APK da usare in una demo privata, apri in Unity
Tools > FossilAR > Configura chiavi IA. Incolla le chiavi nei campi
Groq e Azure Speech e premi Salva chiavi locali. Unity le leggerà da
Assets/Resources/Local/GroqCredentials.json. Se preferisci creare il file
a mano, copia e rinomina Docs/Setup/GroqCredentials.example.json
e compila apiKey per Groq e azureSpeechKey per Azure.

Tieni il JSON con le chiavi vere fuori dallo ZIP dei sorgenti. Il file
in Resources viene incorporato nell’APK e le chiavi sono estraibili.
Usa chiavi dedicate per la demo privata e tieni l’APK riservato.

4. Prova la guida

Apri Museum e avvia Play Mode. Seleziona UI > AnalysisUI > FossilAnalysis
e premi Test Groq (solo testo) nel LLM Manager. Nel visore puoi usare
anche Verifica connessione sulla parete Impostazioni.

Sul Quest connesso a Internet prendi un reperto pulito e premi A per
avviare l’analisi. Consenti il microfono quando richiesto. Con il
pannello aperto, tieni premuto A per fare una domanda e rilascia per
inviarla. Controlla che la domanda compaia trascritta, che arrivi
la risposta e che si senta la voce se è attiva nelle impostazioni.
