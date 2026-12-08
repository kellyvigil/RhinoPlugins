
// #! csharp

using System;
using System.Collections.Generic;
using System.Drawing;

using Rhino;
using Rhino.Geometry;
using Rhino.Input;
using Rhino.Input.Custom;
using Rhino.DocObjects;
using Rhino.Commands;
using Rhino.Display;

// =====================================================
// PIPE POLYGON
//
// Rhino 8 / Rhino 9
//
// Native Sweep1 geometry engine
//
// Features:
// - Sequential command prompts
// - Interactive command-line options
// - Polygon profiles with 3 to 128 sides
// - Independent start and end sizes
// - Zero-sized pointed endpoints
// - Rotation and twist
// - Continuous curved NURBS surfaces
// - Trimmed miters at genuine rail corners
// - Multiple rail selection
// - Live viewport preview
// - Flip rail direction before committing
// - Start and end markers
// - Single-step undo
//
// No segmented surface fallback.
// =====================================================

PipePolygon.Run(RhinoDoc.ActiveDoc);

public static class PipePolygon
{
    // =================================================
    // COMMAND SETTINGS
    // =================================================

    private static OptionInteger sides =
        new OptionInteger(4, 3, 128);

    private static OptionDouble startSize =
        new OptionDouble(1.0, true, 0.0);

    private static OptionDouble endSize =
        new OptionDouble(1.0, true, 0.0);

    private static OptionDouble rotation =
        new OptionDouble(0.0);

    private static OptionDouble twist =
        new OptionDouble(0.0);

    private static OptionInteger sections =
        new OptionInteger(32, 4, 500);

    private static OptionToggle capEnds =
        new OptionToggle(true, "No", "Yes");

    private static bool endSizeEdited = false;

    // =================================================
    // REGISTER INTERACTIVE OPTIONS
    // =================================================

    private static int AddOptions(GetBaseClass getter)
    {
        getter.AddOptionInteger(
            "Sides", ref sides
        );

        getter.AddOptionDouble(
            "StartSize", ref startSize
        );

        int endIndex = getter.AddOptionDouble(
            "EndSize", ref endSize
        );

        getter.AddOptionDouble(
            "Rotation", ref rotation
        );

        getter.AddOptionDouble(
            "Twist", ref twist
        );

        getter.AddOptionInteger(
            "Sections", ref sections
        );

        getter.AddOptionToggle(
            "Cap", ref capEnds
        );

        return endIndex;
    }

    // =================================================
    // HANDLE INTERACTIVE OPTION CHANGES
    // =================================================

    private static void HandleOption(
        GetBaseClass getter,
        int endIndex)
    {
        if (getter.OptionIndex() == endIndex)
        {
            endSizeEdited = true;
        }

        if (!endSizeEdited)
        {
            endSize.CurrentValue =
                startSize.CurrentValue > 0.0
                ? startSize.CurrentValue
                : 1.0;
        }
    }

    // =================================================
    // SEQUENTIAL INTEGER PROMPT
    // =================================================

    private static bool PromptInteger(
        string prompt,
        OptionInteger setting,
        int minimum,
        int maximum)
    {
        while (true)
        {
            using (var getter = new GetInteger())
            {
                getter.SetCommandPrompt(prompt);

                getter.SetDefaultInteger(
                    setting.CurrentValue
                );

                getter.SetLowerLimit(
                    minimum, false
                );

                getter.SetUpperLimit(
                    maximum, false
                );

                int endIndex = AddOptions(getter);

                GetResult result = getter.Get();

                if (result == GetResult.Option)
                {
                    HandleOption(getter, endIndex);

                    continue;
                }

                if (result == GetResult.Number)
                {
                    setting.CurrentValue =
                        getter.Number();

                    return true;
                }

                return false;
            }
        }
    }

    // =================================================
    // SEQUENTIAL NUMBER PROMPT
    // =================================================

    private static bool PromptNumber(
        string prompt,
        OptionDouble setting,
        bool nonNegative)
    {
        while (true)
        {
            using (var getter = new GetNumber())
            {
                getter.SetCommandPrompt(prompt);

                getter.SetDefaultNumber(
                    setting.CurrentValue
                );

                if (nonNegative)
                {
                    getter.SetLowerLimit(
                        0.0, false
                    );
                }

                int endIndex = AddOptions(getter);

                GetResult result = getter.Get();

                if (result == GetResult.Option)
                {
                    HandleOption(getter, endIndex);

                    continue;
                }

                if (result == GetResult.Number)
                {
                    double value = getter.Number();

                    if (!IsFinite(value))
                    {
                        RhinoApp.WriteLine(
                            "Enter a valid number."
                        );

                        continue;
                    }

                    setting.CurrentValue = value;

                    return true;
                }

                return false;
            }
        }
    }

