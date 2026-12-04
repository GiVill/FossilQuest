# Guida allo stile UI — Fossil Quest (Meta Quest 3)

Regole condivise per progettare, creare e uniformare tutte le interfacce utente del progetto: schermata iniziale (`StartMenu`), pannello di analisi dei reperti (`FossilAnalysisCanvas`), bacheca Impostazioni da parete nel museo e HUD/Hint contestuali vicini alla mano.

---

## 1. Identità visiva e naming

- **Nome univoco in UI**: usare sempre **`FOSSIL QUEST`** nei titoli, negli occhielli e nei messaggi visibili al visitatore (evitare di alternare `FossilRevive` e `FossilQuest`).
- **Due registri, stessa famiglia cromatica**:
  - **Registro *Hero* (`StartMenu`, Passthrough)**: logo 3D scolpito nel font `UNIQUE` e lastre di pietra in sabbia, terracotta e terra scura.
  - **Registro *Museo / HUD* (Pannello Analisi, Bacheca Parete, Hint)**: tema scuro caldo ad alto contrasto che riprende gli stessi accenti archeologici (sabbia oro, terracotta, verde oliva) per mantenere riposante la lettura in VR e far risaltare i reperti 3D.

### Palette ufficiale — Registro Museo / HUD

| Token | RGB (0–1) | HEX | Utilizzo |
| :--- | :--- | :--- | :--- |
| `Background` | `(0.090, 0.071, 0.063)` | `#171210` | Fondo esterno del pannello |
| `SurfaceCard` | `(0.137, 0.106, 0.090)` | `#231B17` | Card / colonne interne |
| `SurfaceInset` | `(0.071, 0.055, 0.047)` | `#120E0C` | Area chat, viewport 3D, tracce slider, box stato |
| `BorderSubtle` | `(0.431, 0.353, 0.286)` | `#6E5A49` | Bordi `1–2 px` (alpha `0.35–0.50`) |
| `AccentSand` | `(0.878, 0.745, 0.592)` | `#E0BE97` | Filetto firma `4 px` in alto, occhielli, progressi |
| `AccentTerracotta` | `(0.792, 0.518, 0.380)` | `#CA8461` | Azioni primarie, hover attivo, registrazione vocale |
| `AccentTerracottaHover` | `(0.855, 0.588, 0.447)` | `#DA9672` | Hover azione primaria |
| `InkPrimary` | `(0.961, 0.925, 0.878)` | `#F5ECE0` | Titoli, testi principali, valori |
| `InkMuted` | `(0.725, 0.651, 0.580)` | `#B9A694` | Sottotitoli, etichette secondarie, hint comandi |
| `ButtonNormal` | `(0.200, 0.149, 0.125)` | `#332620` | Pulsante secondario a riposo |
| `ButtonHover` | `(0.282, 0.212, 0.176)` | `#48362D` | Hover raggio XR |
| `ButtonPressed` | `(0.349, 0.259, 0.212)` | `#594236` | Click con grilletto |
| `ButtonDisabled` | `(0.110, 0.082, 0.071)` | `#1C1512` | Controllo disabilitato / in attesa |
| `StatusOk` | `(0.557, 0.600, 0.275)` | `#8E9946` | Servizio configurato, toggle attivo, reperto analizzato |
| `StatusOkBg` | `(0.153, 0.180, 0.106)` | `#272E1B` | Sfondo badge positivo |
| `StatusError` | `(0.722, 0.290, 0.224)` | `#B84A39` | Errore rete, chiave mancante, azione distruttiva |
| `StatusErrorBg` | `(0.227, 0.106, 0.090)` | `#3A1B17` | Sfondo badge errore / avviso |

---

## 2. Architettura tecnica (Unity + XRI)

- **Stack UI**: usare **uGUI World Space + TextMeshPro SDF diretto**; non usare `UIDocument`/`UIRenderer` né render-to-texture dell'intera UI.
- **Scala fisica canonica**: `RectTransform.localScale = (0.001, 0.001, 0.001)` su ogni Canvas World Space → **1 unità Canvas = 1 mm nel mondo reale** (es. `1440 × 960` = `1,44 × 0,96 m`).
- **Componenti radice standard**:
  - `Layer`: **`UI (5)`** su tutta la gerarchia (oppure `Ignore Raycast (2)` solo per HUD non interattivi come gli hint mano).
  - `Canvas`: `RenderMode.WorldSpace`, `worldCamera = XR Main Camera`, `additionalShaderChannels = TexCoord1`.
  - `CanvasScaler`: `dynamicPixelsPerUnit = 10`.
  - `CanvasGroup`: gestione alpha, fade e blocco input durante animazioni/transizioni.
  - `TrackedDeviceGraphicRaycaster`: `ignoreReversedGraphics = true`, `checkFor2DOcclusion = false`, `checkFor3DOcclusion = false`.
