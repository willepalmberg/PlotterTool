# Plan to Fix Three Critical Issues

## Issue 1: G-code from Text - Improper Arcs

### Root Cause Analysis
**File: `Source/Modules/MainWindow/MainWindow.GCode.cs`**

1. **Bug in `GetOutline` for text (lines 554-574)**:
   ```csharp
   var textPath = font.GetTextPath(s.Text ?? "New text");
   // ...
   using (var path = new SKPath())
   {
       path.AddPath(textPath, offsetX, offsetY);
       var points = s.ToSKPoints();  // BUG: Gets control points, NOT text path!
       pts.AddRange(points);
   }
   ```
   The code creates the text path correctly but then discards it and uses `s.ToSKPoints()` which returns the raw control points of the shape object, not the glyph outlines.

2. **`FitArcsToPolyline` algorithm limitations (lines 207-295)**:
   - Text glyphs contain cubic Bezier curves that don't fit well to circular arcs
   - The algorithm tries to fit longest circular arcs but text curves are not circular
   - This produces many small line segments instead of proper arcs, or incorrect arc fitting

3. **G-code arc direction handling (MainWindow.GcodeAsync.cs lines 277-299)**:
   - The `invertArcDir` logic based on coordinate system flips might be incorrect for text paths
   - The `Clockwise` property in `ToolpathSegment` is in world space (Y-down), but G-code expects specific orientation

### Fix Plan

#### 1.1 Fix Text Outline Generation (High Priority)
**File: `MainWindow.GCode.cs`, method `GetOutline`**

Replace the text handling block (lines 554-574) with proper text path flattening:
```csharp
case "text":
{
    var font = new SKFont(SKTypeface.FromFamilyName(s.FontFamily), s.FontSize);
    var textPath = font.GetTextPath(s.Text ?? "New text");
    var bounds = new SKRect();
    textPath.GetBounds(out bounds);
    var offsetX = r.MidX - bounds.MidX;
    var offsetY = r.MidY - bounds.MidY;

    using (var path = new SKPath())
    {
        path.AddPath(textPath, offsetX, offsetY);
        // Properly flatten the text path to points
        using var it = path.CreateRawIterator();
        var pts = new SKPoint[4];
        SKPathVerb verb;
        var first = true;
        SKPoint startPt = default;
        
        while ((verb = it.Next(pts)) != SKPathVerb.Done)
        {
            switch (verb)
            {
                case SKPathVerb.Move:
                    if (!first) pts.Add(startPt); // Close previous contour
                    startPt = pts[0];
                    pts.Add(pts[0]);
                    first = false;
                    break;
                case SKPathVerb.Line:
                case SKPathVerb.Quad:
                case SKPathVerb.Cubic:
                case SKPathVerb.Conic:
                    // Flatten curves with adaptive step count
                    FlattenCurveToPoints(pts, verb, it.ConicWeight(), pts);
                    break;
                case SKPathVerb.Close:
                    pts.Add(startPt);
                    break;
            }
        }
    }
    break;
}
```
Add a helper method `FlattenCurveToPoints` that properly flattens Bezier curves to line segments.

#### 1.2 Improve Arc Fitting for Text (Medium Priority)
**File: `MainWindow.GCode.cs`, method `FitArcsToPolyline`**

Options:
- **Option A**: Skip arc fitting for text contours entirely, output as G01 lines (simpler, reliable)
- **Option B**: Use a more sophisticated curve-to-arc conversion that handles Bezier curves
- **Option C**: Add a flag to detect text paths and use different tolerance

**Recommendation**: Option A for immediate fix - text outlines are complex curves that don't benefit from G02/G03 arcs. Most G-code visualizers handle dense G01 lines fine.

#### 1.3 Fix Arc Direction in G-code Output (Medium Priority)
**File: `MainWindow.GcodeAsync.cs`, method `BuildGcode`**

