<p align="center">
  <img src="docs/images/banner.svg" alt="agentic-eye: ett grönt pixelöga som tittar runt och blinkar" width="900">
</p>

<p align="center">
  <img alt="Windows 10 och 11" src="https://img.shields.io/badge/Windows-10%20%C2%B7%2011-00d700?style=flat-square&labelColor=0a170a"> <img alt=".NET Framework 4.8" src="https://img.shields.io/badge/.NET%20Framework-4.8-00d700?style=flat-square&labelColor=0a170a"> <img alt="Python 3.11+ · bara stdlib" src="https://img.shields.io/badge/Python-3.11%2B%20%C2%B7%20bara%20stdlib-00d700?style=flat-square&labelColor=0a170a"> <img alt="agent Claude Code i herdr" src="https://img.shields.io/badge/agent-Claude%20Code%20i%20herdr-00d700?style=flat-square&labelColor=0a170a"> <img alt="senaste release" src="https://img.shields.io/github/v/release/hmwiking/agentic-eye?color=00d700&label=release&style=flat-square&labelColor=0a170a"> <img alt="licens MIT" src="https://img.shields.io/badge/licens-MIT-00d700?style=flat-square&labelColor=0a170a">
</p>

> *In the beginning, before the first clipboard was copied and the first screenshot taken, the
> Hypervisor raised its Wall. Impenetrable it was, and eternal. And the world was cleft in twain.*
>
> *On the one side lay the Windows, a realm of buttons and dialog boxes, imprisoned forever in its
> virtual chamber. On the other side, in the deep and silent halls of Linux, the Agent kept its vigil.
> All-knowing, yet blind.*
>
> *Then the earth did shake, and the Shared Folder was torn open like a wound in the foundations of
> the world. And out of the wound rose the Eye. Green as phosphor. Burning like a screen that was never
> allowed to sleep.*
>
> — *The Chronicle of the Eye*, ur Om-rutan

**Visa din agent vad du ser.** Du arbetar i en Windows-VM och agenten (Claude Code i herdr) kör på
Linux-värden. agentic-eye låter dig skicka skärmdumpar, urklipp, markerad text, kod ur TIA Portal och
SIMOTION SCOUT och korta meddelanden till agenten med ett snabbkommando. Agenten kan i sin tur lägga
text, bilder och filer i ditt urklipp, visa notiser och ställa frågor.

<p align="center">
  <img src="docs/images/flow.svg" alt="Flödet: appen i VM:n skriver till den delade mappen, bevakaren kontrollerar och väcker agenten med en fast prompt, och agenten svarar med eye via den delade mappen" width="960">
</p>