    // =================================================
    // LIVE PREVIEW DISPLAY
    // =================================================

    private class PolygonPreview : DisplayConduit
    {
        public List<Brep> Geometry =
            new List<Brep>();

        public List<Point3d> StartPoints =
            new List<Point3d>();

        public List<Point3d> EndPoints =
            new List<Point3d>();

        private readonly DisplayMaterial material =
            new DisplayMaterial(
                Color.FromArgb(110, 175, 225)
            );

        protected override void CalculateBoundingBox(
            CalculateBoundingBoxEventArgs e)
        {
            foreach (Brep brep in Geometry)
            {
                e.IncludeBoundingBox(
                    brep.GetBoundingBox(true)
                );
            }
        }

        protected override void PostDrawObjects(
            DrawEventArgs e)
        {
            foreach (Brep brep in Geometry)
            {
                e.Display.DrawBrepShaded(
                    brep,
                    material
                );

                // Draw actual Brep edges rather than
                // additional surface isocurves.

                foreach (BrepEdge edge in brep.Edges)
                {
                    e.Display.DrawCurve(
                        edge,
                        Color.DodgerBlue,
                        1
                    );
                }
            }
        }

        protected override void DrawForeground(
            DrawEventArgs e)
        {
            foreach (Point3d point in StartPoints)
            {
                e.Display.DrawDot(
                    point,
                    "START",
                    Color.ForestGreen,
                    Color.White
                );
            }

            foreach (Point3d point in EndPoints)
            {
                e.Display.DrawDot(
                    point,
                    "END",
                    Color.Firebrick,
                    Color.White
                );
            }
        }

        public void ClearPreview()
        {
            foreach (Brep brep in Geometry)
            {
                if (brep != null)
                    brep.Dispose();
            }

            Geometry.Clear();

            StartPoints.Clear();

            EndPoints.Clear();
        }

        public List<Brep> TakeGeometry()
        {
            var result =
                new List<Brep>(Geometry);

            Geometry.Clear();

            return result;
        }
    }

    // =================================================
    // REVERSE RAIL DIRECTIONS
    // =================================================

    private static bool FlipRails(List<Curve> rails)
    {
        var reversed = new List<Curve>();

        bool success = false;

        try
        {
            foreach (Curve rail in rails)
            {
                Curve copy =
                    rail.DuplicateCurve();

                if (copy == null)
                    return false;

                if (!copy.Reverse())
                {
                    copy.Dispose();

                    return false;
                }

                reversed.Add(copy);
            }

            foreach (Curve rail in rails)
                rail.Dispose();

            rails.Clear();

            rails.AddRange(reversed);

            success = true;

            return true;
        }
        finally
        {
            if (!success)
            {
                foreach (Curve rail in reversed)
                    rail.Dispose();
            }
        }
    }

    // =================================================
    // PREVIEW AND FINAL CONFIRMATION
    // =================================================

