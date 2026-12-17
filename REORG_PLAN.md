# PlotterEditor - Kodbas Omorganiseringsplan

## Mål
- **Modulär struktur** med tydliga ansvarsområden
- **Inga långa filer** (max ~300 rader per fil)
- **Professionell mappstruktur** efter domän/lag
- **Behåll EXAKT samma funktionalitet** - ingen logikändring
- Ta bort onödiga filer/funktioner
- Allt ska ha sin plats

---

## Nuvarande struktur (problem)

```
Source/
├── GUI/                    # XAML code-behind (blandat)
│   ├── MainWindow.xaml (1415 rader!) 
│   ├── MainWindow.xaml.cs
│   ├── SettingsWindow.xaml.cs
│   ├── EdgeDetectionWindow.xaml.cs
│   └── SplashScreen.xaml.cs
└── Modules/MainWindow/     # 17 filer, MainWindow.Shapes.cs = 1030 rader!
    ├── MainWindow.AppSettings.cs
    ├── MainWindow.FillCache.cs
    ├── MainWindow.GCode.cs (896 rader)
    ├── MainWindow.GcodeAsync.cs
    ├── MainWindow.Input.cs (801 rader)
    ├── MainWindow.Keybindings.cs
    ├── MainWindow.Properties.cs
    ├── MainWindow.Rendering.cs (595 rader)
    ├── MainWindow.SaveLoad.cs
    ├── MainWindow.Serial.cs
    ├── MainWindow.Shapes.cs (1030 rader!) ← KRITISK
    ├── MainWindow.Speed.cs
    ├── MainWindow.Themes.cs
    ├── MainWindow.UndoRedo.cs
    └── MainWindow.Views..cs

Modules/                    # Blandade domäner
├── Gcode/GcodeText.cs
├── ImageProcessing/ImageVectorizer.cs
├── Paths/PathPoint.cs, PlotShape.cs, Skeleton.cs
├── Shapes/ShapeFill.cs (675 rader), ShapeFill.Patterns.cs, Shading.cs
└── Theme/ThemeService.cs
```

---

## Målstruktur (Feature-baserad / Clean Architecture)

