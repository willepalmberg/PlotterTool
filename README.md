# PlotterTool (UNDER HEAVY DEVELOPMENT)

**PlotterTool** is a modern, desktop vector design, G-code generation, and direct machine control application built for pen plotters and CNC drawing machines. Built on **WPF (.NET)** and hardware-accelerated with **SkiaSharp**, it streamlines the entire workflow from designing shapes and text to generating optimized toolpaths and streaming G-code directly to your plotter.

## Features

### Vector Design & Canvas Workspace

- **Interactive 2D Canvas:** Smooth zooming, panning, grid toggling, and magnetic snapping for precise object placement.
- **Primitives & Media:** Create rectangles, rounded rectangles, circles, triangles, custom text (using any installed system font), and import raster images.
- **Boolean & Transform Operations:** Combine or modify shapes using **Union**, **Difference**, and **Intersection** operations, as well as horizontal/vertical flipping, rotation, corner radius adjustments, and aspect-ratio locking.
- **Project Management:** Save and load your workspace projects, complete with full Undo/Redo history and automatic crash/autosave recovery.

![1](Docs/1.png)

### Image-to-Vector & Edge Detection Engine

Convert raster images (`.png`, `.jpg`, `.jpeg`, `.bmp`, `.webp`) into plotter-ready vector paths using OpenCV (`OpenCvSharp`) with **12 distinct detection and artistic vectorization methods**:

- **Edge & Threshold Detection:** Canny (with automatic Otsu threshold selection), Sobel gradient magnitude, Adaptive Mean, Adaptive Gaussian, Otsu global thresholding, and Difference of Gaussians (DoG).
- **Artistic & Generative Vectorization:** Tonal Contours, Cross-Hatching, Wavy Lines, AM Spiral, Voronoi TSP Art (single continuous path), and Voronoi Stipples.
- **Preprocessing & Centerline Tracing:** Local contrast enhancement (CLAHE), bilateral denoising, Gaussian blur, morphological centerline skeletonization (thinning thick strokes to single lines), endpoint joining, path smoothing, Ramer-Douglas-Peucker simplification, and nearest-neighbor path ordering.

![4](Docs/4.png)

### Rich Fill Algorithms

Turn solid shapes into intricate plotter-friendly patterns with 13 customizable fill modes (adjustable spacing, pen width, angle, and ring count):

- **Standard:** Scanline, Crosshatch, Concentric, Inset
- **Geometric & Artistic:** Triangles, Wave, Zigzag, Dots, Stipple, Honeycomb, Spiral, Radial, and Hilbert curves
- **Outline Control:** Independently toggle shape outlines on or off.

![3](Docs/3.png)

### G-Code Generation & Visual Simulator

- **One-Click Toolpath Generation:** Convert your canvas design into clean G-code with customizable draw speeds, travel speeds, and pen-up/pen-down commands.
- **Statistics & Analytics:** View detailed breakdowns of your plot, including draw vs. travel distance ratios and estimated runtime.
- **Interactive Playback & Preview:**
  - Color-coded syntax view of the generated G-code.
  - Step-by-step scrubber, Play/Pause controls, and live pen position indicator.
  - Toggle visibility for draw paths, travel paths, and the virtual pen head.

### Direct Machine Control (GRBL / Serial)

- **Bed & Origin Setup:** Configure custom bed dimensions (in mm) and select from all four machine origin corners (Top-Left, Top-Right, Bottom-Left, Bottom-Right).
- **Serial Connection:** Auto-detect COM ports and connect with configurable baud rates.
- **Manual Jogging & Calibration:** Directional X/Y jogging, customizable step sizes and feed rates, Homing (`$H`), Unlocking (`$X`), Set Work Zero, Go to Zero, and manual Pen Up/Down triggers.
- **Live Streaming & Console:** Stream G-code directly to your plotter with progress tracking, Pause/Resume/Stop controls, and an interactive serial console for sending raw commands.

![2](Docs/2.png)


