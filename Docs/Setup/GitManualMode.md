# Git manuale

Il repository locale è in .git-manual. La cartella .git è assente per impedire
il rilevamento automatico e le precedenti operazioni LFS indesiderate.
Non cancellare .git-manual: contiene cronologia e oggetti LFS.

Il problema osservato il 3 ottobre riguardava oltre 200 GiB di temporanei LFS:
i confronti automatici dell'app avviavano ripetutamente il filtro LFS.
La modalità manuale evita quella catena automatica; non è stata identificata
o corretta la causa interna del mancato rilascio dei temporanei.

Gli agenti possono usare Git solo dopo un'esplicita richiesta dell'utente.
Per le operazioni autorizzate, dalla radice in PowerShell:

```powershell
& ./Tools/Maintenance/git-manual.ps1 status --short
```

Passare allo stesso wrapper i normali argomenti Git. Il wrapper usa .git-manual,
non ripristina .git e disabilita il filesystem monitor per quella invocazione.
Git LFS può intervenire durante un'operazione manuale che lo richiede.
Non usare git init, worktree automatici o ripristino automatico di .git.

## Altro PC

Trasferire .git-manual se si copia questo repository con la sua cronologia.
Se si crea esplicitamente un nuovo clone, questo nasce con .git: prima di
usarlo con integrazioni automatiche leggere Tools/Maintenance/set-git-manual-mode.ps1.
Lo script, eseguito manualmente con -Apply e repository inattivo, applica la
modalità manuale al clone. Non è una procedura di avvio automatico.

Assicurarsi che i file Blender/FBX siano binari LFS completi. Le cache Unity e
la .venv si ricreano. Le configurazioni Google AI Studio e Groq restano private e vanno trasferite
separatamente: vedi [SetupOtherPC.md](SetupOtherPC.md).

Durante il riordino del 23 ottobre sono state autorizzate esclusivamente
letture Git per cercare gli script storici. Non sono stati eseguiti commit,
staging, push o manutenzione del repository.
