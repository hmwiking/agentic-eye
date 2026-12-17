# Ändringar

Värden och appen i VM:n ska ha samma version. Se README, "Uppdatera".

## 0.1.0

Den första publika versionen.

**Från VM:n till agenten**
- Skärmdumpar (utsnitt, aktivt fönster, hela skärmen), urklippet, markerad text och meddelanden med
  filer, med snabbkommandon och förhandsvisning.
- Kod ur TIA Portal (LAD/FBD och GRAPH som SimaticML) och SIMOTION SCOUT (MCC, LAD/FBD och
  deklarationstabeller), ur urklippet.

**Från agenten till VM:n**
- `eye clip` lägger text, bilder och filer i urklippet, `eye notify` visar notiser och `eye ask`
  ställer frågor med knappar och fritext.

**Appen i VM:n**
- Huvudfönster med ett pixelöga som visar status, historik över allt som skickats och tagits emot,
  och installation med autostart. Windows 10 och 11, .NET Framework 4.8.

**Värden**
- `agentic-eye-watch` bevakar den delade mappen och väcker agenten i herdr med en fast prompt.
  Innehåll från VM:n når aldrig prompten. Flera VM:ar kan dela en agent.
- `tools/install.sh` installerar kommandona, skillen, regelfilen och aliaset `eye-claude`.

**Kända begränsningar**
- Exe-filen är inte signerad: Windows SmartScreen varnar första gången.
- systemd-enheten är oprovad.