    private static List<Brep> PreviewAndConfirm(
        RhinoDoc doc,
        List<Curve> rails,
        out bool flipped)
    {
        flipped = false;

        double tolerance =
            doc.ModelAbsoluteTolerance;

        var preview = new PolygonPreview();

        preview.Enabled = true;

        try
        {
            while (true)
            {
                preview.ClearPreview();

                bool validSizes =
                    startSize.CurrentValue >= 0.0 &&
                    endSize.CurrentValue >= 0.0 &&
                    (
                        startSize.CurrentValue > 0.0 ||
                        endSize.CurrentValue > 0.0
                    );

                int failed = 0;

                // =====================================
                // CREATE PREVIEW GEOMETRY
                // =====================================

                foreach (Curve rail in rails)
                {
                    preview.StartPoints.Add(
                        rail.PointAtStart
                    );

                    preview.EndPoints.Add(
                        rail.PointAtEnd
                    );

                    if (!validSizes)
                        continue;

                    try
                    {
                        Brep result = CreatePipe(
                            rail,
                            sides.CurrentValue,
                            startSize.CurrentValue,
                            endSize.CurrentValue,
                            rotation.CurrentValue,
                            twist.CurrentValue,
                            sections.CurrentValue,
                            capEnds.CurrentValue,
                            tolerance
                        );

                        if (result != null &&
                            result.IsValid)
                        {
                            preview.Geometry.Add(
                                result
                            );
                        }
                        else
                        {
                            if (result != null)
                                result.Dispose();

                            failed++;
                        }
                    }
                    catch (Exception ex)
                    {
                        RhinoApp.WriteLine(
                            "Sweep error: " +
                            ex.Message
                        );

                        failed++;
                    }
                }

                if (failed > 0)
                {
                    RhinoApp.WriteLine(
                        "Unable to preview " +
                        failed +
                        " rail(s)."
                    );
                }

                if (!validSizes)
                {
                    RhinoApp.WriteLine(
                        "At least one endpoint " +
                        "must have a positive size."
                    );
                }

                doc.Views.Redraw();

                // =====================================
                // FINAL INTERACTIVE OPTIONS
                // =====================================

                using (var getter = new GetOption())
                {
                    getter.SetCommandPrompt(
                        "Preview PipePolygon. " +
                        "Adjust settings, Flip, " +
                        "or press Enter to create"
                    );

                    getter.AcceptNothing(true);

                    int endIndex =
                        AddOptions(getter);

                    int flipIndex =
                        getter.AddOption("Flip");

                    GetResult result = getter.Get();

                    // =================================
                    // OPTION CHANGES
                    // =================================

                    if (result == GetResult.Option)
                    {
                        if (getter.OptionIndex() ==
                            flipIndex)
                        {
                            if (FlipRails(rails))
                            {
                                flipped = !flipped;

                                RhinoApp.WriteLine(
                                    flipped
                                    ? "Rail direction flipped."
                                    : "Original direction restored."
                                );
                            }
                            else
                            {
                                RhinoApp.WriteLine(
                                    "Unable to reverse rail."
                                );
                            }

                            continue;
                        }

                        HandleOption(
                            getter,
                            endIndex
                        );

                        continue;
                    }

                    // =================================
                    // ENTER: COMMIT
                    // =================================

                    if (result == GetResult.Nothing)
                    {
                        if (!validSizes)
                            continue;

                        if (preview.Geometry.Count == 0)
                        {
                            RhinoApp.WriteLine(
                                "No valid sweep geometry. " +
                                "Adjust parameters."
                            );

                            continue;
                        }

                        return preview.TakeGeometry();
                    }

                    // =================================
                    // ESCAPE: CANCEL
                    // =================================

                    return null;
                }
            }
        }
        finally
        {
            preview.Enabled = false;

            preview.ClearPreview();

            doc.Views.Redraw();
        }
    }

    // =================================================
    // MAIN COMMAND
    // =================================================

