# STL-bibliotek

Et lokalt Windows-program til at finde og holde styr på STL-filer til 3D-print.

- Tilføj en eller flere biblioteksmapper med **Mapper…**. Listen gemmes, og **Scan bibliotek** gennemgår alle valgte mapper og deres undermapper. Startmappen er `D:\3D printing`.
- Søg på filnavn og mappesti, og filtrér efter printstatus.
- Rotér og zoom i 3D-visningen, eller vælg **Billeder**, når der ligger billeder i modellens mappe.
- Skriv noter, og markér modeller som printet. Ændringer gemmes automatisk i `%LOCALAPPDATA%\StlBibliotek\catalog.db`.
- Træk i skillelinjerne for at ændre panelernes størrelse. Vælg temaet **Hvid**, **Sort** eller **Skiferblå** øverst. Størrelser og tema huskes, og **Nulstil layout** gendanner standardstørrelserne.

## Kør og test

Projektet bygges på Windows med .NET 11 SDK ifølge [global.json](global.json). Appen kører på .NET 10 Desktop Runtime (LTS).

Kør fra projektets rod:

```powershell
dotnet run --project src/StlBibliotek/StlBibliotek.csproj
dotnet test --solution StlBibliotek.slnx
```

Hvis testplatformens proceskommunikation er begrænset i dit miljø, kan du køre testprojektet direkte med `dotnet run --project tests/StlBibliotek.Tests`.

Du kan også åbne [StlBibliotek.slnx](StlBibliotek.slnx) i Visual Studio. Kildekoden ligger i [src/StlBibliotek](src/StlBibliotek), og xUnit-testene ligger i [tests/StlBibliotek.Tests](tests/StlBibliotek.Tests).

Klik på **Scan bibliotek** første gang og igen, når du har tilføjet eller ændret filer. Efter scanningen kan du gennemgå manglende filer og vælge, om deres katalogposter skal beholdes eller slettes. Sletning fjerner også posternes noter og printstatus. En flyttet eller omdøbt fil registreres som en ny post.

## Hent fra GitHub

Åbn **Releases** i GitHub-repositoriet, og hent `StlBibliotek-win-x64.zip`. Pak hele ZIP-filen ud, og start `StlBibliotek.exe`. Pakken indeholder den nødvendige .NET-runtime.

Workflowet bygger og tester ved pushes til `master`, pull requests og manuelle kørsler. Efter et vellykket build ligger ZIP-filen også under **Actions → Artifacts**. Når workflowet er på GitHub, kan du pushe et nyt versionstag, f.eks. `v1.0.0`, for at udgive ZIP-filen under **Releases**:

```powershell
git tag v1.0.0
git push origin v1.0.0
```
