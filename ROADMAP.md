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
- [x] **Historik** (#23, #24) över det som skickats och tagits emot, i appen. Allt innehåll sparas,
  inte bara metadata. Se README, "Kom igång i VM:n".
  - Lagring: `%APPDATA%\agentic-eye\history\<id>\meta.json` plus filerna, status följer kvittona
    (också svaren på frågor). Gränser i Inställningar: 30 dagar och 500 MB (minst 60 MB, 0 = ingen
    gräns), kontrolleras efter varje ny post. Taket tar aldrig den nyaste posten.
  - Fönster från tray-menyn: egenritad lista och detaljvy, sök och filter, kopiera igen, visa i
    Utforskaren (öppnar aldrig filen), ta bort, och rensa en del eller allt efter bekräftelse.
  - Fönstren och exe-filen har ögat som ikon (`tools/make-icon.py`).
  - Testat i VM:n (Windows 10): lagringen åt båda hållen, listan, detaljvyn och att fönstret uppdateras
    direkt. Inte testat: hög DPI, rullisterna och rensningen.
- [x] **Om-rutan** i tray-menyn: krönikan om Ögat skrivs ut tecken för tecken, och ett pixelöga
  (`win/UI/PixelEye.cs`) följer musen, blinkar, blir irriterat av klick och läker. Ett påskägg finns
  också. Inte testat: hög DPI.
- [x] **Huvudfönstret**: ögat följer musen och har statusens färg (sömnigt utan kontakt eller agent),
  med knappar för meddelande, skärmdump, inställningar, historik och om. Krysset döljer, Avsluta i
  tray-menyn stänger. Visas vid manuell start men inte vid autostart (`--tray`), och äldre
  installationer får flaggan vid start. Inte testat i VM:n ännu.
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
  - [ ] **Testa "always allow" mot ask-reglerna.** "Yes, and don't ask again" sparar en allow-regel
    i repots `.claude/settings.local.json`, och den ligger kvar mellan sessioner. Enligt dokumentationen
    prövas deny före ask före allow, så ask-regeln ska ändå vinna. Inte provat. Testa: välj "don't ask
    again" för `gh auth status` i en `eye-claude`-session, titta i `settings.local.json` och kör samma
    kommando igen, i samma session och i en ny. Frågar den inte igen: låt bevakaren varna för
    allow-regler som krockar med ask-listan.
- [x] **Installationsskript** (#19–#21): `tools/install.sh` länkar kommandona och skillen i varje
  Claude-konto (också `~/.claude-*/` och rigg:s konton), skapar regelfilen, lägger aliaset i
  `~/.bashrc` och kör `init` om ingen VM finns. `--uninstall` tar bort det igen.

## Idéer, inte bestämda

- Appen märker själv när en ny version finns i `agentic-eye-app` (bara nyttigt under utveckling).
- Byta namn på en VM i `agentic-eye-watch` (flyttar också det lokala tillståndet).