```
PlotterTool/
├── src/
│   ├── PlotterTool.Core/                    # Domänlogik, inga UI-beroenden
│   │   ├── Domain/
│   │   │   ├── Shapes/
│   │   │   │   ├── ShapeObject.cs           # Från MainWindow.Shapes.cs
│   │   │   │   ├── ShapeTypes.cs            # Enum ShapeType, FillMode etc
│   │   │   │   ├── ShapeGeometry.cs         # Geometri-hjälpare (ToSKRect, ToSKContours)
│   │   │   │   ├── ShapeBooleanOps.cs       # Union/Difference/Intersection
│   │   │   │   ├── ShapeAlignment.cs        # Align/Distribute/Order/MatchSize
│   │   │   │   └── ShapeFactory.cs          # Skapa former
│   │   │   ├── Fill/
│   │   │   │   ├── FillEngine.cs            # GenerateFillPaths (från ShapeFill.cs)
│   │   │   │   ├── FillPatterns.cs          # Scanline/Concentric/Patterns
│   │   │   │   ├── FillClipping.cs          # InsetContours, ClipPolyline
│   │   │   │   └── FillPathUtils.cs         # ExtractContours, ErodePath
│   │   │   ├── GCode/
│   │   │   │   ├── GCodeGenerator.cs        # BuildGcode, GetOutline (från MainWindow.GCode.cs)
│   │   │   │   ├── GCodeAsync.cs            # Bakgrundsgenerering
│   │   │   │   ├── GCodeExport.cs           # Export/serialisering
│   │   │   │   └── GCodeTypes.cs            # GCodeLine, GCodeStats
│   │   │   ├── Paths/
│   │   │   │   ├── PathPoint.cs
│   │   │   │   ├── PlotShape.cs
│   │   │   │   └── Skeleton.cs
│   │   │   ├── Image/
│   │   │   │   └── ImageVectorizer.cs
│   │   │   └── Serialization/
│   │   │       ├── ProjectSerializer.cs     # SaveLoad
│   │   │       └── AppSettings.cs
│   │   ├── Application/
│   │   │   ├── Commands/                    # Command pattern för Undo/Redo
│   │   │   ├── Services/
│   │   │   │   ├── UndoRedoService.cs
│   │   │   │   ├── FillCacheService.cs
│   │   │   │   └── MachineControlService.cs
│   │   │   └── ViewModels/                  # MVVM ViewModels (framtida)
│   │   └── Infrastructure/
│   │       ├── Serial/SerialPortWrapper.cs
│   │       └── Themes/ThemeService.cs
│   │
│   ├── PlotterTool.UI/                      # WPF-specifikt (Views, ViewModels)
│   │   ├── Views/
│   │   │   ├── MainWindow.xaml              # Endast layout, inga handlers
│   │   │   ├── MainWindow.xaml.cs           # Minimal code-behind
│   │   │   ├── Controls/
│   │   │   │   ├── Toolbar.xaml
│   │   │   │   ├── Toolbar.xaml.cs
│   │   │   │   ├── Sidebar/
│   │   │   │   │   ├── DesignTab.xaml
│   │   │   │   │   ├── GCodeTab.xaml
│   │   │   │   │   ├── MachineTab.xaml
│   │   │   │   │   └── Sidebar.xaml
│   │   │   │   ├── Workspace/
│   │   │   │   │   ├── WorkspaceCanvas.xaml
│   │   │   │   │   ├── ShapeObjectLayer.xaml
│   │   │   │   │   └── GCodeVisualization.xaml
│   │   │   │   ├── StatusBar.xaml
│   │   │   │   └── HintBar.xaml
│   │   │   ├── Dialogs/
│   │   │   │   ├── SettingsWindow.xaml
│   │   │   │   ├── EdgeDetectionWindow.xaml
│   │   │   │   └── SplashScreen.xaml
│   │   │   └── Converters/
│   │   ├── ViewModels/
│   │   │   ├── MainViewModel.cs
│   │   │   ├── DesignViewModel.cs
│   │   │   ├── GCodeViewModel.cs
│   │   │   ├── MachineViewModel.cs
│   │   │   └── StatusViewModel.cs
│   │   ├── Input/
│   │   │   ├── InputHandler.cs              # Mouse/Keyboard från MainWindow.Input.cs
│   │   │   ├── KeyBindings.cs
│   │   │   └── MouseGestures.cs
│   │   ├── Rendering/
│   │   │   ├── RenderEngine.cs              # PaintSurface logik
│   │   │   ├── ShapeRenderer.cs
│   │   │   ├── GCodeRenderer.cs
│   │   │   ├── GridRenderer.cs
│   │   │   └── SelectionRenderer.cs
│   │   └── Commands/
│   │       ├── UICommands.cs                # RelayCommand implementation
│   │       └── ApplicationCommands.cs
│   │
│   └── PlotterTool.App/                     # Entry point
│       ├── App.xaml
│       ├── App.xaml.cs
│       ├── Bootstrapper.cs                  # DI-konfiguration
│       └── Program.cs                       # Main (om .NET 6+ style)
│
├── tests/
│   ├── PlotterTool.Core.Tests/
│   └── PlotterTool.UI.Tests/
│
└── PlotterTool.sln
```

---

## Fil-för-fil-mappning (vad går vart)

### 1. ShapeFill.cs (675 r) → Uppdelas i 4 filer i `Core/Domain/Fill/`

| Ny fil | Ansvar | Metoder |
|--------|--------|---------|
| `FillEngine.cs` | Huvudentrypunkt | `GenerateFillPaths`, `GetWorldContours` |
| `FillPatterns.cs` | Scanline/Concentric | `GenerateScanlines`, `GenerateConcentric`, `GeneratePattern` |
| `FillClipping.cs` | Klippning/Inset | `InsetContours`, `BuildEdges`, `ClipPolyline`, `InsideEvenOdd` |
| `FillPathUtils.cs` | Path-hjälpare | `ExtractContoursFromPath`, `ExtractClosedPolysWithWinding`, `ErodePath`, `IsClockwise` |

### 2. ShapeFill.Patterns.cs (369 r) → Flyttas till `FillPatterns.cs` (sammanfogas)

### 3. MainWindow.Shapes.cs (1030 r) → Uppdelas i 6 filer i `Core/Domain/Shapes/`

| Ny fil | Ansvar | Metoder |
|--------|--------|---------|
| `ShapeObject.cs` | Datamodell | ShapeObject-klass, properties, ToSKRect, ToSKContours |
| `ShapeTypes.cs` | Enum/typer | ShapeType, FillMode, PathPoint, ShapeAlignment enum |
| `ShapeGeometry.cs` | Geometri | BooleanOperation, CleanContours, ExtractContoursFromPath, IsApproxEllipse, BuildOpPath |
| `ShapeBooleanOps.cs` | Booleska operationer | Union, Difference, Intersect (wrapper) |
| `ShapeAlignment.cs` | Justering/ordning | Align, Distribute, Order, MatchSize (static klass) |
| `ShapeFactory.cs` | Skapande | AddRectangle, AddCircle, AddText etc. |