## Tech Stack

- **Framework:** .NET / WPF (Windows Presentation Foundation)
- **2D Graphics Engine:** [SkiaSharp](https://github.com/mono/SkiaSharp) (`SkiaSharp.Views.WPF`)
- **Computer Vision:** [OpenCvSharp](https://github.com/shimat/opencvsharp) (`OpenCvSharp4.WpfExtensions`)
- **UI & Theming:** [MaterialDesignInXamlToolkit](https://github.com/MaterialDesignInXAML/MaterialDesignInXamlToolkit) (Dark/Light theme support with DeepPurple & Amber accents) & [Dark.Net](https://github.com/SuRGeoNix/Dark.Net)
- **Dialogs & DI:** `FluentDialogs` & `Microsoft.Extensions.DependencyInjection`

## Getting Started

### Prerequisites

- **OS:** Windows 10 or Windows 11
- **SDK:** [.NET 8.0 SDK](https://dotnet.microsoft.com/download) (or compatible .NET Windows Desktop Runtime)
- **IDE:** Visual Studio 2022 (with the *.NET desktop development* workload installed)

### Installation & Build

1. **Clone the repository:**
   ```bash
   git clone https://github.com/yourusername/PlotterTool.git
   cd PlotterTool
   ```

2. **Restore NuGet packages:**
   ```bash
   dotnet restore
   ```

3. **Build and run the application:**
   ```bash
   dotnet run
   ```
   *(Alternatively, open `PlotterTool.sln` in Visual Studio and press `F5`.)*

## Keyboard Shortcuts

| Shortcut | Action |
| :--- | :--- |
| `Ctrl + N` | New Project |
| `Ctrl + O` | Open Project |
| `Ctrl + S` | Save Project |
| `Ctrl + Z` | Undo |
| `Ctrl + Y` | Redo |
| `Delete` | Delete selected shape(s) |

*(Additional modifier key hints are dynamically displayed in the bottom status bar while interacting with the canvas.)*

## Roadmap & Planned Features

### File Formats & Import/Export
- [ ] **SVG Support:** Import and export standard `.svg` vector files.
- [ ] **DXF Support:** Import `.dxf` CAD drawings for technical plotting.
- [ ] **G-Code Import:** Load external `.gcode` or `.nc` files directly into the previewer and machine sender.

### Vector Editing & Geometry
- [ ] **Single-Line Fonts:** Native support for Hershey/stick fonts to draw text in a single pass without double outlines.
- [ ] **Node / Path Editing:** Pen/Bezier tool and vertex editing to draw and tweak custom freehand curves and polygons.
- [ ] **Alignment & Distribution Tools:** Align objects relative to each other or the bed (Left, Center, Right, Top, Middle, Bottom) and distribute spacing evenly.
- [ ] **Array & Grid Cloner:** Duplicate shapes in rectangular or circular patterns with configurable row/column offsets.
- [ ] **Boolean & Fill Bug Fixes:** Resolve `Difference` operations with inner circles and fix concentric fill generation on shapes containing rounded-rectangle cutouts.

### Workspace, Layers & Machine Control
- [ ] **Layers & Multi-Pen Workflow:** Layer management panel (hide, lock, reorder, assign colors) with automatic `M0` pause insertion for multi-pen swaps.
- [ ] **Dry-Run / Bounding Box Frame:** Trace the outer bounds of the design with the pen raised to verify paper placement before plotting.
- [ ] **Machine Profiles:** Save and switch between presets for different plotters (bed size, feed rates, origin, pen commands).
- [ ] **UI Scaling & Code Refactoring:** Add adjustable UI scaling options and modularize the codebase into cleaner, well-documented services.

## Contributing

Contributions, bug reports, and feature requests are welcome! Feel free to check the [issues page](https://github.com/yourusername/PlotterTool/issues) or submit a pull request.

## License
This project is licensed under the MIT License - see the [LICENSE](LICENSE.md) file for details