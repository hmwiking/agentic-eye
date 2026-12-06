# Roadmap

## v1: klar (på `main` sedan 2026-12-06)

Testat på Windows 11 (dockur/windows via xfreerdp3).

- [x] Fas 0: skelett, protokoll (`PROTOCOL.md`) och bygge av net48 på Linux
- [x] Fas 1: bevakaren med banner, agentväljaren med namnbyte, `eye read/list/status`
- [x] Fas 2: Windows-appen i systemfältet, skärmdump av hela skärmen, meddelanden, förhandsvisning,
  notiser och status i ikonen
- [x] Fas 3: utsnitt, aktivt fönster, urklipp, markering och filer som dras till förhandsvisningen
- [x] Fas 4: `eye clip` (text, bild, filer) och `eye notify`, med kvitton
- [x] Fas 5 (delvis): README, `DEVELOPMENT.md`, skillen och städning av den delade mappen
- [x] Guide vid första start, och `agentic-eye-watch vms/init/edit/remove`

## Kvar i v1

- [ ] Testpass på **Windows 10** (checklistan i planen: skalning, flera skärmar, markering i TIA,
  Notepad, Excel och Utforskaren, en andra instans, saknad mapp)
- [ ] **systemd-enheten** (`host/systemd/agentic-eye@.service`) är oprovad: går herdr att nå från en
  användartjänst?
- [x] **Svar i VM:n**: agenten svarar också med `eye notify` när meddelandet kommer från VM:n, så att
  användaren ser svaret där. En ändring i skillen.

## v2

- [x] **Frågor med knappar**: `eye ask "Fråga" --choice Ja --choice Nej [--free] [--wait]`. VM:n visar
  frågan med knappar eller fritext, och svaret går tillbaka som `.answer` och som ett meddelande med
  `kind: "answer"` som väcker agenten. Protokollet har redan stöd för det.
- [ ] **Historik** över det som skickats och tagits emot, i appen.
- [ ] **Filer åt båda hållen**: `eye send FIL… [--to downloads]` utan att gå via urklippet.

## Idéer, inte bestämda

- Appen märker själv när en ny version finns i `agentic-eye-app` (bara nyttigt under utveckling).
- Byta namn på en VM i `agentic-eye-watch` (flyttar också det lokala tillståndet).