### 4. MainWindow.GCode.cs (896 r) → Uppdelas i 3 filer i `Core/Domain/GCode/`

| Ny fil | Ansvar |
|--------|--------|
| `GCodeGenerator.cs` | `BuildGcode`, `GetOutline`, `FlattenQuadToPoints`, `FlattenCubicToPoints`, `FlattenConicToPoints` |
| `GCodeExport.cs` | Export, filskrivning |
| `GCodeTypes.cs` | `GCodeLine`, `GCodeStats`, `GCodePoint` dataklasser |

### 5. MainWindow.GcodeAsync.cs → `Core/Domain/GCode/GCodeAsync.cs` (flyttas, renames)

### 6. MainWindow.Input.cs (801 r) → Uppdelas i `UI/Input/`

| Ny fil | Ansvar |
|--------|--------|
| `InputHandler.cs` | MouseDown/Move/Up, Wheel, Shape hit-testing |
| `KeyBindings.cs` | KeyDown, Hotkeys, Tab-switch |
| `MouseGestures.cs` | Drag, Pan, Zoom, Selection rectangle |

### 7. MainWindow.Rendering.cs (595 r) → Uppdelas i `UI/Rendering/`

| Ny fil | Ansvar |
|--------|--------|
| `RenderEngine.cs` | PaintSurface, koordinattransform |
| `ShapeRenderer.cs` | Rita former, fill, outline, handles |
| `GCodeRenderer.cs` | Rita G-code paths, pen, travel |
| `GridRenderer.cs` | Grid, build plate border |
| `SelectionRenderer.cs` | Selection box, hover highlights |

### 8. MainWindow.Views..cs → `UI/Rendering/ViewManager.cs` (Zoom, Pan, FitSelection, CenterView)

### 9. MainWindow.Keybindings.cs → `UI/Input/KeyBindings.cs` (flyttas)

### 10. MainWindow.Properties.cs → `Core/Domain/Shapes/ShapeObject.cs` (properties logik)

### 11. MainWindow.FillCache.cs → `Core/Application/Services/FillCacheService.cs`

### 12. MainWindow.UndoRedo.cs → `Core/Application/Services/UndoRedoService.cs` + `Core/Application/Commands/`

### 13. MainWindow.SaveLoad.cs → `Core/Domain/Serialization/ProjectSerializer.cs`

### 14. MainWindow.AppSettings.cs → `Core/Domain/Serialization/AppSettings.cs`

### 15. MainWindow.Serial.cs → `Core/Infrastructure/Serial/SerialPortWrapper.cs` + `UI/ViewModels/MachineViewModel.cs`

### 16. MainWindow.Speed.cs → `UI/ViewModels/MachineViewModel.cs` (speed settings)

### 17. MainWindow.Themes.cs → `Core/Infrastructure/Themes/ThemeService.cs` (redan där, bara cleanup)

### 18. MainWindow.xaml (1415 r) → Uppdelas i UserControls

| Ny UserControl | Innehåll |
|----------------|----------|
| `Toolbar.xaml` | Topp-verktygsrad (ModeToggle, New/Save, Undo, Shapes, Operations, Align, Distribute, Order, View, MatchSize, Grid) |
| `Sidebar.xaml` | TabControl med Design/GCode/Machine tabs |
| `Sidebar/DesignTab.xaml` | Properties, Text, Fill panels |
| `Sidebar/GCodeTab.xaml` | Generate/Export, Preview, Stats |
| `Sidebar/MachineTab.xaml` | Bed, Speed, Pen, Origin, Connection, Jog, Plot, Console |
| `Workspace/WorkspaceCanvas.xaml` | Canvas + BuildPlate + ShapeObjectLayer + Controls |
| `Workspace/ShapeObjectLayer.xaml` | SKElement för former |
| `Workspace/GCodeVisualization.xaml` | SKElement för G-code preview |
| `StatusBar.xaml` | Cursor, Zoom, Selection, HintBar |

### 19. SettingsWindow, EdgeDetectionWindow, SplashScreen → `UI/Views/Dialogs/` (flyttas)

