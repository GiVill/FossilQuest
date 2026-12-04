# Configurazione IA e credenziali

## Punto unico di accesso

`LLMManager.Settings` espone un oggetto `AISettings` serializzabile con provider,
modello Google, modello Groq, thinking, budget Google e System Prompt generale. I trasporti leggono
questo oggetto senza copie proprie. Il budget Groq resta 512 token, come prima.
Museum usa Groq con `qwen/qwen3.8-27b`.

Esempio per la futura UI, sul thread Unity e a richiesta conclusa:

```csharp
AISettings settings = manager.Settings;
settings.provider = AIProvider.GroqFast;
settings.groqModel = "id-del-modello";
settings.SetApiKey(AIProvider.GroqFast, chiaveInserita);
```

`GetModel(provider)` e `GetApiKey(provider)` servono i trasporti; `Model` e
`ProviderName` descrivono la selezione corrente. Le chiavi restano in campi
privati `[NonSerialized]`: né Inspector né `JsonUtility.ToJson(settings)` le
salvano. `SetApiKey` modifica solo la memoria; una stringa vuota rimuove
l'override. Non usare log o serializzazioni indiscriminate di credenziali.
Non sono stati aggiunti UI utente, backend o persistenza.

Precedenza delle chiavi per provider:

1. Override di sessione, anche dal PasswordField del LLM Manager in Play.
2. Ambiente del processo: `GEMINI_API_KEY` oppure `GROQ_API_KEY`.
3. File esistente in `Assets/Resources/Local`, per le build Quest private.
   Il file viene letto una volta per configurazione.

Non è incluso un caricatore `.env`. In sviluppo un launcher può caricare un
`.env` esterno ad Assets nell'ambiente del processo; il file deve restare
privato. Un `.env` non cifra i segreti e non è una soluzione per un APK.

## Istruzioni della guida

**FossilAnalysis → LLM Manager → System Prompt** permette di modificare il tono
e il comportamento comuni senza duplicarli negli otto profili. Il testo
predefinito presenta una guida esperta e partecipe: dà del tu, collega anatomia
e funzione, usa paragoni semplici e segue la conversazione senza ripetersi.
Invita a osservare strutture descritte, senza inventare dettagli visivi o
sostenere di ricevere immagini. Risposte in italiano, massimo 100 parole,
in un breve paragrafo. Nessuna identità o mascotte specifica imposta.

`AISettings.BuildSystemPrompt` unisce istruzioni generali e contesto del
profilo in un unico messaggio system. `LLMManager.Analyze` lo include a ogni
richiesta, prima di cronologia e domanda. Le istruzioni generali aggiornate
valgono per le richieste successive senza cancellare chat o domande completate;
un campo vuoto ripristina il testo predefinito. I profili restano dedicati ai singoli reperti. Il test tecnico
**Rispondi soltanto OK** continua a usare solo il proprio messaggio di prova.
Ogni reperto conserva in memoria l'introduzione e tre approfondimenti:
**Com'era da vivo?**, **Come lo sappiamo?**, **Raccontami una curiosità**.
Il testo completo di ogni domanda è in `FossilDialogueSession.GetPrompt`;
la UI usa gli stessi identificativi e le etichette di `GetLabel`.
La domanda è consumata solo dopo una risposta riuscita, poi resta disabilitata.
Alla riapertura si legge tutto lo storico e si riprende dalle domande rimaste.
**Analizza modello** non rigenera introduzioni già riuscite. Per confrontare
configurazioni su una conversazione nuova occorre una nuova partita.

## Domande vocali nel museo

Nella schermata di analisi, dopo l'introduzione del reperto, tieni premuto **A**
sul controller destro e rilascialo per inviare la domanda. In Play Mode puoi
usare anche **V**. Sul Quest consenti l'accesso al microfono al primo utilizzo.
Un messaggio può durare fino a 20 secondi. Chiudere il pannello interrompe la
registrazione, l'elaborazione o la riproduzione.

In `Assets/Resources/Local/GroqCredentials.json`, lascia la chiave Groq in
`apiKey` e inserisci la chiave di **Azure Speech** in `azureSpeechKey`.
In Editor puoi usare anche la variabile `AZURE_SPEECH_KEY`, che ha precedenza.
La risorsa Azure deve essere in **France Central** (`francecentral`).

Groq trascrive in italiano con Whisper Large v3 Turbo. Il modello già
selezionato in Unity risponde usando la scheda e la cronologia del reperto.
Domanda e risposta vengono mostrate nella chat. Azure legge la risposta con
**Isabella** (`it-IT-IsabellaNeural`). Le domande vocali sono aggiuntive
rispetto ai tre approfondimenti. Se Azure non è configurato o non risponde,
la risposta rimane disponibile in chat.

## Come salvare quando arriverà la UI

Ricerca sulle documentazioni ufficiali, 10 novembre 2026:

- **Preferenze:** provider, modelli e parametri possono andare in PlayerPrefs
  oppure in JSON in `Application.persistentDataPath`. PlayerPrefs non è
  cifrato e non va usato per dati sensibili.
  [Unity PlayerPrefs](https://docs.unity.com/en-us/engine/6000.3/script-reference/unityengine/playerprefs).
- **Chiave del progetto:** custodirla sul backend, con chiamate autenticate
  dal client al proxy. Google raccomanda di non incorporarla nei client
  web/mobile; sul server usare ambiente o secret manager.
  [Google API key security](https://ai.google.dev/gemini-api/docs/api-key).
- **Chiave personale dell'utente:** tenerla in memoria se non serve ricordarla.
  Per salvarla su Quest/Android, la proposta è cifrare la stringa con una
  chiave crittografica generata in Android Keystore e conservare soltanto il
  cifrato nell'area privata dell'app. Keystore custodisce chiavi crittografiche,
  non direttamente una stringa API. Prevedere anche cancellazione e adattatori
  nativi per altri sistemi. Questo deposito non è ancora implementato.
  Il segreto resta accessibile durante la richiesta: la cifratura locale
  non protegge da un processo compromesso.
  [Android Keystore](https://developer.android.com/privacy-and-security/keystore).
- **Resources:** Unity include anche risorse non referenziate nella build.
  I file locali sono esclusi dalla condivisione ma estraibili dall'APK.
  Prima di distribuire l'app rimuoverli da Resources e sostituire questa fonte;
  eliminare soltanto `Resources.Load` non li esclude dalla build.
  [Unity Resources](https://docs.unity3d.com/6000.3/Documentation/Manual/LoadingResourcesatRuntime.html).

Il futuro caricamento delle preferenze e il deposito sicuro alimenteranno
questo stesso oggetto con `SetApiKey`; manager e trasporti non dovranno conoscere
il formato dei salvataggi. Applicare le modifiche quando `manager.IsBusy` è
falso. Cambiare provider/modello conserva lo storico del reperto, che viene
reinviato integralmente nelle richieste successive. Nessun fallback automatico
fra provider. Nessun salvataggio delle conversazioni su disco.