The coordinate system transformation needs careful review:
- World space: Y-down (SkiaSharp)
- Machine space: depends on origin setting
- G02/G03: Clockwise/Counter-clockwise in machine XY plane

Current logic at line 245: `bool invertArcDir = flipX == flipY;`
This might be incorrect. Need to verify with test cases.

**Fix**: Add unit tests for arc direction with different origin settings, then correct the logic.

---

## Issue 2: Round Rect Holes - Wrong Arcs in Concentric Fill

### Root Cause Analysis
**File: `Modules/Shapes/ShapeFill.cs`**

1. **`GetWorldContours` for roundrect (lines 97-110)**:
   - Uses 8-segment polygon approximation per corner
   - This is fine for scanline fill but loses true arc information
   - When used with concentric fill, the polygon approximation causes artifacts

2. **`GenerateConcentric` erosion (lines 236-277)**:
   - Uses `ErodePath` which does `source.Op(band, SKPathOp.Difference)`
   - The `band` is created by stroking the path with `StrokeJoin.Round`
   - For shapes with holes, the winding order of inner contours (holes) is critical
   - EvenOdd fill type should handle this, but the erosion operation might flip winding

3. **`ExtractClosedPolys` (lines 316-417)**:
   - Iterates raw path verbs and builds polygons
   - Does not explicitly handle contour winding order (CW vs CCW)
   - For concentric fill, inner rings should have opposite winding to outer

### Fix Plan

#### 2.1 Use True Arcs for RoundRect in Concentric Fill (High Priority)
**File: `ShapeFill.cs`, method `GetWorldContours`**

Instead of polygon approximation, build an `SKPath` with true arcs for roundrect:
```csharp
case "roundrect":
    var rad = Math.Min(s.Radius, Math.Min(r.Width, r.Height) / 2f);
    using var path = new SKPath();
    path.AddRoundRect(r, rad, rad);
    // Apply rotation matrix
    if (s.Rotation != 0f)
        path.Transform(SKMatrix.CreateRotationDegrees(s.Rotation, r.MidX, r.MidY));
    // Extract contours from path with proper winding
    return ExtractContoursFromPath(path);
```

#### 2.2 Fix Concentric Fill Winding Order (High Priority)
**File: `ShapeFill.cs`, method `GenerateConcentric` and `ExtractClosedPolys`**

The erosion operation creates paths where hole contours might have wrong winding. Need to:
1. After each erosion, explicitly separate outer contours (CCW) from hole contours (CW)
2. Ensure `ExtractClosedPolys` returns contours with correct winding for EvenOdd fill
3. For concentric rings, alternate winding direction appropriately

#### 2.3 Fix "Full Circles in Opposite Direction" (High Priority)
This symptom suggests the erosion is creating 360° arcs where it shouldn't. The issue is likely in `ErodePath`:
- When stroking a small hole with large stroke width, the stroke can create a full circle
- The `Difference` operation then creates artifacts

**Fix**: Add minimum size check before erosion - skip erosion for contours smaller than `2 * distance`.

---

## Issue 3: Boolean Difference - Circles & Repeated Operations

### Root Cause Analysis
**File: `Source/Modules/MainWindow/MainWindow.Shapes.cs`**

1. **`BuildOpPath` simplification loses circle info (lines 472-490)**:
   - Calls `SimplifyPolyline` with tolerance 0.05f on all contours
   - Circles from `ToSKPath()` become polylines, losing true arc representation
   - `SKPathOp.Difference` works better with true curves

2. **`SubtractAll` logic (lines 462-470)**:
   ```csharp
   var rest = ReduceBalanced(input.Skip(1).ToList(), SKPathOp.Union);
   return input[0].Op(rest, SKPathOp.Difference);
   ```
   - Unions all but first, then subtracts from first
   - If union creates self-intersections, Difference fails

3. **Error on second difference**:
   - First difference might produce invalid paths (self-intersecting, empty, or with degenerate segments)
   - These invalid paths then cause exceptions in subsequent operations
   - No validation/cleanup of boolean result before reuse

