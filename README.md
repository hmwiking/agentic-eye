# agentic-eye

Visa din agent vad du ser. Du arbetar i en Windows-VM och agenten (Claude Code i herdr) kör på
Linux-värden. agentic-eye låter dig skicka skärmdumpar, urklipp, markerad text och korta meddelanden
till agenten med ett snabbkommando. Agenten kan i sin tur lägga text i ditt urklipp och visa notiser.

```
 Windows-VM                     delad mapp                      Linux-värd
 ┌────────────────┐   to-agent/  ┌──────────┐   kopierar   ┌──────────────────┐  fast prompt  ┌───────┐
 │ agentic-eye.exe│ ───────────▶ │ Z:\ ↔    │ ───────────▶ │ agentic-eye-watch│ ────────────▶ │ agent │
 │ (systemfältet) │ ◀─────────── │ /mnt/hgfs│ ◀─────────── │       eye        │ ◀──────────── │       │
 └────────────────┘   to-user/   └──────────┘              └──────────────────┘   eye clip    └───────┘
```

Status: fas 2.
- Fungerar: skärmdump av hela skärmen och fritextmeddelanden, med förhandsvisning, notiser och status i
  ikonen.
- Kommer i fas 3: utsnitt, fönster, urklipp och markering.

## Kom igång i VM:n

1. `tools/deploy.sh` bygger exe-filen och lägger den i `~/Windows/agentic-eye-app/`.
2. Starta `agentic-eye.exe` därifrån i VM:n.
3. Ange roten i Inställningar, till exempel `Z:\agentic-eye`, och tryck på **Installera + autostart**.
   Appen kopieras till `%LOCALAPPDATA%\Programs\agentic-eye` och startar därifrån.
4. Snabbkommandon:
   - `Ctrl+Shift+Alt+F` skickar en skärmdump.
   - `Ctrl+Shift+Alt+N` (eller vänsterklick på ikonen) skickar ett meddelande. Inte M: FreeRDP
     använder Ctrl+Alt+M för att minimera sitt fönster och släpper aldrig igenom den till Windows.
5. Ikonens färg visar status:
   - grå: ingen kontakt med värden
   - mörkgrön: ingen agent vald
   - ljusgrön: agenten är ledig
   - blekgrön: agenten arbetar
   - bärnsten: agenten väntar på dig

Diagnos för felsökning: `agentic-eye.exe --diagnose`, eller Inställningar → Diagnos. Rapporten hamnar
i den delade mappen.

## Kom igång på värden

1. Lägg kommandona i `PATH`:
   ```
   ln -s ~/Code/agentic-eye/host/bin/eye ~/.local/bin/eye
   ln -s ~/Code/agentic-eye/host/bin/agentic-eye-watch ~/.local/bin/agentic-eye-watch
   ```
2. Installera skillen åt agenten:
   ```
   ln -s ~/Code/agentic-eye/agent/skills/agentic-eye ~/.claude/skills/agentic-eye
   ```
3. Skapa en konfiguration per VM, till exempel `~/.config/agentic-eye/tia20.toml`, utifrån
   `host/config.example.toml`. Den behöver minst `share = "/mnt/hgfs/Claude/agentic-eye"`.
4. Skapa roten i den delade mappen en gång, med `to-agent/` och `to-user/` i den.
5. Starta bevakaren i en egen herdr-pane:
   ```
   agentic-eye-watch --vm tia20
   ```
   Du får välja agent i en lista (↑↓ eller en siffra, `r` byter namn, Enter väljer). Nya agenter i
   herdr heter alltid samma sak, så valet sparas inte. Bevakaren håller sig till den valda panen så
   länge den körs. Stängs panen får du välja en ny.

Andra sätt att välja agent:
- `agentic-eye-watch --vm tia20 --agent eye-tia20` väljer på namn, som måste vara unikt.
- `--pane wT:p1` väljer på pane-id.
- `agentic-eye-watch agents` listar agenterna, och `agentic-eye-watch rename 1 eye-tia20` byter namn
  på en.

## Prova utan VM

```
python3 host/tests/vm_sim.py --share /mnt/hgfs/Claude/agentic-eye --comment "vad är det här?" --text "ERROR 42"
```

Bevakaren tar emot meddelandet och väcker agenten, och agenten läser det med `eye read`.

## Säkerhet

- Innehåll från VM:n hamnar aldrig i agentens prompt. Agenten väcks med en fast text och läser
  innehållet själv, märkt som data.
- Din kommentar räknas som en begäran. Urklipp, markerad text och text i skärmdumpar är bara data.
- Konfigurationen, och därmed prompttexten, får inte ligga på den delade mappen.
- Kör inte agenten med `--dangerously-skip-permissions` när agentic-eye används.