- **Input XR**: mantenere **un solo `EventSystem`** per scena con **`XRUIInputModule`** (`enableXRInput = true`, `enableMouseInput = true`).
- **Separazione View / Logica**:
  - Lo script `*View` sul prefab gestisce solo riferimenti a componenti uGUI, binding eventi e rendering di stato.
  - La logica di gioco, rete o stato sessione vive nei controller dedicati, mai mescolata nel layout.
- **Asset di tema condiviso**: raccogliere colori e sprite 9-sliced comuni in un asset condiviso (`Assets/UI/Shared/` + eventuale `ScriptableObject` tema) in modo che aggiornamenti estetici si propaghino a tutte le schermate.
- **Workflow sicuro**: ogni UI si consegna come **prefab autonomo** in `Assets/Prefabs/UI/`; gli strumenti Editor di collegamento usano `Undo` e **non salvano automaticamente `Museum.unity`**.

---

## 3. Forme, componenti e micro-interazioni

- **Vietati pannelli o pulsanti piatti (`sprite = null`)**: usare sprite 9-sliced ad alta risoluzione condivisi (`Assets/UI/Shared/`):
  - `UI_PanelCard.png`: card con angoli arrotondati (`18 px`) e bordino sottile `1,5 px`.
  - `UI_Button.png`: pulsante arrotondato (`12 px`) con bordino e leggero bevel superiore.
  - `UI_PillBadge.png`: pillola piena per hint, badge tasto `( A )`, semafori stato e badge registrazione vocale.
  - Set di icone minimal uniformi (`Play`, `Mic`, `Reset`, `Rotate`, `Check`, `Warning`, `Close`, `Tools`) al posto di caratteri grezzi (`<`, `>`, `Su`, `Giù`).
- **Firma dei pannelli principali**:
  - Barra accento superiore alta **`4 px`** in `AccentSand` (`#E0BE97`) per l'intera larghezza.
  - Header con occhiello maiuscolo `FOSSIL QUEST  /  <SEZIONE>` + titolo breve + eventuali pulsanti rapidi in alto a destra.
  - Footer discreto con stato operativo corrente e legenda comandi.
- **Stati e feedback dei pulsanti**:
  - `Navigation.Mode.None` su tutti i `Selectable` (evita stati selezionati residui in VR).
  - `ColorBlock.fadeDuration = 0.08f`.
  - Micro-scala morbida su hover/press (`1.03x` / `0.97x`) sui pulsanti principali + feedback audio breve indirizzato al gruppo `UI` di `FossilQuestAudioMixer.mixer`.
  - `raycastTarget = false` su tutti i testi, icone e sfondi decorativi.
- **Azioni distruttive** (es. *Ricomincia visita*): richiedono sempre un **secondo click di conferma** sul posto (*"Conferma ricomincia?"*) con reset automatico dopo ~4 secondi.
- **ScrollRect (chat / liste)**: prevedere sempre una **scrollbar sottile visibile** sul lato destro per segnalare il contenuto scorribile.

---

## 4. Tipografia e leggibilità sul Quest 3

- **Font**: `Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset` (o futuro font brand unico in TMP SDF).
- **Regole TMP obbligatorie**:
  - `enableAutoSizing = false` (il testo non deve mai rimpicciolirsi imprevedibilmente).
  - `extraPadding = true`.
  - `richText = false` sui campi alimentati da rete/IA o testo utente.
  - `raycastTarget = false`.
- **Scala tipografica fissa** (a `localScale = 0.001`, distanza lettura `1,3–1,8 m`):

