# PipePolygon

**Polygonal pipes and custom profile sweeps for Rhino**

PipePolygon extends Rhino's native Pipe functionality by allowing users to create regular polygonal pipes along straight, curved and angular rail curves.

Designed for architectural modeling, structural design, fabrication and geometric exploration, PipePolygon provides interactive control over polygon profiles, cross-sectional dimensions, tapering, rotation and twist.

Using Rhino's native sweep geometry engine, PipePolygon generates continuous NURBS surfaces along smooth curves and mitered connections at sharp changes in rail direction.

## Features

- Regular polygon profiles with 3 to 128 sides
- Independent start and end dimensions
- Uniform and tapered cross-sections
- Zero-sized endpoints for pointed geometry
- Adjustable profile rotation
- Adjustable longitudinal twist
- Straight, curved and angular rail support
- Continuous NURBS sweep geometry
- Mitered joints at sharp rail corners
- Optional planar end caps
- Multiple rail selection
- Adjustable cross-section resolution
- Interactive viewport preview
- Reversible rail direction
- Color-coded start and end indicators
- Preservation of original rail curves
- Single-step Undo
- Object metadata containing generation parameters

## Installation

1. Open Rhino.
2. Run the `PackageManager` command.
3. Search for `PipePolygon`.
4. Install the latest available version.
5. Restart Rhino if required.
6. Run `PipePolygon` from the command line.

## Getting Started

1. Create one or more open rail curves.
2. Run `PipePolygon`.
3. Select the desired rail curves.
4. Specify the number of polygon sides.
5. Enter the starting cross-sectional size.
6. Enter the ending cross-sectional size.
7. Specify the initial profile rotation.
8. Specify any additional longitudinal twist.
9. Review the interactive geometry preview.
10. Adjust parameters or reverse the rail direction as necessary.
11. Press Enter to create the geometry.

Press Escape at any stage to cancel the operation.

## Command Options

### Sides

Defines the number of sides in the regular polygon profile.

Supported values range from 3 to 128.

| Sides | Profile |
|---|---|
| 3 | Triangle |
| 4 | Square |
| 5 | Pentagon |
| 6 | Hexagon |
| 8 | Octagon |
| 12 | Dodecagon |
| 128 | Near-circular polygon |

### StartSize

Defines the cross-sectional size at the beginning of the rail.

A value of zero creates a pointed starting endpoint.

### EndSize

Defines the cross-sectional size at the end of the rail.

A value of zero creates a pointed ending endpoint.

Matching start and end sizes produce a uniform pipe. Different values produce tapered geometry.

Both endpoint sizes cannot be zero simultaneously.

## Understanding Polygon Size

Unlike Rhino's native circular Pipe command, PipePolygon defines cross-sectional size as twice the polygon's apothem, rather than its radius or circumradius.

This provides intuitive dimensional control, particularly for architectural and structural applications.

For example, a four-sided polygon with a size of 12 units creates a square measuring 12 × 12 units.

The polygon circumradius is calculated using the following relationship:

**Circumradius = Size / [2 × cos(π / Number of Sides)]**

For polygons with an even number of sides, the specified size corresponds to the distance between opposing parallel faces.

### Rotation

Rotates the polygon profile around the rail's initial tangent direction.

Rotation is specified in degrees.

The default rotation of zero degrees establishes a flat bottom edge for horizontally oriented rails.

Examples:

- 0° — Standard profile orientation
- 45° — Diamond-oriented square profile
- 90° — Quarter-turn rotation
- 180° — Half-turn rotation

### Twist

Applies additional rotation progressively along the length of the rail.

Twist is specified in degrees.

Examples:

- 0° — No additional twist
- 90° — Quarter-turn twist
- 180° — Half-turn twist
- 360° — Full-turn twist
- 720° — Two complete rotations

Negative values reverse the direction of the twist.

Rotation establishes the starting profile orientation, while Twist defines the additional rotation between the beginning and end of the rail.

### Sections

Controls the number of intermediate guiding cross-sections used when constructing twisted sweep geometry.

