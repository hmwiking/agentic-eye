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
- [x] **TIA-kod från urklippet**: `Ctrl+Shift+Alt+K` (och markering) känner igen TIA:s format
  `Siemens.Simatic.PlcLanguages.*` och skickar SimaticML-fragmenten som `tia-clipboard.xml`. Paketet
  (BinaryFormatter) deserialiseras aldrig: längdprefixade XML-strängar plockas ut ur byten. Provat på
  dumpar av LAD och GRAPH. Nätverk i GRAPH-blockens för- och efterinstruktioner (`…PlcLanguages.Network`) är
  krypterade och ger en varning. Flera nätverk samlas medan förhandsvisningen är öppen (en kopia per nätverk).
  **Openness hålls utanför verktyget med flit:** beroendet av TIA-versionen (Siemens.Engineering.dll
  per version, behörighetsgrupp, godkännande) hör inte hemma här. EMF i urklippet ritas om till PNG (HMI-sidor, Visio).
  Provat i appen i VM:n med LAD-element och flera kopior. Inte provat: FBD, HMI-EMF i appen.
- [x] **SIMOTION SCOUT från urklippet**: MCC (`MCC_ObjectModel`: den genererade ST-koden per block
  och villkoren), LAD/FBD (`KOP-FUP editor CF`: hela nätverk med titel och kommentar,
  `CF_LUX_XML`: element) och deklarationstabellen (`DeclTabParameter` och `CF_SYMBOL`) blir
  `simotion-clipboard.txt`. Samlas i förhandsvisningen som TIA-kod. Provat mot dumpar under .NET 8
  (ett helt MCC-program, 764 block, på 0,4 s) och i appen i VM:n (LAD-nätverk, MCC och två
  deklarationstabeller samlade i ett meddelande). Deklarationstabellens sju fält är namn,
  variabeltyp, datatyp, referens, arraylängd, startvärde och kommentar (provat med en handskriven
  tabell inklistrad i SCOUT). Inte provat: FBD, ST-källor.
- [x] **Ctrl+V i förhandsvisningen** bifogar bild, filer eller TIA-kod ur urklippet. Text klistras i
  kommentaren som vanligt, `Ctrl+Shift+V` bifogar den som `clipboard.txt`.
- [x] **Skript och körbara filer**: appen varnar när de bifogas, `eye read` märker dem, skillen
  förbjuder att köra dem och att ändra i inkorgen, och regelfilen har ask-regler för inkorgen
  (`Bash(*.local/state/agentic-eye/*)`, `Edit(~/.local/state/agentic-eye/**)`). Befintliga
  regelfiler får nya regler tillagda. Provat med `claude -p --settings`: `ls`, `cat` och `cp` mot
  inkorgen kräver godkännande med `~/`, `/home/…/` och `$HOME/`, och samma kommando mot en annan mapp
  går igenom.
- [x] **`agentic-eye-watch purge`**: tar bort lästa och utgångna meddelanden på värden, aldrig olästa.
- [ ] **Filer åt båda hållen**: `eye send FIL… [--to downloads]` utan att gå via urklippet.
- [ ] **Kod tillbaka till SCOUT**: agenten lägger SCOUT:s egna format i urklippet, så att det går
  att klistra in direkt i editorn (till exempel `eye clip --simotion-decl FIL`). Provat 2026-12-08 i
  VM:n med ett PowerShell-skript som lägger formaten rått i urklippet från en annan process
  (`RegisterClipboardFormat` och `SetClipboardData`):
  - deklarationstabellen (`DeclTabParameter`): fungerar, både uppspelad och handskriven (startvärde,
    arraylängd, kommentar, å, ä och ö). `CF_SYMBOL` behövs inte. Texten är ANSI (cp1252).
  - LAD/FBD-element (`CF_LUX_XML`): fungerar, ensamt, utan `CF_LUX_CONDITION3`. Elementen hamnar
    vid markören i ett nätverk. Operander som inte är deklarerade blir röda.
  - hela LAD/FBD-nätverk (`KOP-FUP editor CF (c) Thethe`): fungerar, flera nätverk på en gång.
  - MCC (`MCC_ObjectModel`): nej. 100 block gav "Unable to execute action", ett enda block fick
    SCOUT att krascha. Prova inte igen utan att spara projektet först.
  - TIA: nej, BinaryFormatter och krypterade nätverk

  ST går redan i dag: `eye clip` med text, inklistrad i en ST-källa eller ett Lens-block.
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