| Elemento | Dimensione | Stile / Colore | Note |
| :--- | :--- | :--- | :--- |
| Occhiello brand / sezione | `20–22 px` | Maiuscolo, `AccentSand` | Es. `FOSSIL QUEST  /  IMPOSTAZIONI` |
| Titolo pannello | `36–38 px` | Bold, `InkPrimary` | Una riga |
| Titolo card / reperto | `30–34 px` | Bold, `InkPrimary` | Max 1–2 righe |
| Corpo leggibile (chat / info) | **`28–32 px`** | Regular, `InkPrimary` | Mai sotto `26 px` per paragrafi |
| Etichette pulsanti | `24–28 px` | Regular/Bold, `InkPrimary` | Padding laterale `≥ 16 px` (`≥ 8 px` compatti), mai a capo |
| Footer / legenda comandi | `20–22 px` | Regular, `InkMuted` | Una riga chiara |
| Hint vicino alla mano | `22–24 px` | Bold breve, `InkPrimary` | Max 3–4 parole + badge tasto |

---

## 5. Ergonomia VR, layout e spaziatura

- **Dimensioni e distanze pannelli**:
  - Pannelli completi (Analisi, Bacheca parete): larghezza **`1,40–1,55 m`**, altezza **`0,95–1,05 m`**, distanza comoda di lettura **`1,4–1,8 m`**.
  - Bacheche fisse a parete: centro intorno a **`1,45 m`** da terra, con margine visibile rispetto a stipiti e arredi.
- **Griglia e respirazione**:
  - Margini esterni **`24 px`**, separazione fra colonne **`24 px`**, padding interno delle card **`20–24 px`**, spaziatura tra righe **`12–16 px`**.
- **Dimensione minima bersagli interattivi**:
  - Pulsanti: altezza minima **`60–64 px` (`6 cm`)**.
  - Slider: area interattiva alta almeno **`44–52 px`**, maniglia `≥ 32 px`.
- **Sicurezza richieste asincrone**: disabilitare i controlli incompatibili quando `LLMManager.IsBusy` o durante trasferimenti/registrazione vocale, mostrando sempre uno stato chiaro (es. badge pulsante *"In ascolto…"* o contatore secondi in attesa).

---

## 6. Regole specifiche per HUD e Hint contestuali

Si applicano a `FossilAnalysisHint` e a qualsiasi futuro prompt contestuale nel museo:

1. **Struttura visiva**: pillola arrotondata (`UI_PillBadge.png`) in `#171210` al `92%` con bordo sottile sabbia/terracotta, divisa in:
   - **Badge tasto** a sinistra: cerchio/capsula con lettera o icona del comando (`A`, `Grip`, `B`) in colore accento (`AccentTerracotta` per azione nuova, `StatusOk` per reperto già analizzato).
   - **Testo sintetico** a destra: massimo **3–4 parole** (es. `Analizza reperto`, `Rivedi analisi`, `Tieni per parlare`).
2. **Stabilità e comfort**:
   - Applicare **smoothing esponenziale** su posizione e rotazione quando l'hint segue la mano, per eliminare il micro-tremolio del polso.
   - Mantenere una distanza minima di **`0,45 m`** dalla camera (mai incollato agli occhi).
   - Animare ingresso e uscita con `CanvasGroup` (**fade `0,15 s`** + micro-scala `0,94 → 1,0`) evitando apparizioni istantanee.
3. **Non interferenza**: layer `Ignore Raycast (2)`, nessun collider, `raycastTarget = false`.

---

## 7. Checklist prima di approvare una nuova UI o modifica

- [ ] Prefab salvato in `Assets/Prefabs/UI/`, scala radice `0.001`, layer `UI (5)` (o `2` per hint non interattivi).
- [ ] Palette coerente con la tabella della Sezione 1 e nome **`FOSSIL QUEST`** uniforme.
- [ ] Nessun pannello/pulsante piatto senza sprite 9-sliced; icone pulite al posto di simboli testuali provvisori.
- [ ] Altezze pulsanti `≥ 60 px`, testi leggibili senza `autoSizing`, nessuna etichetta a capo o troncata.
- [ ] `Navigation.Mode.None` su tutti i `Selectable` e `raycastTarget = false` sugli elementi decorativi.
- [ ] Un solo `EventSystem` con `XRUIInputModule` in scena; collegamenti con `Undo` e senza salvataggio automatico di `Museum.unity`.
- [ ] Stati di errore, attesa (`IsBusy`), microfono attivo e azioni distruttive gestiti in modo esplicito.