| Setting | Value |
|---|---|
| Default | 32 |
| Minimum | 4 |
| Maximum | 500 |

Higher values provide additional profile guidance for complex twisted geometry but may increase calculation time.

Uniform, untwisted pipes require fewer guiding profiles.

Intermediate guiding profiles do not represent physical joints or intentionally segmented surfaces.

### Cap

Controls whether the pipe's open planar endpoints are capped.

- Yes — Attempts to create a closed solid polysurface.
- No — Creates uncapped sweep geometry.

Pointed endpoints do not require separate planar caps.

### Flip

Reverses the direction of the rail during the interactive preview.

This exchanges the starting and ending locations and changes the direction in which taper and twist are applied.

Flip may be used repeatedly without modifying the original rail curve.

## Interactive Preview

PipePolygon displays the proposed geometry before adding it to the Rhino document.

The preview includes:

- Shaded polygonal sweep geometry
- Visible Brep edges
- Green START indicator
- Red END indicator
- Interactive parameter adjustment
- Rail direction reversal

The preview updates when command parameters are changed.

Press Enter to commit the displayed geometry.

Press Escape to cancel without creating geometry.

## Supported Rail Geometry

PipePolygon is designed to support a variety of open rail curves.

| Rail Type | Geometry Behavior |
|---|---|
| Straight line | Straight polygonal sweep |
| Arc | Continuous curved sweep |
| Smooth NURBS curve | Continuous freeform sweep |
| S-curve | Smooth contour-following geometry |
| Polyline | Mitered angular connections |
| Joined lines | Mitered connections at sharp corners |
| Joined lines and arcs | Sweeps respecting rail continuity |
| Open helix | Freeform polygonal sweep |

Sharp corners are identified through tangent discontinuities. Smooth curves do not receive intentionally introduced transverse miter joints.

## Geometry Construction

PipePolygon uses Rhino's native Sweep1 geometry functionality through RhinoCommon.

The geometry engine:

1. Evaluates the selected rail curve.
2. Establishes perpendicular profile frames.
3. Calculates the regular polygon cross-section.
4. Applies the specified profile rotation.
5. Generates tapered or twisted guiding profiles when necessary.
6. Performs a native freeform sweep.
7. Applies trimmed miters at genuine rail corners.
8. Joins the resulting sweep geometry.
9. Caps planar endpoints when requested.
10. Validates the resulting Brep.

Unlike segmented lofting methods, PipePolygon uses the actual rail curve to guide continuous surface construction.

The command does not intentionally substitute faceted geometry when a smooth sweep fails.

## Example Applications

### Architectural Modeling

- Columns
- Beams
- Structural framing
- Architectural railings
- Polygonal handrails
- Decorative profiles
- Canopies
- Facade elements
- Geometric ornamentation

### Structural Modeling

- Square-section members
- Hexagonal members
- Tapered supports
- Polygonal trusses
- Angled structural members
- Conceptual framing systems

### Computational Design

- Twisted forms
- Variable cross-sections
- Helical geometry
- Parametric design studies
- Repetitive geometric systems
- Complex spatial profiles

### Fabrication

- Custom extrusion concepts
- Folded profile studies
- Polygonal surface development
- Geometric prototypes
- Fabrication geometry preparation

## Example Parameters

| Geometry | Sides | StartSize | EndSize | Rotation | Twist |
|---|---:|---:|---:|---:|---:|
| Square beam | 4 | 6 | 6 | 0° | 0° |
| Triangular column | 3 | 12 | 12 | 0° | 0° |
| Tapered column | 4 | 24 | 12 | 0° | 0° |
| Hexagonal pipe | 6 | 8 | 8 | 0° | 0° |
| Diamond profile | 4 | 12 | 12 | 45° | 0° |
| Twisted column | 4 | 12 | 12 | 0° | 180° |
| Pointed polygon | 6 | 12 | 0 | 0° | 0° |
| Twisted taper | 5 | 24 | 6 | 0° | 360° |

All dimensions are expressed in the active Rhino document's model units.

