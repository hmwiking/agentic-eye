# Protokollet i den delade mappen (v1)

Det här är det enda kontraktet mellan Windows-appen och värden. Båda sidor implementerar det:
`host/agentic_eye/protocol.py` (Python) och `win/Protocol/` (C#). Ändras något här ska båda ändras,
och `"v"` räknas upp vid en ändring som inte är bakåtkompatibel.

## Rot och mappar

Värden ser roten som `/mnt/hgfs/Claude/agentic-eye/`, och VM:n ser den som `Z:\agentic-eye\`.
**Ingen av sidorna skapar roten.** Saknas den är den delade mappen inte monterad.

```
agentic-eye/
  to-agent/            VM → agent
    <id>/              bilagor
    <id>.msg           manifest, skrivs SIST (= commit)
    <id>.queued|.sent|.read|.failed   kvitton (filen döps om; vid fel läggs en reason=-rad till)
  to-user/             agent → VM
    <id>.d/            payload (bilder, filer)
    <id>.cmd           kommando, skrivs SIST
    <id>.done|.failed|.answer         VM:ns kvitton (.answer i v2)
  status-<ms>.json     värdens hjärtslag: en NY fil varje gång, de äldre tas bort
  vm.json              VM-appens hjärtslag
```

## Gemensamma regler

- **ID:** `^\d{8}T\d{6}Z-[a-z0-9]{6}$`, till exempel `20261206T101230Z-ab12cd`: UTC-tid och sex
  slumpade tecken. Varje läsare kontrollerar ID:t innan det används i en sökväg.
- **Filnamn:** `^[A-Za-z0-9][A-Za-z0-9._ ()-]{0,99}$`. Namnet får inte innehålla `..` och inte sluta
  med punkt eller mellanslag. Windows reserverade namn (`CON`, `NUL`, `COM1` …) är förbjudna.
- **Skrivning:** allt skrivs till ett tillfälligt namn som slutar på `.tmp` och döps sedan om. Ingen
  sida skriver över en befintlig fil.
- **Värden skriver aldrig om en fil som VM:n läser under samma namn.** Mappen kan nå Windows via en
  nätverksdelning (Samba i en Docker-VM). Windows cachar då filinnehåll, och Samba märker inte
  ändringar som görs direkt på disken. En fil med ett nytt namn läses däremot alltid färskt. Det är
  samma princip som i tia-connectors kö. VM:n kan däremot skriva om sina egna filer (`vm.json`),
  eftersom värden läser sitt eget filsystem.
- **Läsning:** hgfs kan ge en ny fil med gammal längd. Storlek och sha256 står därför i manifestet.
  En läsare som inte får det att stämma försöker igen i upp till 30 s innan meddelandet avvisas.
- **Länkar och annat än vanliga filer avvisas** (`O_NOFOLLOW`, `lstat`).
- **Tider** skrivs som `YYYY-MM-DDTHH:MM:SSZ` (UTC), men **ingen sida jämför sin klocka med den
  andra sidans**. En VM med fel tidszon kan ligga timmar fel. Tider i filerna är bara information.
  Ålder och tidsgränser mäts med den egna klockan, från när filen först sågs eller när innehållet
  senast ändrades.

## VM → agent: `to-agent/<id>.msg`

Manifestet får vara högst 256 KB.

```json
{"v": 1, "id": "20261206T101230Z-ab12cd", "created": "2026-12-06T10:12:30Z",
 "kind": "screenshot",
 "comment": "texten användaren skrev i förhandsvisningen",
 "source": {"capture": "region", "window_title": "TIA Portal", "process": "Siemens.Automation.Portal.exe",
            "rect": [0, 0, 1920, 1080]},
 "attachments": [{"name": "screenshot.png", "type": "image/png", "bytes": 412311, "sha256": "…"}],
 "in_reply_to": null}
```

- `kind` är något av `screenshot`, `clipboard`, `selection`, `note`, `files` och `answer`.
- Text från urklipp och markering blir bilagan `clipboard.txt` (`text/plain`, UTF-8) och hamnar
  **aldrig** i `comment`. Kommentaren är användarens egna ord, och allt annat är data.
- Kod kopierad i TIA Portal (LAD, FBD, GRAPH …) blir bilagan `tia-clipboard.xml` (`application/xml`):
  roten `<TiaClipboard copies="…">` med en `<Copy format="…" editor="…">` per kopia (flera när
  förhandsvisningen samlade) och i den ett `<Fragment root="…">` per SimaticML-fragment.
  En EMF i urklippet (till exempel från TIA:s HMI-editor) blir `clipboard.png`.
- Kod kopierad i SIMOTION SCOUT (MCC, LAD/FBD, deklarationstabellen) blir bilagan
  `simotion-clipboard.txt` (`text/plain`, UTF-8): ett avsnitt per kopia, med rubriken
  `(* ===== i/N · … ===== *)`. MCC är genererad ST, LAD/FBD S7-LUX-XML per nätverk och
  deklarationstabellen `VAR`-block. Som all `text/plain` visas den i `eye read` om den är liten och
  annars som en sökväg.
- `source` och `in_reply_to` kan utelämnas.
- Skript och körbara filer (efter ändelsen: `RISKY_SUFFIXES` i `protocol.py`, samma lista som
  `SafePaths.RiskySuffixes` i appen) får skickas. Appen varnar när de bifogas, och `eye read` märker
  dem. Värden sparar alla bilagor utan exekveringsbit.

### Värdens flöde

1. Manifestet valideras: storlek, JSON, `v`, ID, `kind`, filnamn, storlek och sha256.
   `created` kontrolleras bara till formatet (se Tider ovan).
2. Meddelandet kopieras till `~/.local/state/agentic-eye/<vm>/inbox/<id>/`. Därefter tas bilagorna
   bort från den delade mappen och kvittot blir `.queued`. Agenten läser bara den lokala kopian.
3. När agenten är `idle` eller `done` väcks den med **en** fast prompt ur värdens konfiguration, även
   om flera meddelanden väntar. Kvittot blir `.sent`. Varje meddelande väcker agenten högst en gång.
4. `eye read` visar meddelandet och flyttar det till `read/`, och kvittot blir `.read`.
5. Har agenten inte väckts inom `max_wait` (600 s, räknat från när värden först såg meddelandet) blir
   kvittot `.failed` med `reason=`.

**Gränser (standardvärden, går att ändra i konfigurationen):**
- 25 MB per bilaga, 60 MB per meddelande och högst 20 bilagor.
- 2 MB text.
- 30 olästa meddelanden.
- 6 meddelanden per minut.
- 1 GB lokalt.

Ett meddelande som går över en gräns blir `.failed`.

## Agent → VM: `to-user/<id>.cmd`

Kommandot får vara högst 1 MB.

```json
{"v": 1, "id": "…", "created": "…", "expires": "…",
 "action": "clip",
 "clip": {"text": "…"},
 "ttl_s": 600,
 "payload": [{"name": "x.png", "bytes": 1234, "sha256": "…"}]}
```

| action   | Kropp                                                                   | Version |
|----------|-------------------------------------------------------------------------|---------|
| `clip`   | `{"text": "…"}`, `{"image": "x.png"}` eller `{"files": ["a.txt"]}`      | v1      |
| `notify` | `{"title": "…", "body": "…", "level": "info\|warn\|error"}`             | v1      |
| `ask`    | `{"question": "…", "choices": ["Ja", "Nej"], "free_text": true, "timeout_s": 600}` | v2 |
| `file`   | `{"names": ["rapport.xlsx"], "dest": "downloads"}`                      | v2      |

- VM:n kör bara dessa åtgärder och startar aldrig något den har tagit emot.
- `ttl_s` säger hur länge kommandot gäller, räknat från när VM:n **först såg** det med sin egen klocka.
  Ett kommando som har legat längre än så körs inte och blir `.failed`. VM:n ser inte ett kommando som
  kom medan appen var stängd förrän den startar, så det fältet räcker ensamt inte. Därför gäller också:
  kommandon som redan fanns när appen startade körs inte, eftersom ett gammalt urklipp aldrig ska
  skrivas in efter en omstart. `expires` är värdens klocka och bara information.
- `clip`: text läggs i urklippet som Unicode, en bild som både PNG och DIB, och filer sparas i
  `%USERPROFILE%\Downloads\agentic-eye\` (ett taget namn blir `namn (2).ext`, och Mark-of-the-Web
  sätts) och läggs i urklippet som en fillista. Urklippet märks `CanUploadToCloudClipboard=0`, och
  varje urklipp från agenten visas med en notis.
- Kvittot är `.done` (tom fil) eller `.failed` med raden `reason=…`. `eye --wait` väntar på det.
- Städning (värden): `<id>.d/` tas bort en timme efter kvittot, resten av `to-user/` efter `receipt_days`.
- `ask` visas som ett fönster med en knapp per val (högst 6, högst 40 tecken), en fritextruta om
  `free_text` är sant och en nedräkning från `timeout_s` (10 s–1 dygn). Fönstret tar inte fokus.
  Svaret skrivs på två sätt:
  - som ett meddelande till `to-agent/` med `kind: "answer"`, `in_reply_to: "<kommandots id>"` och
    `comment` = valet, eller fritexten, eller valet och fritexten på var sin rad. Det väcker agenten.
  - som `<id>.answer`: `{"v": 1, "choice": "Ja"|null, "text": "…", "message": "<meddelandets id>"|null}`.
    `eye ask --wait` läser den och markerar meddelandet läst, så att agenten inte väcks en gång till.

  Stängs fönstret utan svar, eller går tiden ut, blir det `.failed` med orsaken.
  `eye read` visar frågan bredvid svaret. Frågan läses ur `to-user/<id>.cmd`, så den är agentens egen
  text och inte VM:ns.

## Hjärtslag

`status-<ms>.json` (värden). `<ms>` är 13 siffror, så att den nyaste filen också sorteras sist:
```json
{"v": 1, "updated": "…", "vm": "tia20",
 "watcher": {"running": true, "version": "0.1.0", "pid": 1234},
 "agent": {"name": "eye-tia20", "status": "idle", "pane": "wT:p1"},
 "unread": 0, "pending": 0}
```

`vm.json` (VM-appen): `{"v": 1, "updated": "…", "app_version": "…"}`

En sida räknas som att den inte kör när dess hjärtslag inte har **ändrats** på 20–30 s, mätt med
läsarens egen klocka. VM:n tittar på om namnet på den nyaste `status-*.json` byter, och värden tittar på filens ändringstid
på det egna filsystemet.