    public static void Run(RhinoDoc doc)
    {
        if (doc == null)
            return;

        double tolerance =
            doc.ModelAbsoluteTolerance;

        var rails = new List<Curve>();

        List<Brep> finalGeometry = null;

        endSizeEdited = false;

        try
        {
            // =========================================
            // STEP 1: SELECT RAILS
            // =========================================

            using (var getter = new GetObject())
            {
                getter.SetCommandPrompt(
                    "Select rail curve(s) for PipePolygon"
                );

                getter.GeometryFilter =
                    ObjectType.Curve;

                getter.EnablePreSelect(
                    true, true
                );

                getter.GetMultiple(1, 0);

                if (getter.CommandResult() !=
                    Result.Success)
                {
                    return;
                }

                foreach (var obj in getter.Objects())
                {
                    Curve curve = obj.Curve();

                    if (curve == null ||
                        !curve.IsValid)
                    {
                        continue;
                    }

                    if (curve.IsClosed)
                    {
                        RhinoApp.WriteLine(
                            "Closed rail skipped."
                        );

                        continue;
                    }

                    if (curve.GetLength() <= tolerance)
                    {
                        RhinoApp.WriteLine(
                            "Rail is too short."
                        );

                        continue;
                    }

                    Curve copy =
                        curve.DuplicateCurve();

                    if (copy != null)
                        rails.Add(copy);
                }
            }

            if (rails.Count == 0)
            {
                RhinoApp.WriteLine(
                    "No valid open rails selected."
                );

                return;
            }

            doc.Objects.UnselectAll();

            doc.Views.Redraw();

            endSize.CurrentValue =
                startSize.CurrentValue > 0.0
                ? startSize.CurrentValue
                : 1.0;

            // =========================================
            // STEP 2: NUMBER OF SIDES
            // =========================================

            if (!PromptInteger(
                "Number of polygon sides",
                sides,
                3,
                128))
            {
                return;
            }

            // =========================================
            // STEP 3: STARTING SIZE
            // =========================================

            if (!PromptNumber(
                "Starting size (0 for pointed start)",
                startSize,
                true))
            {
                return;
            }

            if (!endSizeEdited)
            {
                endSize.CurrentValue =
                    startSize.CurrentValue > 0.0
                    ? startSize.CurrentValue
                    : 1.0;
            }

            // =========================================
            // STEP 4: ENDING SIZE
            // =========================================

            while (true)
            {
                if (!PromptNumber(
                    "Ending size (0 for pointed end)",
                    endSize,
                    true))
                {
                    return;
                }

                endSizeEdited = true;

                if (startSize.CurrentValue == 0.0 &&
                    endSize.CurrentValue == 0.0)
                {
                    RhinoApp.WriteLine(
                        "Both endpoint sizes " +
                        "cannot be zero."
                    );

                    continue;
                }

                break;
            }

            // =========================================
            // STEP 5: ROTATION
            // =========================================

            if (!PromptNumber(
                "Polygon rotation in degrees",
                rotation,
                false))
            {
                return;
            }

            // =========================================
            // STEP 6: TWIST
            // =========================================

            if (!PromptNumber(
                "Additional end twist in degrees",
                twist,
                false))
            {
                return;
            }

            // =========================================
            // STEP 7: LIVE PREVIEW
            // =========================================

            bool flipped;

            finalGeometry = PreviewAndConfirm(
                doc,
                rails,
                out flipped
            );

            if (finalGeometry == null ||
                finalGeometry.Count == 0)
            {
                return;
            }

            // =========================================
            // STEP 8: COMMIT GEOMETRY
            // =========================================

            var createdIds =
                new List<Guid>();

            uint undo =
                doc.BeginUndoRecord(
                    "PipePolygon"
                );

            try
            {
                foreach (Brep brep in finalGeometry)
                {
                    var attributes =
                        new ObjectAttributes();

                    attributes.Name =
                        "PipePolygon";

                    attributes.LayerIndex =
                        doc.Layers.CurrentLayerIndex;

                    // Store generation parameters.

                    attributes.SetUserString(
                        "PipePolygon.Sides",
                        sides.CurrentValue.ToString()
                    );

                    attributes.SetUserString(
                        "PipePolygon.StartSize",
                        startSize.CurrentValue.ToString()
                    );

                    attributes.SetUserString(
                        "PipePolygon.EndSize",
                        endSize.CurrentValue.ToString()
                    );

                    attributes.SetUserString(
                        "PipePolygon.Rotation",
                        rotation.CurrentValue.ToString()
                    );

                    attributes.SetUserString(
                        "PipePolygon.Twist",
                        twist.CurrentValue.ToString()
                    );

                    attributes.SetUserString(
                        "PipePolygon.Sections",
                        sections.CurrentValue.ToString()
                    );

                    attributes.SetUserString(
                        "PipePolygon.Cap",
                        capEnds.CurrentValue.ToString()
                    );

                    attributes.SetUserString(
                        "PipePolygon.Flipped",
                        flipped.ToString()
                    );

                    attributes.SetUserString(
                        "PipePolygon.Engine",
                        "NativeSweep"
                    );

                    Guid id = doc.Objects.AddBrep(
                        brep,
                        attributes
                    );

                    if (id != Guid.Empty)
                    {
                        createdIds.Add(id);
                    }
                }

                doc.Objects.UnselectAll();

                foreach (Guid id in createdIds)
                {
                    doc.Objects.Select(id);
                }
            }
            finally
            {
                if (undo != 0)
                    doc.EndUndoRecord(undo);

                doc.Views.Redraw();
            }

            RhinoApp.WriteLine("");

            RhinoApp.WriteLine(
                "PipePolygon complete."
            );

            RhinoApp.WriteLine(
                "Objects created: " +
                createdIds.Count
            );

            RhinoApp.WriteLine(
                "Geometry engine: Native Sweep1"
            );

            RhinoApp.WriteLine(
                "Rails not created: " +
                (rails.Count - createdIds.Count)
            );
        }
        finally
        {
            foreach (Curve rail in rails)
                rail.Dispose();

            if (finalGeometry != null)
            {
                foreach (Brep brep in finalGeometry)
                    brep.Dispose();
            }

            doc.Views.Redraw();
        }
    }