## Multiple Rail Selection

PipePolygon supports selecting multiple rail curves within a single command execution.

The same polygon parameters are applied independently to each selected rail.

This is particularly useful for generating repetitive structural members, framing systems and architectural components.

Each rail is processed independently, and the original rail geometry is preserved.

If an individual rail cannot generate valid sweep geometry, PipePolygon reports the failure.

## Object Metadata

Generated objects include custom user text recording their construction parameters.

Stored properties include:

- Number of polygon sides
- Starting size
- Ending size
- Profile rotation
- Longitudinal twist
- Section resolution
- Cap setting
- Flipped direction
- Geometry engine

These properties can be inspected through Rhino's object user text functionality.

The metadata provides a record of the original generation parameters but does not establish a live parametric relationship with the rail curve.

## Toolbar Macro

The following macro may be assigned to a custom Rhino toolbar button, keyboard shortcut or command alias:

`! _PipePolygon`

## Troubleshooting

### Sweep Geometry Cannot Be Created

Possible causes include:

- Cross-sectional dimensions that are too large relative to the rail curvature.
- Extremely sharp corners.
- Short rail segments.
- Near-180-degree direction reversals.
- Excessive twist.
- Invalid or disconnected rail geometry.
- Self-intersecting sweep surfaces.

Try reducing the polygon size, decreasing the twist, increasing the guiding section resolution or simplifying the rail.

### Geometry Cannot Be Capped

The sweep may contain invalid boundaries, self-intersections or edges that cannot be joined within the document tolerance.

Try disabling Cap to inspect the uncapped geometry before adjusting the input parameters.

### Unexpected Profile Orientation

Use Rotation to adjust the initial polygon orientation.

Use Flip to reverse the rail direction.

Use Twist to control the additional longitudinal rotation.

### Unsuccessful Geometry Preview

Adjust the command parameters before confirming the operation.

PipePolygon does not intentionally commit invalid sweep geometry.

## Limitations

- Closed rail curves are not currently supported.
- Profiles are limited to regular polygons.
- Independent horizontal and vertical profile dimensions are not currently supported.
- Both endpoint sizes cannot be zero.
- Extremely acute corners may generate excessive miters.
- Oversized profiles may self-intersect along tight curves.
- Large amounts of twist may produce invalid geometry.
- Native sweep results may contain multiple NURBS surface patches.
- Successful solid creation depends on the rail geometry and document tolerance.
- PipePolygon creates solid or open-surface sweeps, not hollow pipes with a specified wall thickness.
- Generated objects do not automatically update when their original rail curves are modified.

## Compatibility

Designed for:

- Rhino 8
- Rhino 9
- RhinoCommon
- Rhino ScriptEditor
- Rhino Package Manager

The geometry engine uses RhinoCommon sweep functionality available in Rhino 8 and later.

## Development History

### Initial Implementation

- Regular polygon cross-sections.
- Independent start and end sizes.
- Rotation and twist.
- Interactive viewport preview.
- Multiple rail support.
- Rail direction reversal.

### Mitered Geometry Development

- Added sharp corner detection.
- Introduced shared miter profiles.
- Improved support for angular and joined rail curves.

### Native Sweep Geometry

- Replaced independent face lofting with Rhino's native sweep engine.
- Removed segmented surface fallback geometry.
- Improved continuous surface construction along smooth curves.
- Introduced native trimmed miter behavior at sharp rail corners.
- Improved preview display using actual Brep edges.

## Development

PipePolygon was developed to expand Rhino's native pipe modeling capabilities by providing direct control over regular polygonal cross-sections.

Its objective is to simplify the construction of architectural, structural and experimental geometry without requiring users to manually create, orient and sweep individual polygon profiles.

## Disclaimer

PipePolygon is an independently developed Rhino utility and is not affiliated with McNeel.

Generated geometry should be inspected and validated before use in fabrication, engineering or construction applications. PipePolygon is a geometric modeling tool and does not perform structural analysis or engineering calculations.

Save your Rhino document before using new or experimental features.