### Fix Plan

#### 3.1 Preserve True Curves in Boolean Operations (High Priority)
**File: `MainWindow.Shapes.cs`, method `BuildOpPath`**

Don't simplify circles/ellipses to polylines:
```csharp
static SKPath BuildOpPath(ShapeObject s, float tolerance)
{
    if (!s.isPath) return s.ToSKPath(); // Already has true curves!
    
    // For paths, only simplify if they're actually polylines
    // Check if path contains curves before simplifying
    using var builder = new SKPathBuilder();
    bool hasCurves = false;
    foreach (var c in s.ToSKContours())
    {
        // Check if contour has curves (more than just lines)
        // For now, skip simplification for paths that might have curves
        builder.AddPoly(c, true); // Keep as polyline for now
    }
    var path = builder.Detach();
    if (s.Rotation != 0f) { /* apply rotation */ }
    return path;
}
```

#### 3.2 Add Result Validation & Cleanup (High Priority)
**File: `MainWindow.Shapes.cs`, method `BooleanOperation`**

After `Flatten(result)`, validate and clean contours:
```csharp
contours = await Task.Run(() => {
    // ... existing code ...
    var flat = Flatten(result);
    // NEW: Clean up contours
    return CleanContours(flat);
});
```

Add `CleanContours` method that:
- Removes degenerate contours (area < epsilon)
- Removes self-intersections (using `SKPath.Simplify()`)
- Ensures valid winding order
- Merges overlapping contours

#### 3.3 Fix Circle Handling in Difference (Medium Priority)
**File: `MainWindow.Shapes.cs` and `PlotShape.cs`**

When a `ShapeObject` with `Shape == "circle"` is used in boolean ops:
- `ToSKPath()` correctly creates an oval via `AddOval`
- But `BuildOpPath` for paths simplifies it away
- Need special handling: detect circle shape and preserve as true ellipse

#### 3.4 Add Error Recovery for Repeated Operations (Medium Priority)
Wrap boolean operations in try-catch with more specific handling:
- Catch `SEHException` from SkiaSharp native code
- Validate input paths before operation
- Provide user feedback on why operation failed

---

## Implementation Order

### Phase 1: Critical Fixes (Do First)
1. **Fix text outline generation** (Issue 1.1) - Blocks text-to-G-code entirely
2. **Fix concentric fill winding** (Issue 2.2) - Causes wrong output for common use case
3. **Add boolean result validation** (Issue 3.2) - Prevents crashes on repeated ops

### Phase 2: Quality Improvements
4. **Fix roundrect true arcs in fill** (Issue 2.1)
5. **Preserve curves in boolean ops** (Issue 3.1)
6. **Fix arc direction in G-code** (Issue 1.3)

### Phase 3: Polish
7. **Improve arc fitting for text** (Issue 1.2) - Optional, G01 lines work fine
8. **Fix full circle artifacts** (Issue 2.3)
9. **Better error handling for boolean** (Issue 3.4)

---

## Testing Strategy

For each fix, create test cases:
1. **Text to G-code**: Simple text "ABC", verify G-code loads in multiple visualizers
2. **Roundrect hole + concentric**: Square with roundrect hole, concentric fill, verify no full circles
3. **Boolean difference**: Circle subtracted from rectangle, then difference again with another shape
4. **Arc direction**: Generate G-code with arcs, verify G02/G03 direction in different origin modes

---

## Files to Modify

