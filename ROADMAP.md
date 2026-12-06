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
- [ ] **Historik** över det som skickats och tagits emot, i appen. Allt innehåll sparas, inte bara
  metadata: texter, urklipp, markeringar, skärmdumpar och filer.
  - **Lagring (steg 1):** appen loggar allt den skickar och tar emot lokalt i VM:n, som
    `history/<id>/meta.json` plus filerna under AppData. Den delade mappen räcker inte: det användaren
    skickat flyttas till värden, och `to-user/` städas efter `receipt_days`. Automatisk gräns, t.ex.
    30 dagar eller 500 MB, inställbar i inställningsfönstret. Kan testas utan nytt gränssnitt.
  - **Fönster (steg 2):** öppnas från tray-menyn. Lista till vänster och detaljvy till höger.
    - Listan: tid, riktning (→ skickat, ← från agenten), typ med färg (notis, urklipp, fråga, svar,
      skärmdump, markering), rubrik eller kommentar och status (levererat, läst, utfört, misslyckat).
      Egenritad `ListBox` så att den följer temat (`ListView` och `DataGridView` blir inte mörka i
      net48). Läser bara metadata.
    - Detaljvyn: bilden med zoom, hela texten, bifogade filer och status, som `PreviewForm` men
      skrivskyddad. Bilder läses in först när posten markeras. Knappar: kopiera igen, öppna fil,
      visa i Utforskaren.
    - Sök i texter och kommentarer, och filter på typ och riktning.
    - Testa hög DPI i VM:n.
  - **Rensa:**
    - En post: "ta bort" i detaljvyn eller Delete i listan.
    - En del: äldre än 1 eller 7 dagar, bara skärmdumpar, eller det som sök och filter visar nu (t.ex.
      en hemlighet som råkat kopieras).
    - Allt: också från tray-menyn, utan att öppna fönstret.
    - Att rensa en del eller allt bekräftas med vad som försvinner ("Ta bort 37 poster (112 MB)?").
      Det tas bort på riktigt, inte till papperskorgen, och går inte att ångra.
    - Rensningen gäller bara VM:n: levererade meddelanden ligger kvar hos värden i `read/`. Det ska
      stå i bekräftelsen.
  - README: historiken sparar urklipp och markerad text i klartext i AppData.
- [ ] **Filer åt båda hållen**: `eye send FIL… [--to downloads]` utan att gå via urklippet.
- [x] **Regler för agentsessionen** (#18): ask-regler för det som är svårt att ångra eller lämnar
  datorn, så att en injektion i en skärmdump eller ett urklipp inte kan pusha, publicera eller läsa
  nycklar utan att användaren godkänner det. Gäller bara agentsessionen. Se README, "Regler för agenten".
  - Regelfilen `~/.config/agentic-eye/agent-settings.json` och aliaset `eye-claude`.
  - Bevakaren kontrollerar agentens kommandorad, och agentväljaren märker agenter utan regler.
  - `rules = strict | warn | off` per VM, `strict` som standard.
  - Bevakaren binder sig till agentens namn: en ny session i samma pane räknas som en annan agent, och
    bevakaren avslutas (kod 3) när namnet varit borta i 10 s. Med `--agent` väntar den i stället.
  - Testat på riktigt: frågan före `gh auth status` (också i auto-läge), `strict` och att bevakaren
    stoppar vid omstart med vanliga `claude --resume`.
- [x] **Installationsskript** (#19–#21): `tools/install.sh` länkar kommandona och skillen i varje
  Claude-konto (också `~/.claude-*/` och rigg:s konton), skapar regelfilen, lägger aliaset i
  `~/.bashrc` och kör `init` om ingen VM finns. `--uninstall` tar bort det igen.

## Idéer, inte bestämda

- Appen märker själv när en ny version finns i `agentic-eye-app` (bara nyttigt under utveckling).
- Byta namn på en VM i `agentic-eye-watch` (flyttar också det lokala tillståndet).
