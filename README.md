# STL-bibliotek

Et lokalt Windows-program til at finde og holde styr på STL-filer til 3D-print.

- Scan en mappe og dens undermapper. Startmappen er `D:\3D printing` og kan ændres med **Vælg mappe**.
- Søg på filnavn og mappesti, og filtrér efter printstatus.
- Rotér og zoom i 3D-visningen, eller vælg **Billeder**, når der ligger billeder i modellens mappe.
- Skriv noter, og markér modeller som printet. Ændringer gemmes automatisk i `%LOCALAPPDATA%\StlBibliotek\catalog.db`.

## Kør og test

Projektet bygges på Windows med .NET 11 SDK ifølge [global.json](global.json). Appen kører på .NET 8 Desktop Runtime.

Kør fra projektets rod:

```powershell
dotnet run --project src/StlBibliotek/StlBibliotek.csproj
dotnet test StlBibliotek.slnx
```

Du kan også åbne [StlBibliotek.slnx](StlBibliotek.slnx) i Visual Studio. Kildekoden ligger i [src/StlBibliotek](src/StlBibliotek), og xUnit-testene ligger i [tests/StlBibliotek.Tests](tests/StlBibliotek.Tests).

Klik på **Scan bibliotek** første gang og igen, når du har tilføjet eller ændret filer. Hvis en fil flyttes eller omdøbes, bliver den registreret som en ny post, og den gamle post beholder sine noter og sin printstatus.