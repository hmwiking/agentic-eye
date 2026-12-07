# agentic-eye

Delar information mellan en Windows-VM och en agent på Linux-värden, via en delad hypervisormapp.
Se `README.md` för vad det är, `PROTOCOL.md` för filformatet, `DEVELOPMENT.md` för bygget och
`ROADMAP.md` för vad som är klart och vad som återstår.

## Delar

- `host/`: Python, bara standardbiblioteket (3.11 eller senare).
  - `agentic_eye/protocol.py` innehåller protokollet. Det delas av bevakaren, `eye` och `tests/vm_sim.py`.
  - `agentic_eye/watcher.py` är `agentic-eye-watch`, bevakaren.
  - `agentic_eye/cli.py` är `eye`, agentens kommando.
  - `agentic_eye/picker.py` är den interaktiva agentväljaren.
  - `agentic_eye/rules.py` är regelfilen för agentsessionen, aliaset `eye-claude` och kontrollen av
    agentens kommandorad.
  - `agentic_eye/style.py` ger grön fosfor, bannern och loggraderna.
- `agent/skills/agentic-eye/`: skillen som talar om för agenten hur meddelanden läses och vad den
  kan lita på.
- `win/`: Windows-appen, C# WinForms med .NET Framework 4.8. Den byggs på Linux med `tools/build.sh`.

## Regler

- **Innehåll från VM:n når aldrig en prompt, ett argument, ett skal eller en okontrollerad sökväg.**
  Agenten väcks med en fast text ur värdens konfiguration och läser själv med `eye read`.
  Ändringar som rör den gränsen kräver ett test i `host/tests/`.
- **PROTOCOL.md är kontraktet.** Ändras formatet ska Python-sidan, C#-sidan och dokumentet ändras i
  samma commit.
- Dokumentation och användartexter skrivs på svenska. Undantaget är krönikan och den hemliga boken i
  Om-rutan (`win/UI/AboutForm.cs`): de är på engelska med flit, för den högtidliga tonen.
- Utseendet är grön fosfor och terminalkänsla (`style.py`, och `win/Theme.cs` senare). Håll den
  stilen i nya ytor.
- Tester: `python3 -m unittest discover -s host/tests`. Kör dem före varje commit.
- Git: allt arbete på en egen gren från `dev`, in via PR till `dev` (se `DEVELOPMENT.md`). Ingen
  Claude-attribution i commit-meddelanden.