    // =================================================
    // NUMERICAL VALIDATION
    // =================================================

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) &&
               !double.IsInfinity(value);
    }

    // =================================================
    // DETECT ACTUAL SHARP CORNERS
    // =================================================

    private static bool HasSharpCorners(Curve rail)
    {
        double kink;

        return rail.GetNextDiscontinuity(
            Continuity.G1_continuous,
            rail.Domain.T0,
            rail.Domain.T1,
            out kink
        );
    }

    // =================================================
    // INITIAL WORLD-ALIGNED POLYGON ORIENTATION
    // =================================================

    private static bool GetInitialAlignment(
        Plane frame,
        out double alignment)
    {
        alignment = 0.0;

        Vector3d tangent =
            frame.ZAxis;

        if (!tangent.Unitize())
            return false;

        // Project World Z onto the section plane.

        Vector3d up =
            Vector3d.ZAxis;

        up -= tangent * (up * tangent);

        // Fallback for vertical rails.

        if (up.Length < 0.000001)
        {
            up = Vector3d.YAxis;

            up -= tangent * (up * tangent);
        }

        if (!up.Unitize())
            return false;

        Vector3d horizontal =
            Vector3d.CrossProduct(
                up,
                tangent
            );

        if (!horizontal.Unitize())
            return false;

        alignment = Math.Atan2(
            horizontal * frame.YAxis,
            horizontal * frame.XAxis
        );

        return true;
    }

    // =================================================
    // CREATE POLYGON PROFILE
    // =================================================

    private static Curve MakePolygon(
        Plane frame,
        int polygonSides,
        double size,
        double alignment,
        double rotationDegrees)
    {
        if (size <= 0.0)
            return null;

        // Size equals twice the polygon apothem.
        //
        // A square with size 12 measures 12 x 12.

        double radius =
            size /
            (
                2.0 *
                Math.Cos(
                    Math.PI / polygonSides
                )
            );

        double step =
            2.0 * Math.PI / polygonSides;

        // Flat bottom edge at zero rotation.

        double offset =
            -Math.PI / 2.0 -
            Math.PI / polygonSides;

        double angle =
            alignment +
            offset +
            rotationDegrees * Math.PI / 180.0;

        var points =
            new Point3d[polygonSides + 1];

        for (int j = 0;
             j < polygonSides;
             j++)
        {
            double theta =
                angle + j * step;

            double x =
                radius * Math.Cos(theta);

            double y =
                radius * Math.Sin(theta);

            points[j] =
                frame.PointAt(x, y);
        }

        // Close polygon with an exact shared vertex.

        points[polygonSides] =
            points[0];

        return new PolylineCurve(points);
    }

    // =================================================
    // GENERATE SWEEP CROSS-SECTIONS
    // =================================================
    //
    // Uniform, untwisted geometry:
    // One profile.
    //
    // Tapered, untwisted geometry:
    // Endpoint profiles, or one profile and a point.
    //
    // Twisted geometry:
    // Multiple guiding profiles.
    //
    // Profiles guide the native sweep.
    // They are not individual surface joints.
    // =================================================

    private static List<Curve> BuildProfiles(
        Curve rail,
        int polygonSides,
        double start,
        double end,
        double rotationDegrees,
        double twistDegrees,
        int requestedSections)
    {
        var profiles = new List<Curve>();

        bool success = false;

        try
        {
            bool hasTwist =
                Math.Abs(twistDegrees) > 0.000001;

            int count;

            if (!hasTwist)
            {
                // Endpoint frames are sufficient
                // for untwisted uniform or tapered
                // sweeps.

                count = 2;
            }
            else
            {
                // Add enough profiles to describe
                // the requested twist.

                int twistCount =
                    (int)Math.Min(
                        500.0,
                        Math.Ceiling(
                            Math.Abs(twistDegrees) /
                            10.0
                        ) + 1.0
                    );

                count =
                    Math.Max(
                        requestedSections,
                        twistCount
                    );

                count =
                    Math.Max(count, 4);

                count =
                    Math.Min(count, 500);
            }

            double[] parameters =
                rail.DivideByCount(
                    count - 1,
                    true
                );

            if (parameters == null ||
                parameters.Length < 2)
            {
                return null;
            }

            // Generate rotation-minimizing frames
            // for polygon profile orientation.

            Plane[] frames =
                rail.GetPerpendicularFrames(
                    parameters
                );

            if (frames == null ||
                frames.Length != parameters.Length)
            {
                RhinoApp.WriteLine(
                    "Unable to generate sweep frames."
                );

                return null;
            }

            double alignment;

            if (!GetInitialAlignment(
                frames[0],
                out alignment))
            {
                return null;
            }

            // =========================================
            // UNIFORM, UNTWISTED SWEEP
            // =========================================
            //
            // Only one polygon is needed. Rhino
            // transports it along the actual rail.
            //
            // This avoids overconstraining smooth
            // curves with unnecessary profiles.
            // =========================================

            if (!hasTwist &&
                start == end &&
                start > 0.0)
            {
                Curve profile = MakePolygon(
                    frames[0],
                    polygonSides,
                    start,
                    alignment,
                    rotationDegrees
                );

                if (profile == null)
                    return null;

                profiles.Add(profile);

                success = true;

                return profiles;
            }

            // =========================================
            // TAPERED OR TWISTED SWEEP
            // =========================================

            for (int i = 0;
                 i < frames.Length;
                 i++)
            {
                double fraction =
                    (double)i /
                    (frames.Length - 1);

                double size =
                    start +
                    (end - start) * fraction;

                // Preserve exact endpoint sizes.

                if (i == 0)
                    size = start;

                if (i == frames.Length - 1)
                    size = end;

                // A zero-sized endpoint is passed
                // directly to the sweep engine as
                // a point instead of a polygon.

                if (size == 0.0)
                    continue;

                double angle =
                    rotationDegrees +
                    twistDegrees * fraction;

                Curve profile = MakePolygon(
                    frames[i],
                    polygonSides,
                    size,
                    alignment,
                    angle
                );

                if (profile == null ||
                    !profile.IsValid)
                {
                    if (profile != null)
                        profile.Dispose();

                    return null;
                }

                profiles.Add(profile);
            }

            if (profiles.Count == 0)
                return null;

            success = true;

            return profiles;
        }
        finally
        {
            if (!success)
            {
                foreach (Curve curve in profiles)
                    curve.Dispose();
            }
        }
    }

    // =================================================
    // JOIN NATIVE SWEEP RESULTS
    // =================================================

    private static Brep JoinSweepResults(
        Brep[] results,
        double tolerance)
    {
        if (results == null ||
            results.Length == 0)
        {
            return null;
        }

        if (results.Length == 1)
        {
            Brep result = results[0];

            if (result == null)
                return null;

            return result.DuplicateBrep();
        }

        // Native Sweep1 may return several Breps
        // at genuine corners or profile kinks.

        Brep[] joined =
            Brep.JoinBreps(
                results,
                tolerance
            );

        if (joined == null ||
            joined.Length == 0)
        {
            return null;
        }

        if (joined.Length != 1)
        {
            foreach (Brep brep in joined)
                brep.Dispose();

            RhinoApp.WriteLine(
                "Native sweep surfaces could not " +
                "be joined into one polysurface."
            );

            return null;
        }

        return joined[0];
    }

    // =================================================
    // FINALIZE SWEEP GEOMETRY
    // =================================================

    private static Brep FinalizeSweep(
        Brep result,
        bool cap,
        double tolerance)
    {
        if (result == null)
            return null;

        // Cap planar endpoint holes.
        // Pointed ends do not require a cap.

        if (cap && !result.IsSolid)
        {
            Brep capped =
                result.CapPlanarHoles(
                    tolerance
                );

            if (capped == null)
            {
                result.Dispose();

                RhinoApp.WriteLine(
                    "Unable to cap sweep ends."
                );

                return null;
            }

            result.Dispose();

            result = capped;

            if (!result.IsSolid)
            {
                result.Dispose();

                RhinoApp.WriteLine(
                    "Sweep could not form " +
                    "a closed solid."
                );

                return null;
            }
        }

        // Correct inward-facing solid orientation.

        if (result.IsSolid &&
            result.SolidOrientation ==
            BrepSolidOrientation.Inward)
        {
            result.Flip();
        }

        if (!result.IsValid)
        {
            result.Dispose();

            RhinoApp.WriteLine(
                "Generated sweep is invalid."
            );

            return null;
        }

        return result;
    }

    // =================================================
    // NATIVE SWEEP1 GEOMETRY ENGINE
    // =================================================

    private static Brep CreatePipe(
        Curve rail,
        int polygonSides,
        double start,
        double end,
        double rotationDegrees,
        double twistDegrees,
        int requestedSections,
        bool cap,
        double tolerance)
    {
        // =============================================
        // VALIDATE INPUT
        // =============================================

        if (rail == null ||
            !rail.IsValid ||
            rail.IsClosed)
        {
            return null;
        }

        if (rail.GetLength() <= tolerance)
            return null;

        if (polygonSides < 3 ||
            polygonSides > 128)
        {
            return null;
        }

        if (!IsFinite(start) ||
            !IsFinite(end) ||
            !IsFinite(rotationDegrees) ||
            !IsFinite(twistDegrees))
        {
            return null;
        }

        if (start < 0.0 ||
            end < 0.0)
        {
            return null;
        }

        if (start == 0.0 &&
            end == 0.0)
        {
            return null;
        }

        // =============================================
        // DETERMINE MITER BEHAVIOR
        // =============================================
        //
        // Smooth rail:
        // No miters.
        //
        // Rail with genuine tangent discontinuities:
        // Native trimmed miters.
        //
        // Do not manually split the rail.
        // =============================================

        bool hasCorners =
            HasSharpCorners(rail);

        SweepMiter miterType =
            hasCorners
            ? SweepMiter.Trimmed
            : SweepMiter.None;

        // =============================================
        // GENERATE POLYGON GUIDES
        // =============================================

        List<Curve> profiles = BuildProfiles(
            rail,
            polygonSides,
            start,
            end,
            rotationDegrees,
            twistDegrees,
            requestedSections
        );

        if (profiles == null ||
            profiles.Count == 0)
        {
            return null;
        }

        Brep[] sweepResults = null;

        try
        {
            // =========================================
            // POINTED ENDPOINTS
            // =========================================

            Point3d startPoint =
                start == 0.0
                ? rail.PointAtStart
                : Point3d.Unset;

            Point3d endPoint =
                end == 0.0
                ? rail.PointAtEnd
                : Point3d.Unset;

            // =========================================
            // NATIVE SWEEP1
            // =========================================
            //
            // Use the original rail itself.
            //
            // Freeform:
            // Profiles follow the rail orientation.
            //
            // Global blending:
            // Gradual taper between profile sizes.
            //
            // Rebuild.None:
            // Preserve polygon corners.
            //
            // No independent face lofting.
            // No faceted or segmented fallback.
            //
            // This overload is available in Rhino 8.
            // =========================================

            sweepResults =
                Brep.CreateFromSweep(
                    rail,
                    profiles,
                    startPoint,
                    endPoint,
                    SweepFrame.Freeform,
                    Vector3d.Unset,
                    false,
                    SweepBlend.Global,
                    miterType,
                    tolerance,
                    SweepRebuild.None,
                    0,
                    0.0
                );

            if (sweepResults == null ||
                sweepResults.Length == 0)
            {
                RhinoApp.WriteLine(
                    "Native Sweep1 failed."
                );

                RhinoApp.WriteLine(
                    "Check rail curvature, " +
                    "profile size and twist."
                );

                return null;
            }

            // =========================================
            // JOIN NATIVE SWEEP SURFACES
            // =========================================

            Brep result = JoinSweepResults(
                sweepResults,
                tolerance
            );

            if (result == null)
                return null;

            // =========================================
            // CAP AND VALIDATE
            // =========================================

            return FinalizeSweep(
                result,
                cap,
                tolerance
            );
        }
        finally
        {
            // Dispose temporary profile curves.

            foreach (Curve profile in profiles)
            {
                profile.Dispose();
            }

            // Dispose original sweep results.
            // Final geometry is independently owned.

            if (sweepResults != null)
            {
                foreach (Brep brep in sweepResults)
                {
                    if (brep != null)
                        brep.Dispose();
                }
            }
        }
    }
}