| Issue | File | Methods |
|-------|------|---------|
| 1.1 | `MainWindow.GCode.cs` | `GetOutline` (text case) |
| 1.2 | `MainWindow.GCode.cs` | `FitArcsToPolyline` or `GetShapeToolpaths` |
| 1.3 | `MainWindow.GcodeAsync.cs` | `BuildGcode` |
| 2.1 | `ShapeFill.cs` | `GetWorldContours` |
| 2.2 | `ShapeFill.cs` | `GenerateConcentric`, `ExtractClosedPolys` |
| 2.3 | `ShapeFill.cs` | `ErodePath` |
| 3.1 | `MainWindow.Shapes.cs` | `BuildOpPath` |
| 3.2 | `MainWindow.Shapes.cs` | `BooleanOperation`, new `CleanContours` |
| 3.3 | `PlotShape.cs` / `MainWindow.Shapes.cs` | Circle detection/preservation |
| 3.4 | `MainWindow.Shapes.cs` | `BooleanOperation` error handling |
| 4.x | `MainWindow.Shapes.cs`, `MainWindow.Input.cs` | New alignment/ordering methods |

---

## Issue 4: Shape Alignment & Ordering Tools (New Feature)

### Feature Request
Add standard editor tools for arranging shapes:
- **Align**: Left, Center, Right, Top, Middle, Bottom
- **Distribute**: Horizontally, Vertically (equal spacing)
- **Order**: Bring to Front, Bring Forward, Send Backward, Send to Back
- **Match Size**: Match Width, Match Height, Match Both

### Implementation Plan

#### 4.1 Core Alignment Logic
**File: `MainWindow.Shapes.cs`** - Add new static methods:

```csharp
public static class ShapeAlignment
{
    public enum AlignMode { Left, Center, Right, Top, Middle, Bottom }
    public enum DistributeMode { Horizontal, Vertical }
    public enum OrderMode { BringToFront, BringForward, SendBackward, SendToBack }
    public enum MatchSizeMode { Width, Height, Both }

    public static void Align(List<ShapeObject> shapes, AlignMode mode)
    public static void Distribute(List<ShapeObject> shapes, DistributeMode mode)
    public static void Order(List<ShapeObject> shapes, OrderMode mode, List<ShapeObject> allShapes)
    public static void MatchSize(List<ShapeObject> shapes, MatchSizeMode mode)
}
```

**Key considerations**:
- Use `SKRect` bounds (includes rotation via `ToSKRect()`)
- For rotated shapes, align by bounding box
- Operate on `selectedSet` (multi-select support)
- Add to undo stack via `CommitState()`

#### 4.2 UI Integration
**File: `MainWindow.Input.cs`** (or new `MainWindow.Arrange.cs`):
- Add click handlers for toolbar/menu buttons
- Keyboard shortcuts (e.g., Ctrl+Shift+Arrow for distribute)
- Enable/disable buttons based on selection count (≥2 for align/distribute)

**File: XAML** (MainWindow.xaml or context menu):
- Add Arrange toolbar/group
- Context menu on canvas right-click: "Arrange → Align/Distribute/Order"

#### 4.3 Selection Bounds Helpers
Add to `MainWindow.Shapes.cs`:
```csharp
static SKRect GetSelectionBounds(IEnumerable<ShapeObject> shapes)
{
    var first = true;
    float minX=0, minY=0, maxX=0, maxY=0;
    foreach (var s in shapes)
    {
        var r = s.ToSKRect();
        if (first) { minX=r.Left; minY=r.Top; maxX=r.Right; maxY=r.Bottom; first=false; }
        else { minX=Math.Min(minX,r.Left); minY=Math.Min(minY,r.Top); maxX=Math.Max(maxX,r.Right); maxY=Math.Max(maxY,r.Bottom); }
    }
    return SKRect.Create(minX, minY, maxX-minX, maxY-minY);
}
```

### Priority
**Phase 2 (Quality)** - After critical bug fixes, before polish. This is a common editor expectation and improves workflow significantly.

### Files to Modify (Additional)

| Feature | File | Methods |
|---------|------|---------|
| 4.1 | `MainWindow.Shapes.cs` | New `ShapeAlignment` class + helpers |
| 4.2 | `MainWindow.Input.cs` or new `MainWindow.Arrange.cs` | Click handlers, shortcuts |
| 4.2 | `MainWindow.xaml` | Toolbar/menu UI |
| 4.3 | `MainWindow.Shapes.cs` | `GetSelectionBounds`, undo integration |