---

## Steg-för-steg implementeringsplan

### Fas 1: Core-domän (ingen UI-kod)
1. Skapa mappstruktur `src/PlotterTool.Core/Domain/{Shapes,Fill,GCode,Paths,Image,Serialization}`
2. Extrahera ShapeFill.cs → 4 filer i Fill/
3. Extrahera MainWindow.Shapes.cs → 6 filer i Shapes/
4. Extrahera MainWindow.GCode.cs → 3 filer i GCode/
5. Flytta PathPoint, PlotShape, Skeleton, ImageVectorizer
6. Extrahera SaveLoad/AppSettings → Serialization/
7. Flytta ThemeService, SerialPortWrapper till Infrastructure/

### Fas 2: Application Services
1. Skapa `Core/Application/Services/{UndoRedoService,FillCacheService,MachineControlService}`
2. Skapa `Core/Application/Commands/` för Command pattern

### Fas 3: UI-lager
1. Skapa `src/PlotterTool.UI/` projekt
2. Uppdela MainWindow.xaml i UserControls
3. Skapa ViewModels (MVVM)
4. Extrahera Input/Rendering till UI/Input, UI/Rendering
5. Flytta Dialog-fönster

### Fas 4: App & DI
1. Skapa Bootstrapper.cs för DI
2. Uppdatera App.xaml.cs
3. Ta bort `Source/Modules/MainWindow/` helt

### Fas 5: Rengöring & Verifiering
1. Ta bort obj/bin-mappar
2. Kör build, fixa namespaces
3. Kör applikation, verifiera all funktionalitet
4. Ta bort onödiga filer (dubletter, dead code)

---

## Filer att ta bort / konsolidera

| Fil | Åtgärd | Anledning |
|-----|--------|-----------|
| `Source/Modules/MainWindow/MainWindow.Views..cs` | → `UI/Rendering/ViewManager.cs` | Otydligt namn, flytta |
| `Modules/Shapes/Shading.cs` | Granska / ta bort | Används det? |
| `Modules/Gcode/GcodeText.cs` | → `Core/Domain/GCode/GCodeTypes.cs` | Dubbletter? |
| `AssemblyInfo.cs` | Ta bort | Används inte (.NET SDK hanterar) |
| `obj/`, `bin/` | Ta bort | Build-artifacts |
| Dubbla `MainWindow.g.i.cs` etc | Ta bort | Generated files |

---

## Namnkonventioner

- **Mappar**: PascalCase (`Domain`, `Fill`, `Shapes`)
- **Filer**: PascalCase (`FillEngine.cs`, `ShapeObject.cs`)
- **Klasser**: PascalCase
- **Interfaces**: `I` + PascalCase (`IFillEngine`)
- **Tjänster**: `*Service` suffix
- **ViewModels**: `*ViewModel` suffix
- **Commands**: `*Command` suffix

---

## Definition of Done per fas

- [ ] Byggar utan fel/varningar (utom NU1701)
- [ ] Alla tester passerar (lägg till om saknas)
- [ ] Applikationen startar och all funktionalitet fungerar identiskt
- [ ] Ingen fil > 300 rader (utom XAML)
- [ ] Tydlig separation: Core har **inga** WPF/SkiaSharp.Views referenser
- [ ] UI-projekt refererar endast till Core, inte tvärtom

---

## Risker & Mitigering

| Risk | Mitigering |
|------|------------|
| Bryter funktionalitet vid flytt | Gör en fil i taget, bygga & testa efter varje |
| Cirkulära beroenden | Core = inga UI-referenser; UI → Core enriktning |
| Stora XAML-filer svåra att merge | Dela upp i UserControls tidigt |
| NuGet-paket i fel projekt | Core = SkiaSharp (ingen WPF); UI = SkiaSharp.Views.WPF, MaterialDesign |

---

## Tidsuppskattning

| Fas | Timmar |
|-----|--------|
| 1. Core-domän | 4-6h |
| 2. Application Services | 2-3h |
| 3. UI-lager + ViewModels | 6-8h |
| 4. App & DI | 1-2h |
| 5. Rengöring & verifiering | 2-3h |
| **Totalt** | **15-22h** |

---

## Nästa steg

Börja med **Fas 1**: Skapa mappstruktur och flytta `ShapeFill.cs` → `Core/Domain/Fill/` uppdelat i 4 filer. Detta är mest isolerat (ingen UI-kod) och ger snabb feedback om strukturen fungerar.