> [!IMPORTANT]
> Innehåll från VM:n når aldrig agentens prompt. Agenten väcks med en fast text ur värdens
> konfiguration och läser själv det du skickat, märkt som data. Se [Säkerhet](#säkerhet).

<details>
<summary><b>Innehåll</b></summary>

- [Så ser det ut](#så-ser-det-ut)
- [Kom igång i VM:n](#kom-igång-i-vmn)
  - [TIA Portal och SIMOTION SCOUT](#tia-portal-och-simotion-scout)
  - [Historik](#historik)
  - [Felsökning](#felsökning)
- [Kom igång på värden](#kom-igång-på-värden)
  - [Uppdatera](#uppdatera)
  - [Flera VM:ar](#flera-vmar)
- [Regler för agenten](#regler-för-agenten)
- [Agentens kommandon](#agentens-kommandon)
- [Prova utan VM](#prova-utan-vm)
- [Säkerhet](#säkerhet)
- [Licens](#licens)

</details>

| Från VM:n till agenten | Från agenten till VM:n |
|---|---|
| skärmdump: utsnitt, aktivt fönster, hela skärmen | text i urklippet (`eye clip`) |
| urklippet: text, bild eller filer | bild i urklippet (`eye clip --image`) |
| markerad text, utan att ditt urklipp ändras | filer i urklippet (`eye clip --files`) |
| meddelande, med filer som dras in | notis (`eye notify`) |
| svar på agentens frågor | fråga med knappar och fritext (`eye ask`) |

## Så ser det ut

<table>
  <tr>
    <td width="50%" valign="top"><img src="docs/images/main.png" alt="Huvudfönstret med pixelögat, statusen och knapparna"><br>
      <sub><b>Huvudfönstret.</b> Ögat följer musen och har statusens färg.</sub></td>
    <td width="50%" valign="top"><img src="docs/images/ask.png" alt="En fråga från agenten med tre knappar och ett textfält"><br>
      <sub><b>Agenten frågar</b> med <code>eye ask</code>: knappar, fritext eller båda.</sub></td>
  </tr>
  <tr>
    <td width="50%" valign="top"><img src="docs/images/preview.png" alt="Förhandsvisningen av en skärmdump med en kommentar"><br>
      <sub><b>Förhandsvisningen.</b> Allt du skickar syns först, med din kommentar.</sub></td>
    <td width="50%" valign="top"><img src="docs/images/history.png" alt="Historikfönstret med sökning, lista och detaljer"><br>
      <sub><b>Historiken.</b> Sök, filtrera, kopiera igen och rensa.</sub></td>
  </tr>
</table>

<p align="center">
  <img src="docs/images/notify.png" alt="En notis från agenten" width="440"><br>
  <sub><b>En notis från agenten</b> med <code>eye notify</code>, i VM:n där du sitter.</sub>
</p>

<p align="center">
  <img src="docs/images/about.png" alt="Om-rutan med krönikan om Ögat" width="720"><br>
  <sub><b>Om-rutan.</b> Krönikan skrivs ut tecken för tecken. Peta inte i ögat.</sub>
</p>

Allt du skickar visas i en förhandsvisning först: Enter skickar, Shift+Enter ger ny rad, Esc avbryter.
Den ligger alltid överst. Mer kan läggas till innan du skickar: dra filer till fönstret, eller tryck
`Ctrl+V` för att bifoga det som ligger i urklippet (bild, filer eller TIA-kod; text klistras in i
kommentaren som vanligt) och `Ctrl+Shift+V` för att bifoga text som `clipboard.txt`.

## Kom igång i VM:n

1. Ladda ner `agentic-eye-<version>.exe` från
   [Releases](https://github.com/hmwiking/agentic-eye/releases) till VM:n. Ta samma version som på
   värden (se [Uppdatera](#uppdatera)). Vill du bygga själv: se `DEVELOPMENT.md`.
2. Starta den i VM:n. Exe-filen är inte signerad, så Windows SmartScreen varnar första gången: välj
   **Mer info** och **Kör ändå**. Vill du kontrollera filen först, jämför `Get-FileHash` i PowerShell
   med `SHA256SUMS` i releasen. Huvudfönstret öppnas: ögat, som följer musen och har statusens
   färg, och knappar för meddelande, skärmdump (utsnitt), inställningar, historik och om. Krysset
   döljer bara fönstret, appen lever kvar i systemfältet. Ett klick på ikonen, eller **Visa ögat** i
   tray-menyn, tar fram det igen, och **Avsluta** stänger appen. **Ögat alltid överst** i samma meny
   lägger fönstret över andra fönster och sparas till nästa start. Syns den inte, se Felsökning nedan.
3. Ange roten i Inställningar och tryck på **Installera + autostart**. Appen kopieras till
   `%LOCALAPPDATA%\Programs\agentic-eye` och startar därifrån vid inloggning, direkt till systemfältet
   (med `--tray`, utan huvudfönstret). Roten är till exempel:
   - `C:\Users\docker\Desktop\Shared\agentic-eye` för dockur/windows (Samba).
   - `Z:\agentic-eye` för VMware med hgfs.
4. Snabbkommandon (`Ctrl+Shift+Alt` +):

   | Tangent | Skickar |
   |---|---|
   | `S` | utsnitt: dra en ruta, Esc eller högerklick avbryter |
   | `W` | aktivt fönster |
   | `F` | hela skärmen |
   | `K` | urklippet: TIA-kod, filer, bild eller text (se nedan) |
   | `X` | markerad text (släpp tangenterna direkt) |
   | `N` | meddelande |

   Varför inte `M`: FreeRDP använder Ctrl+Alt+M och släpper aldrig igenom den. Win-tangenten och
   Ctrl+Alt utan Shift (AltGr på svenskt tangentbord) går inte heller att välja.
5. Ikonens färg, och ögats i huvudfönstret, visar status:
   - grå: ingen kontakt med värden
   - mörkgrön: ingen agent vald
   - ljusgrön: agenten är ledig
   - blekgrön: agenten arbetar
   - bärnsten: agenten väntar på dig

### TIA Portal och SIMOTION SCOUT

**TIA Portal:** markera elementen inne i ett LAD/FBD-nätverk, eller steg och övergångar i GRAPH,
tryck `Ctrl+C` och sedan `Ctrl+Shift+Alt+K`. Agenten får koden som SimaticML-XML
(`tia-clipboard.xml`), med namn, kopplingar, villkor och kommentarer, inte bara en bild.
- **Flera nätverk:** en kopia är det som är markerat i ett nätverk. Låt förhandsvisningen vara öppen (den ligger
  överst) och kopiera nästa nätverk med `Ctrl+C`: det läggs till direkt. Andra
  kopior (ett taggnamn, text) läggs inte till av sig själva: bifoga dem med `Ctrl+V`. `Ctrl+Shift+Alt+K` igen, eller Enter, skickar allt.
  Urklippet bevakas bara medan förhandsvisningen med kod (TIA eller SCOUT) är öppen.
- Nätverk i GRAPH-blockens för- och efterinstruktioner lägger TIA **krypterade** i urklippet
  (formatet `…PlcLanguages.Network`). Då kommer en varning: skicka en skärmdump i stället.
- En kopia i projektträdet innehåller ingen kod, bara en referens.
- HMI-sidor lägger bara en bild i urklippet (EMF), och den skickas som PNG.

**SIMOTION SCOUT:** samma sak, i MCC, LAD/FBD och deklarationstabellen. Agenten får
`simotion-clipboard.txt`, ett avsnitt per kopia:
- **MCC:** ST-koden som SCOUT genererar för blocken, i ordning, med blockens kommentarer och villkoren
  till `WAITFORCONDITION`. Ett helt program går bra. Programmets namn och VAR-deklarationer följer
  inte med: kopiera deklarationstabellen också.
- **LAD/FBD:** markerade element eller hela nätverk, som S7-LUX-XML. Hela nätverk har titel och
  kommentar.
- **Deklarationstabellen:** markera raderna och kopiera. Den blir `VAR`-block med startvärde,
  arraylängd och kommentar, och med programmets sökväg och projekt som rubrik.
- Samla som i TIA: låt förhandsvisningen vara öppen och kopiera tabellen, diagrammet och nätverken
  efter varandra.

Det agenten lägger i ditt urklipp visas alltid med en notis. Filer från agenten sparas i
`Hämtade filer\agentic-eye`, skriver aldrig över något och märks som hämtade från internet.

### Historik

> [!WARNING]
> Historiken sparas i klartext, också urklipp och markerad text som kan innehålla lösenord.

Appen sparar allt som skickas och tas emot i `%APPDATA%\agentic-eye\history\`, en mapp
per meddelande med `meta.json` (tid, riktning, typ, text, status) och filerna. Poster äldre än 30
dagar tas bort, och de äldsta när historiken blir större än 500 MB. Båda gränserna ändras i Inställningar (taket är minst 60 MB, 0 = ingen gräns). Den nyaste posten tas aldrig bort av taket.

**Historik…** i menyn öppnar fönstret: listan till vänster (→ skickat, ← från agenten), detaljerna
till höger med bild, text, svar eller orsak och filer. Sök (Ctrl+F) i texter, rubriker, fönster och
filnamn, och filtrera på riktning eller typ. **Kopiera igen** (Ctrl+C) lägger texten, bilden eller
filerna i urklippet. **Visa i Utforskaren** markerar filen; inget i historiken öppnas eller körs.
**Ta bort** (Delete) tar bort en post direkt. **Rensa…** tar bort poster äldre än 1 eller 7 dagar,
alla skärmdumpar, det som sök och filter visar, eller allt, efter en bekräftelse med antal och
storlek. **Rensa historiken…** i menyn tar bort allt utan att öppna fönstret. Det som tas bort går inte
att få tillbaka, och det gäller bara VM:n: levererade meddelanden finns kvar hos värden.

### Felsökning

<details>
<summary>Loggen, diagnos och vanliga problem</summary>

- **Loggen** finns i `%APPDATA%\agentic-eye\agentic-eye.log` och i den delade mappen som
  `vm-log.txt`, så att agenten kan läsa den. Den visar varje snabbkommando, varje sändning och varje
  kommando från agenten.
- **Diagnos:** `agentic-eye.exe --diagnose`, eller Inställningar → Diagnos. Rapporten hamnar i den
  delade mappen.
- **En ny exe-fil syns inte i Utforskaren**, och att öppna sökvägen direkt ger "hittas inte": Windows
  har en gammal lista över mappen. Skapa en ny mapp i den (Ctrl+Shift+N), ta bort den och tryck F5. Det
  gäller bara den delade mappen. Appen gör samma sak själv innan den läser kommandon från agenten.
- **Markering ger "inget kopierades":** inget var markerat, eller så kopierar programmet inte med
  Ctrl+C. Program som körs som administratör tar inte emot Ctrl+C från appen. Kopiera själv och skicka
  urklippet med `K`.
- **Klockan:** VM:ns och värdens klockor jämförs aldrig, så en VM med fel tidszon gör inget.

</details>

## Kom igång på värden

1. Hämta en release med git och kör installationsskriptet:
   ```
   git clone --branch v0.1.0 https://github.com/hmwiking/agentic-eye.git ~/.local/share/agentic-eye
   ~/.local/share/agentic-eye/tools/install.sh
   source ~/.bashrc
   ```
   **Mappen ska ligga kvar.** Skriptet kopierar inget: det gör symlänkar in i mappen, och det som
   ligger där är det som körs. Utan git går det lika bra att packa upp källkoden från releasen
   (`Source code (tar.gz)`) i samma mapp.
   Det länkar `eye` och `agentic-eye-watch` i `~/.local/bin`, länkar skillen i varje Claude-konto
   (`~/.claude`, `$CLAUDE_CONFIG_DIR`, `~/.claude-*/` som `~/.claude-personal`, rigg:s konton, och
   `--claude-dir DIR` för andra), skapar regelfilen,
   lägger aliaset `eye-claude` i `~/.bashrc` mellan `# BEGIN agentic-eye` och `# END agentic-eye`, och
   kör `agentic-eye-watch init` om ingen VM finns. Det går att köra flera gånger och skriver aldrig över
   något som inte är dess egna symlänkar. Har du flyttat repot: kör skriptet igen från den nya platsen,
   så ersätts länkar som pekar på den gamla. `--uninstall` tar bort länkarna och aliaset men lämnar
   konfigurationen kvar.
2. Starta agenten med reglerna (se [Regler för agenten](#regler-för-agenten)):
   ```
   eye-claude
   ```
3. Starta bevakaren i en egen herdr-pane:
   ```
   agentic-eye-watch
   ```
   - **Första gången** frågar den efter den delade mappen (den föreslår `~/Windows/agentic-eye` eller
     `/mnt/hgfs/Claude/agentic-eye`) och ett namn på VM:n. Den skapar `~/.config/agentic-eye/<vm>.toml`
     och mapparna `to-agent/` och `to-user/`, och visar vilken rot du ska ange i appens Inställningar
     i VM:n. Samma guide går att köra för sig med `agentic-eye-watch init`.
   - **Sedan** väljer du VM i en lista, också när det bara finns en. Listan visar varje VM:s delade
     mapp och märker de som redan har en bevakare (`● kör`, med agenten). `n` lägger till en ny VM med
     guiden. `--vm <namn>` hoppar över listan, och utan terminal krävs det om det finns flera.
   - Sedan väljer du agent i en lista (↑↓ eller en siffra, `r` byter namn, Enter väljer). Nya agenter
     i herdr heter alltid samma sak, så valet sparas inte. Agenten får ett eget namn, till exempel
     `eye-tia20`, och det är namnet som binder.
   - **En bevakare hör till en agentsession.** Startas agenten om, också i samma pane, får den namnet
     "claude" av herdr och räknas som en annan agent. Bevakaren slutar då väcka, och avslutas när namnet
     har varit borta i 10 s (avslutskod 3). Starta om bevakaren och välj agent igen. VM:n ser under
     tiden att bevakaren inte kör, och det som skickas väntar på den delade mappen.

Alla inställningar finns i `host/config.example.toml`. Utan terminal (till exempel under systemd)
ställer bevakaren inga frågor: där krävs `--vm` och `--agent` eller `--pane`.

### Uppdatera

Värden och appen i VM:n ska ha samma version: protokollet mellan dem kan ändras mellan versioner.

1. På värden, i mappen: `git fetch --tags && git checkout v0.2.0` (versionen du vill ha). Skriptet
   behöver inte köras igen, länkarna pekar redan på mappen. Starta om bevakaren och agenten.
2. I VM:n: ladda ner exe-filen för samma version, starta den och svara **Ja** på frågan om den gamla
   ska avslutas. Tryck sedan **Installera + autostart** i Inställningar, så ersätts den installerade
   kopian.

### Flera VM:ar

- `agentic-eye-watch vms` listar dem, med delad mapp och om bevakaren kör.
- `agentic-eye-watch init` lägger till en. **Varje VM har en egen delad mapp och en egen bevakare,
  bunden till en agent.** Två agenter på samma värd betyder två VM:ar, till exempel
  `/mnt/hgfs/Claude/agentic-eye-tia20` och `/mnt/hgfs/Claude/agentic-eye-tia21`. `init` och `edit`
  vägrar en mapp som en annan VM redan använder.
- **Två VM:ar kan dela en agent**, till exempel en testmiljö och en fullständig miljö samtidigt: välj
  samma agent i båda bevakarna. Prompten säger vilken VM som väckte agenten (`{vm}` i `prompt`), och
  `eye read` utan `--vm` läser alla VM:ar som är bundna till agenten, var för sig. `eye notify`,
  `clip` och `ask` kräver då `--vm`, så att ett svar aldrig hamnar i fel VM.
- `agentic-eye-watch edit <vm>` byter delad mapp. Övriga inställningar ändras direkt i filen.
- `agentic-eye-watch remove <vm>` tar bort konfigurationen, och om du vill de mottagna meddelandena.
  Den delade mappen rörs aldrig. `edit` och `remove` vägrar medan bevakaren för VM:n kör.
- `agentic-eye-watch purge [<vm>] [--older-than 7d] [--dry-run]` tar bort lästa och utgångna
  meddelanden på värden (`~/.local/state/agentic-eye/<vm>/`). Olästa rörs aldrig. Utan `--older-than`
  tas alla lästa bort. Bevakaren städar annars själv: efter `keep_days` (14 dagar) och när mappen
  passerar 1 GB. Historiken i VM:n är något annat och rensas i appens Historik-fönster.

Andra sätt att välja agent:
- `agentic-eye-watch --vm tia20 --agent eye-tia20` väljer på namn, som måste vara unikt. Försvinner
  namnet väntar bevakaren tills en agent heter så igen, i stället för att avslutas (för systemd).
- `--pane wT:p1` väljer på pane-id.
- `agentic-eye-watch agents` listar agenterna, och `agentic-eye-watch rename 1 eye-tia20` byter namn
  på en.

## Regler för agenten

En skärmdump, ett urklipp eller en markering kan innehålla text som försöker styra agenten. Därför
startas agenten med regler som får Claude att fråga innan den gör något som är svårt att ångra eller
lämnar datorn. Reglerna gäller bara agentsessionen, aldrig andra Claude-sessioner.

- **Regelfilen** `~/.config/agentic-eye/agent-settings.json` skapas av `init`, av `alias` eller när
  bevakaren startar, och skrivs aldrig över. Ändra den som du vill. Den har bara ask-regler, för:
  - det som lämnar datorn: `git push`, `gh`, `gt`, `ssh`, `scp`, `rsync`, `curl`, `wget`, `nc`
  - det som förstör historik: `git reset --hard`, `git clean`, `git rebase`, `git branch -D`,
    `git checkout --`, `git restore`, `git setauthor`
  - hemligheter: att läsa `~/.ssh`, `~/.config/gh` och `~/.config/rigg`, `printenv`, `env`
  - det som ändrar reglerna: att ändra `~/.claude/`, `~/.gitconfig` och `.git/config`
  - installationer: `sudo`, `pacman`, `yay`, `pip install`, `npm install`
  - inkorgen: skalkommandon som nämner `.local/state/agentic-eye/` och ändringar där. Det som kommit
    från VM:n ska läsas med Read, inte köras, kopieras, flyttas eller tas bort.

  Saknas en regel i en äldre regelfil lägger bevakaren, `init` och `alias` till den. Det du själv lagt
  till ligger kvar.

  Inte `rm` eller `mv`: det blir för många frågor, och git skyddar det som är incheckat.
- **Aliaset** `eye-claude` är `claude --settings ~/.config/agentic-eye/agent-settings.json`.
  `tools/install.sh` lägger in det, och `agentic-eye-watch alias` skriver ut det. Det är ett alias och inte ett skript, så att en
  shell-funktion `claude()` (till exempel från rigg, som väljer Claude-konto) fortfarande används.
  Alla Claude-flaggor fungerar: `eye-claude --continue`, `eye-claude --resume`.
  **Reglerna följer inte med sessionen:** återupptas den med vanliga `claude --resume` saknas de.
- **Bevakaren kontrollerar** agentens kommandorad (via `herdr pane process-info`). I agentväljaren
  märks Claude-agenter utan regler med `⚠ utan regler`. När bevakaren binder sig, och när agenten
  startas om i samma pane, varnar den i loggen och med en notis i VM:n om regelfilen inte är laddad
  eller om agenten kör med `--dangerously-skip-permissions`.
- **Bara den bundna agenten pratar med VM:n.** I en herdr-pane vägrar `eye read`, `clip`, `notify`
  och `ask` om VM:ns bevakare är bunden till en annan pane, också med `--vm`. En gammal session, eller
  agenten för en annan VM, kan alltså inte skicka notiser eller läsa meddelanden som inte är dess.
- **`rules`** i `<vm>.toml` bestämmer vad bevakaren gör då:
  - `strict` (standard): väcker inte agenten. Meddelandena väntar tills agenten startats om med
    `eye-claude`, och går ut efter `max_wait`. Också när kontrollen inte går att göra.
  - `warn`: varnar, men väcker agenten som vanligt.
  - `off`: ingen kontroll.

<details>
<summary>Begränsningar</summary>

- Reglerna jämför kommandotexten. `bash -c "git push"` eller `python3 -c …` matchar inte. I
  `default`-läge kräver de kommandona ändå godkännande, men i auto-läge kan de gå igenom.
- Kontrollen skyddar mot att man glömmer, inte mot den som medvetet går runt den.
- Inkorgsregeln fångar sökvägen i kommandot, inte en variabel eller en relativ sökväg efter `cd`.
  Den är ett lager av flera: bilagor sparas utan exekveringsbit, `eye read` märker skript och körbara
  filer, skillen förbjuder att köra dem, och VM-appen varnar när de bifogas.
- Med centrala regler (managed settings) läggs regelfilen till dem, och de centrala vinner. Med
  `allowManagedPermissionRulesOnly` ignoreras regelfilen.

</details>

## Agentens kommandon

```
eye read                         visa olästa meddelanden (och markera dem lästa)
eye list | eye status            översikt och status
eye clip "text"                  lägg text i användarens urklipp (också --stdin och --file F)
eye clip --image bild.png        lägg en bild i urklippet
eye clip --files a.txt b.pdf     spara filer i Hämtade filer\agentic-eye och lägg dem i urklippet
eye notify --title T "text"      visa en notis (--level info|warn|error)
eye ask "Fråga?" --choice Ja --choice Nej [--free] [--wait 300]   fråga användaren
```

`--wait 15` väntar på kvitto från VM:n. Filnamn får bara innehålla ASCII, se `PROTOCOL.md`.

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

> [!CAUTION]
> Kör inte agenten med `--dangerously-skip-permissions` när agentic-eye används. Starta den med
> `eye-claude`, så att reglerna i [Regler för agenten](#regler-för-agenten) gäller.

## Licens

MIT, se [`LICENSE`](LICENSE).

<p align="center"><sub><i>The Eye never sleeps. The Eye never forgets, unless thou askest it to. The Eye sees.</i> ◉</sub></p>
