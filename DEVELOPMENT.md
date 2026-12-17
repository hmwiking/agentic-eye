# Utveckling

## Bygga

```
tools/build.sh          värdens tester och Windows-appen (bin/agentic-eye.exe)
tools/install.sh        installera på värden (symlänkar, skill, regelfil, alias), --uninstall tar bort
tools/build.sh test     bara testerna
tools/deploy.sh --out ~/Windows/agentic-eye-app   bygg och lägg exe-filen i mappen
```

Windows-appen byggs på Linux med `dotnet` mot .NET Framework 4.8 (referenssammansättningarna hämtas
automatiskt). Nya `.cs`-filer måste läggas till i `win/AgenticEye.csproj`, som listar dem uttryckligen.

## Prova en ny version i VM:n

1. `tools/deploy.sh --out ~/Windows/agentic-eye-app`. Mappen måste anges varje gång. Exe-filen får ett nytt namn för varje bygge (`agentic-eye-<version>-<sha>.exe`),
   och de gamla tas bort.
2. I VM:n: skapa en ny mapp i `agentic-eye-app` (Ctrl+Shift+N), ta bort den och tryck F5. Annars
   visar Utforskaren en gammal lista (se nedan).
3. Starta den nya exe-filen och svara **Ja** på frågan om den gamla ska avslutas.
4. Kontrollera i `~/Windows/agentic-eye/vm-log.txt` att raden `start v… · …<sha>.exe` har rätt namn.

## Släppa en version

1. Höj versionen på en gren, i både `win/AgenticEye.csproj` (`<Version>`) och
   `host/agentic_eye/__init__.py` (`VERSION`), och skriv ett avsnitt `## <version>` i `CHANGELOG.md`.
   In via PR till `dev`, och sedan `dev` till `main`.
2. Tagga `main` och pusha taggen:
   ```
   git checkout main && git pull
   git tag -a v0.1.0 -m "agentic-eye 0.1.0"
   git push origin v0.1.0
   ```
3. `tools/release.sh` kontrollerar versionerna, taggen och att arbetskatalogen är ren, kör testerna,
   bygger `dist/agentic-eye-<version>.exe` och `dist/SHA256SUMS` och skapar releasen som ett utkast
   med avsnittet ur `CHANGELOG.md` som text. `--no-gh` bygger bara.
4. Läs igenom utkastet på GitHub och publicera det.

Exe-filen är inte signerad. Ändras protokollet ska det stå i `CHANGELOG.md`, eftersom värden och
appen då måste uppdateras samtidigt.

## Den delade mappen (Samba eller hgfs)

Två regler gäller allt som går mellan värden och VM:n:

- **Skriv aldrig om en fil som VM:n läser under samma namn.** Windows cachar innehållet, och Samba
  märker inte ändringar som görs direkt på värdens disk. Därför skrivs värdens status som en ny
  `status-<ms>.json` varje gång, och därför får varje bygge ett nytt filnamn.
- **Windows cachar också listan över en mapp.** En ny fil som värden skapar kan vara osynlig i VM:n i
  flera minuter. Listan läses om när VM:n själv skriver i mappen. Appen skriver därför och tar bort
  `to-user/.vm-probe` före varje läsning av kommandon. Utan det tog ett kommando 1–2 minuter, med det
  tar det runt en sekund.
- **Jämför aldrig klockor mellan sidorna.** Åldrar mäts med läsarens egen klocka: värden med filernas
  ändringstid, VM:n med en `Stopwatch` från när den först såg filen.

## Loggar

- VM-appen: `%APPDATA%\agentic-eye\agentic-eye.log` och `vm-log.txt` i den delade mappen.
- Bevakaren: loggar till sin terminal. Lokalt tillstånd finns i `~/.local/state/agentic-eye/<vm>/`.

## Git

Allt arbete görs på en egen gren från `dev` och går in via en PR till `dev`. `main` får bara
verifierat innehåll från `dev`.
