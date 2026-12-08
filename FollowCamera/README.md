# FollowCamera

**Camera-facing architectural entourage for Rhino**

FollowCamera brings SketchUp-style camera-facing components to Rhino, automatically orienting upright 2D block instances toward the active viewport camera while preserving their insertion points, elevations and scale.

Designed specifically for architectural visualization and documentation, FollowCamera simplifies the integration of 2D people, vegetation, furniture and other entourage into 3D models.

Unlike display-only billboarding tools, FollowCamera transforms actual Rhino model geometry, allowing entourage to participate in hidden-line removal and geometric occlusion when generating architectural drawings.

## Features

- Perspective and parallel projection support
- Model viewport and layout detail compatibility
- Continuous live camera tracking
- Immediate camera alignment
- Interactive rotation preview
- Rotation constrained to the World Z axis
- Layer-based and individual block selection
- Optional sublayer inclusion
- Adjustable rotation offsets
- Reversible facing direction
- Persistent document-specific settings
- Original orientation restoration
- Preservation of block definitions, insertion points and scale
- Make2D and Marek2D workflow compatibility

## Installation

1. Open Rhino.
2. Run the `PackageManager` command.
3. Search for `FollowCamera`.
4. Install the latest version.
5. Restart Rhino if required.
6. Run `FollowCamera` from the command line.

## Preparing Your Blocks

FollowCamera uses standard Rhino block instances.

For best results, prepare your 2D geometry using the following coordinate convention:

| Property | Orientation |
|---|---|
| Drawing plane | World XZ |
| Vertical direction | Positive Z |
| Front-facing direction | Negative Y |
| Insertion point | Bottom center or desired pivot |
| Default instance layer | Entourage |

Blocks may contain curves, planar surfaces, hatches and other compatible geometry.

For architectural hidden-line drawings, a combination of detailed curves and planar silhouette surfaces is recommended. The planar surface acts as an occlusion mask, concealing geometry behind the entourage while allowing foreground objects to obscure the entourage itself.

### Recommended Block Creation Workflow

1. Import or draw your 2D entourage.
2. Use `CurveBoolean` to identify its outer silhouette.
3. Use `PlanarSrf` to create a planar silhouette surface.
4. Combine the silhouette surface with the original detailed linework.
5. Orient the geometry vertically in the World XZ plane.
6. Create a block using the `Block` command.
7. Define the insertion point at the desired rotation axis.
8. Place block instances on the designated entourage layer.

Coplanar linework and silhouette surfaces are recommended. A small surface offset behind the linework may be used if necessary.

## Layer Organization

By default, FollowCamera targets the `Entourage` layer and its sublayers.

An example layer structure:

```text
Entourage
    People
    Vegetation
    Furniture
    Vehicles
    Animals

Entourage_Geometry
    Linework
    Occlusion_Surfaces
    Hatches
```

Only the placed block instances need to be assigned to the designated entourage layer. Geometry contained within block definitions may be assigned to separate layers.

## Command Options

Run `FollowCamera` to access the following operating modes.

### Quick

Immediately aligns all eligible blocks on the designated entourage layer toward the active viewport camera.

Quick is the default operation.

### Manual

Provides layer-based or individual block selection with an interactive preview before committing rotations.

Available options include:

- Layer
- SelectBlocks
- PickLayer
- Offset
- Flip
- RefreshCamera
- ShowNormals

Press Enter to apply the preview or Escape to cancel.

### Live

Enables automatic camera tracking. Entourage blocks update their orientations as the active viewport camera changes.

Live tracking supports perspective and parallel projections, including active layout detail viewports.

Tracking pauses during other Rhino commands and stops when the active document changes.

### Lock

Disables live camera tracking while preserving the current block orientations.

This does not lock Rhino objects or layers.

Use Lock before generating final architectural drawings or performing Undo operations.

### Reset

Restores the original heading recorded when each block was first processed by FollowCamera.

The current insertion point, elevation and scale are preserved.

### Settings

Configures document-specific preferences:

- Target entourage layer
- Include sublayers
- Rotation offset
- Flip orientation

Settings are stored within the Rhino document and persist when the file is saved and reopened.

Live tracking must be enabled separately for each Rhino session.

## Camera Behavior

### Perspective Projection

Each block independently rotates toward the horizontal position of the camera.

Blocks at different locations may have different orientations.

### Parallel Projection

All blocks align with the horizontal viewing direction of the camera, resulting in parallel orientations.

This is useful for elevations, axonometric drawings and other orthographic projections.

### Vertical Constraint

All rotations occur around World Z through each block's insertion point. Blocks remain upright regardless of camera elevation.

## Architectural Drawing Workflow

FollowCamera is particularly useful when generating architectural perspectives, elevations, axonometrics and section perspectives.

Recommended workflow:

1. Place entourage blocks throughout the 3D model.
2. Establish a model viewport or layout detail.
3. Enable FollowCamera Live to compose the view.
4. Adjust the camera and composition.
5. Use FollowCamera Lock to preserve the final orientations.
6. Run Make2D or Marek2D.
7. Finalize line weights and drawing presentation.

Marek2D is recommended based on initial testing, as it produced cleaner silhouette intersections and fewer unwanted short curve fragments than Rhino's native Make2D.

## Toolbar Macros

The following macros can be assigned to custom Rhino toolbar buttons or keyboard shortcuts.

**Quick Alignment**

```text
! _FollowCamera _Quick
```

**Manual Alignment**

```text
! _FollowCamera _Manual
```

**Live Tracking**

```text
! _FollowCamera _Live
```

**Lock Tracking**

```text
! _FollowCamera _Lock
```

**Reset Orientation**

```text
! _FollowCamera _Reset
```

**Settings**

```text
! _FollowCamera _Settings
```

## Limitations

- Block definitions must follow the upright World XZ orientation convention.
- Tilted or inverted block instances are not supported.
- Loose geometry and grouped objects are not currently supported.
- True top and bottom parallel views do not provide a valid horizontal facing direction.
- Actual block geometry can face only one viewport camera at a time.
- Live tracking updates depend on Rhino's application idle-event frequency.
- Individual live rotations are not recorded as separate Undo operations.
- Transformations may change Rhino object IDs.
- Hidden-line output quality depends on the geometry and drawing engine used.

## Compatibility

Designed for:

- Rhino 8
- Rhino 9
- Perspective and parallel viewports
- Layout detail viewports
- Make2D
- Marek2D

## Version History

### Version 1.1.0

- Added Quick alignment mode.
- Added continuous Live camera tracking.
- Added Lock mode.
- Added persistent document-specific settings.
- Improved command organization.
- Added automatic active viewport detection during live tracking.

### Version 1.0.2

- Corrected preview confirmation and geometry transformation behavior.
- Validated perspective and parallel camera alignment.
- Tested planar silhouette occlusion and Marek2D workflows.

### Version 1.0.1

- Corrected RhinoCommon block eligibility property.

### Version 1.0.0

- Initial FollowCamera implementation.

## Development

FollowCamera was developed to reduce repetitive entourage placement, manual clipping and post-production cleanup in architectural drawings.

Its objective is to integrate 2D architectural representation directly into the 3D modeling environment, allowing spatial relationships and geometric occlusion to inform the final drawing.

## Disclaimer

FollowCamera is an independently developed Rhino utility and is not affiliated with McNeel, SketchUp, Dimensions.com or Marek2D.

Save your Rhino document before using new or experimental features. Live camera tracking modifies actual model geometry. Review and test the plug-in in a non-critical project before incorporating it into production workflows.
