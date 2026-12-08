
// #! csharp

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Drawing;

using Rhino;
using Rhino.Geometry;
using Rhino.Input;
using Rhino.Input.Custom;
using Rhino.DocObjects;
using Rhino.Commands;
using Rhino.Display;

// =====================================================
// FOLLOW CAMERA
// Version 1.1.0
// Rhino 8 / Rhino 9
//
// Architectural entourage camera alignment.
//
// BLOCK CONVENTION
// Drawing plane: XZ
// Front normal: -Y
// Vertical axis: +Z
//
// OPERATING MODES
// Quick    - Immediate camera alignment
// Manual   - Selection and interactive preview
// Live     - Automatic camera tracking
// Lock     - Stop automatic tracking
// Reset    - Restore original orientations
// Settings - Persistent document configuration
//
// SUPPORTS
// Perspective projection
// Parallel projection
// Active layout detail viewports
// Layer and sublayer filtering
// Manual block selection
// Rotation offset
// Flip
// Actual document geometry transformations
// Make2D and Marek2D workflows
//
// Live tracking is session-only.
// Document settings persist in the 3dm file.
// =====================================================

FollowCamera.Run(RhinoDoc.ActiveDoc);

public static class FollowCamera
{
    // =================================================
    // CONSTANTS
    // =================================================

    private const string Version = "1.1.0";

    private const double Epsilon = 1e-9;

    private const string OriginalAngleKey =
        "FollowCamera.OriginalAngle";

    private const string ManagedKey =
        "FollowCamera.Managed";

    private const string SettingsSection =
        "FollowCamera";

    // Shared session key allows a later script
    // execution to stop a previously installed
    // event handler.

    private const string LiveSessionKey =
        "FollowCamera.LiveSession.StopHandler";

    private const double LiveIntervalMs = 150.0;

    // Approximately 0.03 degrees.

    private const double LiveAngleTolerance =
        0.0005;

    // =================================================
    // DOCUMENT SETTINGS
    // =================================================

    private class SettingsData
    {
        public string LayerName = "Entourage";

        public bool IncludeSublayers = true;

        public double Offset = 0.0;

        public bool Flip = false;
    }

    // =================================================
    // CAMERA INFORMATION
    // =================================================

    private class CameraData
    {
        public Point3d Location;

        public Vector3d Direction;

        public bool Parallel;

        public Guid ViewportId;

        public string ViewportName;
    }

    // =================================================
    // ROTATION PLAN
    // =================================================

    private class RotationPlan
    {
        public Guid ObjectId;

        public InstanceObject Instance;

        public Point3d Pivot;

        public Vector3d CurrentNormal;

        public Vector3d TargetNormal;

        public double CurrentAngle;

        public double TargetAngle;

        public double RotationAngle;

        public Transform Rotation;

        public bool IsReset;
    }

    // =================================================
    // OPERATION RESULT
    // =================================================

    private class ApplyResult
    {
        public int Changed;

        public int Unchanged;

        public int Failed;
    }

    // =================================================
    // NUMERICAL HELPERS
    // =================================================

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) &&
               !double.IsInfinity(value);
    }

    private static double NormalizeAngle(double angle)
    {
        return Math.Atan2(
            Math.Sin(angle),
            Math.Cos(angle));
    }

    private static string FormatNumber(double value)
    {
        return value.ToString(
            "R",
            CultureInfo.InvariantCulture);
    }

    private static bool Horizontal(
        Vector3d vector,
        out Vector3d result)
    {
        result = new Vector3d(
            vector.X,
            vector.Y,
            0.0);

        if (!result.IsValid ||
            result.Length < Epsilon)
        {
            return false;
        }

        return result.Unitize();
    }

    // =================================================
    // LOAD PERSISTENT DOCUMENT SETTINGS
    // =================================================

    private static SettingsData LoadSettings(RhinoDoc doc)
    {
        var settings = new SettingsData();

        string layer = doc.Strings.GetValue(
            SettingsSection,
            "Layer");

        if (!string.IsNullOrWhiteSpace(layer))
            settings.LayerName = layer;

        string children = doc.Strings.GetValue(
            SettingsSection,
            "IncludeSublayers");

        bool include;

        if (bool.TryParse(children, out include))
            settings.IncludeSublayers = include;

        string offset = doc.Strings.GetValue(
            SettingsSection,
            "Offset");

        double value;

        if (double.TryParse(
            offset,
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out value) &&
            IsFinite(value))
        {
            settings.Offset = value;
        }

        string flip = doc.Strings.GetValue(
            SettingsSection,
            "Flip");

        bool flipped;

        if (bool.TryParse(flip, out flipped))
            settings.Flip = flipped;

        return settings;
    }

    // =================================================
    // SAVE PERSISTENT DOCUMENT SETTINGS
    // =================================================

    private static void SaveSettings(
        RhinoDoc doc,
        SettingsData settings)
    {
        doc.Strings.SetString(
            SettingsSection,
            "Layer",
            settings.LayerName);

        doc.Strings.SetString(
            SettingsSection,
            "IncludeSublayers",
            settings.IncludeSublayers.ToString());

        doc.Strings.SetString(
            SettingsSection,
            "Offset",
            FormatNumber(settings.Offset));

        doc.Strings.SetString(
            SettingsSection,
            "Flip",
            settings.Flip.ToString());
    }

    // =================================================
    // PRINT CURRENT SETTINGS
    // =================================================

    private static void PrintSettings(
        SettingsData settings)
    {
        RhinoApp.WriteLine(
            "Target layer: " +
            settings.LayerName);

        RhinoApp.WriteLine(
            "Include sublayers: " +
            (settings.IncludeSublayers ? "Yes" : "No"));

        RhinoApp.WriteLine(
            "Offset: " +
            settings.Offset.ToString("0.###") +
            " degrees");

        RhinoApp.WriteLine(
            "Flip: " +
            (settings.Flip ? "Yes" : "No"));
    }

    // =================================================
    // GET ACTIVE VIEWPORT CAMERA
    // =================================================

    private static CameraData GetCamera(
        RhinoDoc doc,
        bool quiet = false)
    {
        RhinoView view = doc.Views.ActiveView;

        if (view == null)
        {
            if (!quiet)
                RhinoApp.WriteLine(
                    "No active Rhino viewport.");

            return null;
        }

        RhinoViewport viewport = view.ActiveViewport;

        if (viewport == null)
            return null;

        // A layout must have an active model detail.
        // Do not use the paper-space camera.

        if (view is RhinoPageView &&
            viewport.Id == view.MainViewport.Id)
        {
            if (!quiet)
                RhinoApp.WriteLine(
                    "Activate a layout detail first.");

            return null;
        }

        var camera = new CameraData();

        camera.Location = viewport.CameraLocation;
        camera.Direction = viewport.CameraDirection;
        camera.Parallel = viewport.IsParallelProjection;
        camera.ViewportId = viewport.Id;
        camera.ViewportName = viewport.Name;

        if (!camera.Direction.Unitize())
            return null;

        return camera;
    }

    // =================================================
    // CAMERA VALIDATION
    // =================================================

    private static bool ValidCamera(CameraData camera)
    {
        if (camera == null)
            return false;

        if (camera.Parallel)
        {
            Vector3d horizontal;

            return Horizontal(
                camera.Direction,
                out horizontal);
        }

        return camera.Location.IsValid;
    }

    // =================================================
    // PRINT CAMERA INFORMATION
    // =================================================

    private static void PrintCamera(CameraData camera)
    {
        if (camera == null)
            return;

        RhinoApp.WriteLine(
            "Active viewport: " +
            camera.ViewportName);

        RhinoApp.WriteLine(
            "Projection: " +
            (camera.Parallel
                ? "Parallel"
                : "Perspective"));
    }

    // =================================================
    // COMPARE CAMERA STATES
    // =================================================

    private static bool CameraChanged(
        CameraData previous,
        CameraData current,
        double tolerance)
    {
        if (previous == null ||
            current == null)
        {
            return true;
        }

        if (previous.ViewportId !=
            current.ViewportId)
        {
            return true;
        }

        if (previous.Parallel !=
            current.Parallel)
        {
            return true;
        }

        // Parallel alignment depends on direction,
        // not the absolute camera location.

        if (current.Parallel)
        {
            Vector3d a;
            Vector3d b;

            if (!Horizontal(
                previous.Direction,
                out a) ||
                !Horizontal(
                current.Direction,
                out b))
            {
                return true;
            }

            double dot = Math.Max(
                -1.0,
                Math.Min(1.0, a * b));

            double angle = Math.Acos(dot);

            return angle > LiveAngleTolerance;
        }

        // Perspective alignment depends on the
        // horizontal position of the camera.

        double dx =
            current.Location.X -
            previous.Location.X;

        double dy =
            current.Location.Y -
            previous.Location.Y;

        double distance =
            Math.Sqrt(dx * dx + dy * dy);

        return distance >
            Math.Max(tolerance, Epsilon);
    }

    // =================================================
    // VALIDATE BLOCK INSTANCE
    // =================================================

    private static bool IsEligible(
        InstanceObject instance)
    {
        if (instance == null)
            return false;

        if (instance.IsDeleted ||
            instance.IsLocked ||
            instance.IsHidden ||
            instance.IsReference ||
            instance.IsInstanceDefinitionGeometry)
        {
            return false;
        }

        if (instance.Attributes.Space !=
            ActiveSpace.ModelSpace)
        {
            return false;
        }

        return true;
    }

    // =================================================
    // VALIDATE LAYER PATH
    // =================================================

    private static bool LayerExists(
        RhinoDoc doc,
        string path)
    {
        foreach (Layer layer in doc.Layers)
        {
            if (layer == null ||
                layer.IsDeleted)
            {
                continue;
            }

            if (string.Equals(
                layer.FullPath,
                path,
                StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // =================================================
    // FIND BLOCKS ON DESIGNATED LAYER
    // =================================================

    private static List<Guid> BlocksOnLayer(
        RhinoDoc doc,
        SettingsData settings)
    {
        var ids = new List<Guid>();

        var enumerator = new ObjectEnumeratorSettings();

        enumerator.NormalObjects = true;
        enumerator.HiddenObjects = false;
        enumerator.LockedObjects = false;
        enumerator.ReferenceObjects = false;
        enumerator.IdefObjects = false;
        enumerator.DeletedObjects = false;
        enumerator.ActiveObjects = true;

        enumerator.ObjectTypeFilter =
            ObjectType.InstanceReference;

        string prefix =
            settings.LayerName + "::";

        foreach (
            RhinoObject obj
            in doc.Objects.GetObjectList(enumerator))
        {
            InstanceObject instance =
                obj as InstanceObject;

            if (!IsEligible(instance))
                continue;

            int index =
                instance.Attributes.LayerIndex;

            if (index < 0 ||
                index >= doc.Layers.Count)
            {
                continue;
            }

            Layer layer = doc.Layers[index];

            if (layer == null ||
                layer.IsDeleted)
            {
                continue;
            }

            string path = layer.FullPath;

            bool matches = string.Equals(
                path,
                settings.LayerName,
                StringComparison.OrdinalIgnoreCase);

            if (!matches &&
                settings.IncludeSublayers)
            {
                matches = path.StartsWith(
                    prefix,
                    StringComparison.OrdinalIgnoreCase);
            }

            if (matches)
                ids.Add(instance.Id);
        }

        return ids;
    }

    // =================================================
    // MANUAL BLOCK SELECTION
    // =================================================

    private static List<Guid> SelectBlocks(RhinoDoc doc)
    {
        var ids = new List<Guid>();

        using (var getter = new GetObject())
        {
            getter.SetCommandPrompt(
                "Select camera-facing blocks");

            getter.GeometryFilter =
                ObjectType.InstanceReference;

            getter.SubObjectSelect = false;

            getter.EnablePreSelect(true, true);

            getter.GetMultiple(1, 0);

            if (getter.CommandResult() !=
                Result.Success)
            {
                return null;
            }

            foreach (var reference in getter.Objects())
            {
                InstanceObject instance =
                    reference.Object()
                    as InstanceObject;

                if (IsEligible(instance) &&
                    !ids.Contains(instance.Id))
                {
                    ids.Add(instance.Id);
                }
            }
        }

        return ids;
    }

    // =================================================
    // PICK A LAYER BY SELECTING AN OBJECT
    // =================================================

    private static string PickLayer(RhinoDoc doc)
    {
        using (var getter = new GetObject())
        {
            getter.SetCommandPrompt(
                "Select an object on the entourage layer");

            getter.SubObjectSelect = false;

            getter.EnablePreSelect(false, true);

            getter.Get();

            if (getter.CommandResult() !=
                Result.Success)
            {
                return null;
            }

            RhinoObject obj =
                getter.Object(0).Object();

            if (obj == null)
                return null;

            int index =
                obj.Attributes.LayerIndex;

            if (index < 0 ||
                index >= doc.Layers.Count)
            {
                return null;
            }

            Layer layer = doc.Layers[index];

            return layer == null
                ? null
                : layer.FullPath;
        }
    }

    // =================================================
    // INTERACTIVE DOCUMENT SETTINGS
    // =================================================

    private static bool ConfigureSettings(
        RhinoDoc doc,
        SettingsData settings)
    {
        string proposedLayer =
            settings.LayerName;

        var children = new OptionToggle(
            settings.IncludeSublayers,
            "No",
            "Yes");

        var offset = new OptionDouble(
            settings.Offset);

        var flip = new OptionToggle(
            settings.Flip,
            "No",
            "Yes");

        while (true)
        {
            using (var getter = new GetString())
            {
                getter.SetCommandPrompt(
                    "Entourage layer full path");

                getter.SetDefaultString(
                    proposedLayer);

                getter.AcceptNothing(true);

                int pickIndex =
                    getter.AddOption("PickLayer");

                getter.AddOptionToggle(
                    "IncludeSublayers",
                    ref children);

                getter.AddOptionDouble(
                    "Offset",
                    ref offset);

                getter.AddOptionToggle(
                    "Flip",
                    ref flip);

                GetResult result = getter.Get();

                if (result == GetResult.Option)
                {
                    if (getter.OptionIndex() ==
                        pickIndex)
                    {
                        string path = PickLayer(doc);

                        if (!string.IsNullOrWhiteSpace(path))
                            proposedLayer = path;
                    }

                    continue;
                }

                if (result == GetResult.String ||
                    result == GetResult.Nothing)
                {
                    if (result == GetResult.String)
                    {
                        string entered =
                            getter.StringResult();

                        if (!string.IsNullOrWhiteSpace(
                            entered))
                        {
                            proposedLayer = entered.Trim();
                        }
                    }

                    if (!LayerExists(
                        doc,
                        proposedLayer))
                    {
                        RhinoApp.WriteLine(
                            "Layer not found: " +
                            proposedLayer);

                        continue;
                    }

                    if (!IsFinite(
                        offset.CurrentValue))
                    {
                        RhinoApp.WriteLine(
                            "Enter a valid rotation offset.");

                        continue;
                    }

                    settings.LayerName =
                        proposedLayer;

                    settings.IncludeSublayers =
                        children.CurrentValue;

                    settings.Offset =
                        offset.CurrentValue;

                    settings.Flip =
                        flip.CurrentValue;

                    SaveSettings(doc, settings);

                    RhinoApp.WriteLine(
                        "FollowCamera settings saved.");

                    PrintSettings(settings);

                    return true;
                }

                // Escape: do not save changes.

                return false;
            }
        }
    }

    // =================================================
    // MANUAL TARGET SELECTION
    // =================================================

    private static List<Guid> GetManualTargets(
        RhinoDoc doc,
        SettingsData settings)
    {
        while (true)
        {
            using (var getter = new GetOption())
            {
                getter.SetCommandPrompt(
                    "Select entourage source");

                getter.AcceptNothing(true);

                int layerIndex =
                    getter.AddOption("Layer");

                int selectIndex =
                    getter.AddOption("SelectBlocks");

                int pickIndex =
                    getter.AddOption("PickLayer");

                GetResult result = getter.Get();

                if (result == GetResult.Nothing)
                    return BlocksOnLayer(doc, settings);

                if (result == GetResult.Option)
                {
                    int index = getter.OptionIndex();

                    if (index == layerIndex)
                        return BlocksOnLayer(doc, settings);

                    if (index == selectIndex)
                        return SelectBlocks(doc);

                    if (index == pickIndex)
                    {
                        string layer = PickLayer(doc);

                        if (string.IsNullOrWhiteSpace(layer))
                            return null;

                        // Temporary layer override.
                        // Does not change saved settings.

                        var temporary = new SettingsData();

                        temporary.LayerName = layer;

                        temporary.IncludeSublayers =
                            settings.IncludeSublayers;

                        temporary.Offset =
                            settings.Offset;

                        temporary.Flip =
                            settings.Flip;

                        return BlocksOnLayer(
                            doc,
                            temporary);
                    }

                    continue;
                }

                return null;
            }
        }
    }

    // =================================================
    // GET CURRENT BLOCK FRONT NORMAL
    // =================================================
    //
    // This geometry calculation is retained from
    // the successfully tested v1.0.2.
    //
    // Local X cross Z = local -Y.
    // =================================================

    private static bool GetBlockNormal(
        InstanceObject instance,
        out Vector3d normal)
    {
        normal = Vector3d.Unset;

        Transform xf = instance.InstanceXform;

        Vector3d x = Vector3d.XAxis;
        Vector3d z = Vector3d.ZAxis;

        x.Transform(xf);
        z.Transform(xf);

        if (!x.Unitize() ||
            !z.Unitize())
        {
            return false;
        }

        // Require upright blocks.

        double verticalAlignment =
            z * Vector3d.ZAxis;

        if (verticalAlignment < 0.9999)
            return false;

        Vector3d planeNormal =
            Vector3d.CrossProduct(x, z);

        if (!planeNormal.Unitize())
            return false;

        return Horizontal(
            planeNormal,
            out normal);
    }

    // =================================================
    // CALCULATE CAMERA-FACING NORMAL
    // =================================================
    //
    // Perspective:
    // Face actual camera location.
    //
    // Parallel:
    // Face opposite the camera direction.
    //
    // Discard vertical component.
    // =================================================

    private static bool GetTargetNormal(
        Point3d pivot,
        CameraData camera,
        SettingsData settings,
        out Vector3d normal)
    {
        normal = Vector3d.Unset;

        if (camera == null)
            return false;

        Vector3d direction;

        if (camera.Parallel)
        {
            direction = -camera.Direction;
        }
        else
        {
            direction =
                camera.Location - pivot;
        }

        if (!Horizontal(direction, out normal))
            return false;

        double angle =
            settings.Offset *
            Math.PI / 180.0;

        if (settings.Flip)
            angle += Math.PI;

        normal.Rotate(
            angle,
            Vector3d.ZAxis);

        return normal.Unitize();
    }

    // =================================================
    // READ ORIGINAL ORIENTATION
    // =================================================

    private static bool GetOriginalAngle(
        InstanceObject instance,
        out double angle)
    {
        angle = 0.0;

        string text =
            instance.Attributes.GetUserString(
                OriginalAngleKey);

        if (string.IsNullOrWhiteSpace(text))
            return false;

        return double.TryParse(
            text,
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out angle) &&
            IsFinite(angle);
    }

    // =================================================
    // BUILD ROTATION PLANS
    // =================================================

    private static List<RotationPlan> BuildPlans(
        RhinoDoc doc,
        List<Guid> ids,
        CameraData camera,
        SettingsData settings,
        bool reset,
        bool quiet)
    {
        var plans = new List<RotationPlan>();

        int invalid = 0;
        int undefined = 0;
        int unregistered = 0;

        foreach (Guid id in ids)
        {
            InstanceObject instance =
                doc.Objects.FindId(id)
                as InstanceObject;

            if (!IsEligible(instance))
            {
                invalid++;
                continue;
            }

            Vector3d currentNormal;

            if (!GetBlockNormal(
                instance,
                out currentNormal))
            {
                invalid++;
                continue;
            }

            Point3d pivot =
                instance.InsertionPoint;

            double currentAngle =
                Math.Atan2(
                    currentNormal.Y,
                    currentNormal.X);

            Vector3d targetNormal;

            double targetAngle;

            if (reset)
            {
                if (!GetOriginalAngle(
                    instance,
                    out targetAngle))
                {
                    unregistered++;
                    continue;
                }

                targetNormal = new Vector3d(
                    Math.Cos(targetAngle),
                    Math.Sin(targetAngle),
                    0.0);
            }
            else
            {
                if (!GetTargetNormal(
                    pivot,
                    camera,
                    settings,
                    out targetNormal))
                {
                    undefined++;
                    continue;
                }

                targetAngle =
                    Math.Atan2(
                        targetNormal.Y,
                        targetNormal.X);
            }

            double delta = NormalizeAngle(
                targetAngle - currentAngle);

            Transform rotation =
                Transform.Rotation(
                    delta,
                    Vector3d.ZAxis,
                    pivot);

            var plan = new RotationPlan();

            plan.ObjectId = id;
            plan.Instance = instance;
            plan.Pivot = pivot;

            plan.CurrentNormal =
                currentNormal;

            plan.TargetNormal =
                targetNormal;

            plan.CurrentAngle =
                currentAngle;

            plan.TargetAngle =
                targetAngle;

            plan.RotationAngle =
                delta;

            plan.Rotation =
                rotation;

            plan.IsReset =
                reset;

            plans.Add(plan);
        }

        if (!quiet)
        {
            if (invalid > 0)
            {
                RhinoApp.WriteLine(
                    "Skipped " + invalid +
                    " invalid, tilted or locked block(s).");
            }

            if (undefined > 0)
            {
                RhinoApp.WriteLine(
                    "Skipped " + undefined +
                    " block(s) with undefined " +
                    "horizontal camera direction.");
            }

            if (unregistered > 0)
            {
                RhinoApp.WriteLine(
                    "Skipped " + unregistered +
                    " block(s) without saved orientations.");
            }
        }

        return plans;
    }

    // =================================================
    // INTERACTIVE PREVIEW
    // =================================================

    private class FollowCameraPreview : DisplayConduit
    {
        public List<RotationPlan> Plans =
            new List<RotationPlan>();

        public Guid ViewportId = Guid.Empty;

        public bool ShowNormals = true;

        protected override void CalculateBoundingBox(
            CalculateBoundingBoxEventArgs e)
        {
            foreach (RotationPlan plan in Plans)
            {
                if (plan.Instance == null ||
                    plan.Instance.Geometry == null)
                {
                    continue;
                }

                BoundingBox box =
                    plan.Instance.Geometry
                    .GetBoundingBox(true);

                if (!box.IsValid)
                    continue;

                box.Transform(plan.Rotation);

                e.IncludeBoundingBox(box);
            }
        }

        protected override void PostDrawObjects(
            DrawEventArgs e)
        {
            if (e.Viewport.Id != ViewportId)
                return;

            foreach (RotationPlan plan in Plans)
            {
                if (plan.Instance == null)
                    continue;

                e.Display.DrawObject(
                    plan.Instance,
                    plan.Rotation);
            }
        }

        protected override void DrawForeground(
            DrawEventArgs e)
        {
            if (e.Viewport.Id != ViewportId ||
                !ShowNormals)
            {
                return;
            }

            foreach (RotationPlan plan in Plans)
            {
                if (plan.Instance == null ||
                    plan.Instance.Geometry == null)
                {
                    continue;
                }

                BoundingBox box =
                    plan.Instance.Geometry
                    .GetBoundingBox(true);

                if (!box.IsValid)
                    continue;

                double length =
                    box.Diagonal.Length * 0.30;

                if (length < Epsilon)
                    continue;

                Point3d origin =
                    plan.Pivot +
                    Vector3d.ZAxis *
                    (length * 0.3);

                Point3d target =
                    origin +
                    plan.TargetNormal * length;

                e.Display.DrawArrow(
                    new Line(origin, target),
                    Color.ForestGreen);

                e.Display.DrawDot(
                    plan.Pivot,
                    "Z",
                    Color.DarkSlateGray,
                    Color.White);
            }
        }
    }

    // =================================================
    // MANUAL PREVIEW AND CONFIRMATION
    // =================================================

    private static List<RotationPlan> PreviewAndConfirm(
        RhinoDoc doc,
        List<Guid> ids,
        CameraData camera,
        SettingsData settings,
        bool reset)
    {
        var preview =
            new FollowCameraPreview();

        preview.ViewportId =
            camera.ViewportId;

        var showNormals =
            new OptionToggle(true, "No", "Yes");

        var offset =
            new OptionDouble(settings.Offset);

        var flip =
            new OptionToggle(
                settings.Flip,
                "No",
                "Yes");

        preview.Enabled = true;

        try
        {
            while (true)
            {
                settings.Offset =
                    offset.CurrentValue;

                settings.Flip =
                    flip.CurrentValue;

                List<RotationPlan> plans =
                    BuildPlans(
                        doc,
                        ids,
                        camera,
                        settings,
                        reset,
                        false);

                preview.Plans = plans;

                preview.ShowNormals =
                    showNormals.CurrentValue;

                preview.ViewportId =
                    camera.ViewportId;

                doc.Views.Redraw();

                RhinoApp.WriteLine(
                    plans.Count +
                    " block(s) ready.");

                using (var getter = new GetOption())
                {
                    getter.SetCommandPrompt(
                        reset
                        ? "Preview reset. Press Enter to restore"
                        : "Preview FollowCamera. Press Enter to apply");

                    getter.AcceptNothing(true);

                    int refreshIndex = -1;

                    if (!reset)
                    {
                        getter.AddOptionDouble(
                            "Offset",
                            ref offset);

                        getter.AddOptionToggle(
                            "Flip",
                            ref flip);

                        refreshIndex =
                            getter.AddOption("RefreshCamera");
                    }

                    getter.AddOptionToggle(
                        "ShowNormals",
                        ref showNormals);

                    GetResult result = getter.Get();

                    if (result == GetResult.Option)
                    {
                        if (getter.OptionIndex() ==
                            refreshIndex)
                        {
                            CameraData updated =
                                GetCamera(doc);

                            if (ValidCamera(updated))
                            {
                                camera = updated;

                                PrintCamera(camera);
                            }
                        }

                        continue;
                    }

                    if (result == GetResult.Nothing)
                    {
                        if (plans.Count == 0)
                            return null;

                        // Retain the v1.0.2 correction.
                        // The confirmed list must survive
                        // preview cleanup.

                        return new List<RotationPlan>(
                            plans);
                    }

                    return null;
                }
            }
        }
        finally
        {
            preview.Enabled = false;

            preview.Plans =
                new List<RotationPlan>();

            doc.Views.Redraw();
        }
    }

    // =================================================
    // APPLY ACTUAL DOCUMENT TRANSFORMATIONS
    // =================================================

    private static ApplyResult ApplyPlans(
        RhinoDoc doc,
        List<RotationPlan> plans,
        SettingsData settings,
        bool live)
    {
        var result = new ApplyResult();

        if (plans == null ||
            plans.Count == 0)
        {
            return result;
        }

        uint undo = 0;

        bool previousUndoState =
            doc.UndoRecordingEnabled;

        try
        {
            if (live)
            {
                // Live transformations intentionally
                // do not create individual undo records.
                //
                // Always restore the original state
                // in the finally block.

                doc.UndoRecordingEnabled = false;
            }
            else
            {
                undo = doc.BeginUndoRecord(
                    "FollowCamera");
            }

            foreach (RotationPlan plan in plans)
            {
                try
                {
                    InstanceObject instance =
                        doc.Objects.FindId(
                            plan.ObjectId)
                        as InstanceObject;

                    if (!IsEligible(instance))
                    {
                        result.Failed++;
                        continue;
                    }

                    double originalAngle;

                    bool hasOriginal =
                        GetOriginalAngle(
                            instance,
                            out originalAngle);

                    double angleTolerance =
                        live
                        ? LiveAngleTolerance
                        : Epsilon;

                    bool needsRotation =
                        Math.Abs(plan.RotationAngle) >
                        angleTolerance;

                    // Avoid modifying attributes or
                    // geometry on every idle event.

                    if (!needsRotation &&
                        hasOriginal)
                    {
                        result.Unchanged++;
                        continue;
                    }

                    ObjectAttributes attributes =
                        instance.Attributes.Duplicate();

                    if (!plan.IsReset &&
                        !hasOriginal)
                    {
                        attributes.SetUserString(
                            OriginalAngleKey,
                            FormatNumber(
                                plan.CurrentAngle));
                    }

                    attributes.SetUserString(
                        ManagedKey,
                        "True");

                    attributes.SetUserString(
                        "FollowCamera.CurrentAngle",
                        FormatNumber(
                            plan.TargetAngle *
                            180.0 / Math.PI));

                    if (!plan.IsReset)
                    {
                        attributes.SetUserString(
                            "FollowCamera.Offset",
                            FormatNumber(
                                settings.Offset));

                        attributes.SetUserString(
                            "FollowCamera.Flipped",
                            settings.Flip.ToString());
                    }

                    Guid resultingId =
                        plan.ObjectId;

                    if (needsRotation)
                    {
                        resultingId =
                            doc.Objects.Transform(
                                plan.ObjectId,
                                plan.Rotation,
                                true);

                        if (resultingId == Guid.Empty)
                        {
                            result.Failed++;

                            if (!live)
                            {
                                RhinoApp.WriteLine(
                                    "Unable to transform block: " +
                                    plan.ObjectId);
                            }

                            continue;
                        }

                        result.Changed++;
                    }
                    else
                    {
                        result.Unchanged++;
                    }

                    bool saved =
                        doc.Objects.ModifyAttributes(
                            resultingId,
                            attributes,
                            true);

                    if (!saved)
                    {
                        result.Failed++;

                        if (!live)
                        {
                            RhinoApp.WriteLine(
                                "Unable to save block metadata.");
                        }
                    }
                }
                catch (Exception ex)
                {
                    result.Failed++;

                    if (!live)
                    {
                        RhinoApp.WriteLine(
                            "FollowCamera error: " +
                            ex.Message);
                    }
                }
            }
        }
        finally
        {
            if (live)
            {
                doc.UndoRecordingEnabled =
                    previousUndoState;
            }
            else if (undo != 0)
            {
                doc.EndUndoRecord(undo);
            }

            if (result.Changed > 0 ||
                !live)
            {
                doc.Views.Redraw();
            }
        }

        return result;
    }

    // =================================================
    // PRINT OPERATION RESULTS
    // =================================================

    private static void PrintResult(
        ApplyResult result)
    {
        RhinoApp.WriteLine(
            "----------------------------------------");

        RhinoApp.WriteLine(
            "FollowCamera complete.");

        RhinoApp.WriteLine(
            "Blocks rotated: " +
            result.Changed);

        RhinoApp.WriteLine(
            "Already aligned: " +
            result.Unchanged);

        RhinoApp.WriteLine(
            "Failed: " +
            result.Failed);

        RhinoApp.WriteLine(
            "----------------------------------------");
    }

    // =================================================
    // QUICK MODE
    // =================================================

    private static void RunQuick(
        RhinoDoc doc,
        SettingsData settings)
    {
        CameraData camera =
            GetCamera(doc);

        if (!ValidCamera(camera))
        {
            RhinoApp.WriteLine(
                "No valid horizontal camera direction.");

            return;
        }

        List<Guid> ids =
            BlocksOnLayer(doc, settings);

        if (ids.Count == 0)
        {
            RhinoApp.WriteLine(
                "No eligible blocks found on " +
                settings.LayerName);

            RhinoApp.WriteLine(
                "Use Settings to configure the target layer.");

            return;
        }

        PrintCamera(camera);

        List<RotationPlan> plans =
            BuildPlans(
                doc,
                ids,
                camera,
                settings,
                false,
                false);

        ApplyResult result =
            ApplyPlans(
                doc,
                plans,
                settings,
                false);

        PrintResult(result);
    }

    // =================================================
    // MANUAL MODE
    // =================================================

    private static void RunManual(
        RhinoDoc doc,
        SettingsData settings)
    {
        CameraData camera =
            GetCamera(doc);

        if (!ValidCamera(camera))
        {
            RhinoApp.WriteLine(
                "No valid camera direction.");

            return;
        }

        List<Guid> ids =
            GetManualTargets(
                doc,
                settings);

        if (ids == null ||
            ids.Count == 0)
        {
            RhinoApp.WriteLine(
                "No eligible blocks selected.");

            return;
        }

        doc.Objects.UnselectAll();

        // Temporary manual settings.
        // The saved document configuration is unchanged.

        var temporary = new SettingsData();

        temporary.LayerName =
            settings.LayerName;

        temporary.IncludeSublayers =
            settings.IncludeSublayers;

        temporary.Offset =
            settings.Offset;

        temporary.Flip =
            settings.Flip;

        List<RotationPlan> plans =
            PreviewAndConfirm(
                doc,
                ids,
                camera,
                temporary,
                false);

        if (plans == null ||
            plans.Count == 0)
        {
            RhinoApp.WriteLine(
                "FollowCamera cancelled.");

            return;
        }

        ApplyResult result =
            ApplyPlans(
                doc,
                plans,
                temporary,
                false);

        PrintResult(result);
    }

    // =================================================
    // RESET ORIGINAL ORIENTATIONS
    // =================================================

    private static void RunReset(
        RhinoDoc doc,
        SettingsData settings)
    {
        List<Guid> ids =
            GetManualTargets(
                doc,
                settings);

        if (ids == null ||
            ids.Count == 0)
        {
            return;
        }

        List<RotationPlan> plans =
            BuildPlans(
                doc,
                ids,
                null,
                settings,
                true,
                false);

        if (plans.Count == 0)
        {
            RhinoApp.WriteLine(
                "No saved orientations to restore.");

            return;
        }

        using (var getter = new GetOption())
        {
            getter.SetCommandPrompt(
                "Restore " +
                plans.Count +
                " original block orientation(s). " +
                "Press Enter to confirm");

            getter.AcceptNothing(true);

            if (getter.Get() != GetResult.Nothing)
                return;
        }

        ApplyResult result =
            ApplyPlans(
                doc,
                plans,
                settings,
                false);

        PrintResult(result);
    }

    // =================================================
    // LIVE CAMERA TRACKING SESSION
    // =================================================
    //
    // The event handler runs on Rhino's idle event.
    //
    // It does not modify geometry while commands
    // are active.
    //
    // It reacquires current block IDs each time,
    // because transformations can replace IDs.
    // =====================================================

    private class LiveSession
    {
        private readonly uint documentSerial;

        private readonly SettingsData settings;

        private readonly System.Diagnostics.Stopwatch clock =
            System.Diagnostics.Stopwatch.StartNew();

        private double lastCheck = -1000.0;

        private CameraData previousCamera;

        private bool busy = false;

        private bool enabled = false;

        public LiveSession(
            RhinoDoc doc,
            SettingsData configuration)
        {
            documentSerial =
                doc.RuntimeSerialNumber;

            settings = configuration;
        }

        // =============================================
        // START TRACKING
        // =============================================

        public void Start(CameraData initialCamera)
        {
            if (enabled)
                return;

            previousCamera = initialCamera;

            enabled = true;

            RhinoApp.Idle += OnIdle;

            RhinoApp.Closing += OnClosing;
        }

        // =============================================
        // STOP TRACKING
        // =============================================

        public void Stop()
        {
            if (!enabled)
                return;

            enabled = false;

            RhinoApp.Idle -= OnIdle;

            RhinoApp.Closing -= OnClosing;

            previousCamera = null;
        }

        private void OnClosing(
            object sender,
            EventArgs e)
        {
            Stop();

            AppDomain.CurrentDomain.SetData(
                LiveSessionKey,
                null);
        }

        // =============================================
        // IDLE UPDATE
        // =============================================

        private void OnIdle(
            object sender,
            EventArgs e)
        {
            if (!enabled || busy)
                return;

            double now =
                clock.Elapsed.TotalMilliseconds;

            if (now - lastCheck <
                LiveIntervalMs)
            {
                return;
            }

            lastCheck = now;

            RhinoDoc doc =
                RhinoDoc.ActiveDoc;

            // Do not allow a session from one file
            // to rotate entourage in another file.

            if (doc == null ||
                doc.RuntimeSerialNumber !=
                documentSerial)
            {
                Stop();

                AppDomain.CurrentDomain.SetData(
                    LiveSessionKey,
                    null);

                RhinoApp.WriteLine(
                    "FollowCamera Live stopped: " +
                    "active document changed.");

                return;
            }

            // Do not transform objects during
            // Make2D, Marek2D, modeling commands,
            // selection commands, or Undo.

            if (doc.InCommand(false) > 0 ||
                doc.UndoActive ||
                doc.UndoRecordingIsActive)
            {
                return;
            }

            busy = true;

            try
            {
                CameraData camera =
                    GetCamera(doc, true);

                // If paper space or a true top view
                // is active, preserve current headings.

                if (!ValidCamera(camera))
                {
                    previousCamera = null;

                    return;
                }

                if (!CameraChanged(
                    previousCamera,
                    camera,
                    doc.ModelAbsoluteTolerance))
                {
                    return;
                }

                // Reacquire actual block instances.
                // No stale IDs are retained.

                List<Guid> ids =
                    BlocksOnLayer(doc, settings);

                if (ids.Count == 0)
                {
                    previousCamera = camera;

                    return;
                }

                List<RotationPlan> plans =
                    BuildPlans(
                        doc,
                        ids,
                        camera,
                        settings,
                        false,
                        true);

                ApplyResult result =
                    ApplyPlans(
                        doc,
                        plans,
                        settings,
                        true);

                previousCamera = camera;

                // Stop rather than repeatedly failing
                // silently on every camera movement.

                if (result.Failed > 0)
                {
                    Stop();

                    AppDomain.CurrentDomain.SetData(
                        LiveSessionKey,
                        null);

                    RhinoApp.WriteLine(
                        "FollowCamera Live stopped: " +
                        result.Failed +
                        " transformation or metadata error(s).");
                }
            }
            catch (Exception ex)
            {
                Stop();

                AppDomain.CurrentDomain.SetData(
                    LiveSessionKey,
                    null);

                RhinoApp.WriteLine(
                    "FollowCamera Live stopped: " +
                    ex.Message);
            }
            finally
            {
                busy = false;
            }
        }
    }

    // =================================================
    // CHECK LIVE SESSION STATE
    // =================================================

    private static bool IsLive()
    {
        return AppDomain.CurrentDomain.GetData(
            LiveSessionKey) is Action;
    }

    // =================================================
    // STOP EXISTING LIVE SESSION
    // =================================================

    private static bool StopLive(
        bool announce)
    {
        Action stop =
            AppDomain.CurrentDomain.GetData(
                LiveSessionKey) as Action;

        if (stop == null)
        {
            if (announce)
            {
                RhinoApp.WriteLine(
                    "FollowCamera is already locked.");
            }

            return false;
        }

        try
        {
            stop();
        }
        finally
        {
            AppDomain.CurrentDomain.SetData(
                LiveSessionKey,
                null);
        }

        if (announce)
        {
            RhinoApp.WriteLine(
                "FollowCamera locked. " +
                "Current orientations preserved.");
        }

        return true;
    }

    // =================================================
    // ENABLE LIVE TRACKING
    // =================================================

    private static void StartLive(
        RhinoDoc doc,
        SettingsData settings)
    {
        StopLive(false);

        CameraData camera =
            GetCamera(doc);

        if (!ValidCamera(camera))
        {
            RhinoApp.WriteLine(
                "Activate a valid perspective, " +
                "elevation or axonometric view.");

            return;
        }

        List<Guid> ids =
            BlocksOnLayer(doc, settings);

        if (ids.Count == 0)
        {
            RhinoApp.WriteLine(
                "No eligible blocks on " +
                settings.LayerName);

            return;
        }

        List<RotationPlan> plans =
            BuildPlans(
                doc,
                ids,
                camera,
                settings,
                false,
                false);

        if (plans.Count == 0)
        {
            RhinoApp.WriteLine(
                "No valid blocks to track.");

            return;
        }

        // Perform the first alignment normally
        // so that it can participate in undo.

        ApplyResult first =
            ApplyPlans(
                doc,
                plans,
                settings,
                false);

        PrintResult(first);

        if (first.Failed > 0)
        {
            RhinoApp.WriteLine(
                "Live tracking was not enabled " +
                "because the initial alignment failed.");

            return;
        }

        var session =
            new LiveSession(
                doc,
                settings);

        // Store a standard delegate, rather than a
        // script-specific class instance, to allow
        // later script executions to stop the session.

        Action stopHandler =
            session.Stop;

        AppDomain.CurrentDomain.SetData(
            LiveSessionKey,
            stopHandler);

        try
        {
            session.Start(camera);
        }
        catch
        {
            session.Stop();

            AppDomain.CurrentDomain.SetData(
                LiveSessionKey,
                null);

            throw;
        }

        RhinoApp.WriteLine("");

        RhinoApp.WriteLine(
            "FollowCamera LIVE enabled.");

        RhinoApp.WriteLine(
            "Tracking layer: " +
            settings.LayerName);

        RhinoApp.WriteLine(
            "Tracking active model and layout cameras.");

        RhinoApp.WriteLine(
            "Live rotations are not individually undoable.");

        RhinoApp.WriteLine(
            "Run FollowCamera > Lock to stop tracking.");
    }

    // =================================================
    // MAIN COMMAND
    // =================================================

    public static void Run(RhinoDoc doc)
    {
        if (doc == null)
            return;

        SettingsData settings =
            LoadSettings(doc);

        RhinoApp.WriteLine("");

        RhinoApp.WriteLine(
            "FollowCamera v" + Version);

        RhinoApp.WriteLine(
            "Tracking: " +
            (IsLive() ? "LIVE" : "LOCKED"));

        PrintSettings(settings);

        CameraData camera =
            GetCamera(doc, true);

        PrintCamera(camera);

        while (true)
        {
            using (var getter = new GetOption())
            {
                getter.SetCommandPrompt(
                    "FollowCamera operation <Quick>");

                getter.AcceptNothing(true);

                int quickIndex =
                    getter.AddOption("Quick");

                int manualIndex =
                    getter.AddOption("Manual");

                int liveIndex =
                    getter.AddOption("Live");

                int lockIndex =
                    getter.AddOption("Lock");

                int resetIndex =
                    getter.AddOption("Reset");

                int settingsIndex =
                    getter.AddOption("Settings");

                GetResult result = getter.Get();

                // Default operation: Quick.

                if (result == GetResult.Nothing)
                {
                    StopLive(false);

                    RunQuick(doc, settings);

                    return;
                }

                if (result != GetResult.Option)
                    return;

                int selected =
                    getter.OptionIndex();

                if (selected == quickIndex)
                {
                    StopLive(false);

                    RunQuick(doc, settings);

                    return;
                }

                if (selected == manualIndex)
                {
                    StopLive(false);

                    RunManual(doc, settings);

                    return;
                }

                if (selected == liveIndex)
                {
                    StartLive(doc, settings);

                    return;
                }

                if (selected == lockIndex)
                {
                    StopLive(true);

                    return;
                }

                if (selected == resetIndex)
                {
                    StopLive(false);

                    RunReset(doc, settings);

                    return;
                }

                if (selected == settingsIndex)
                {
                    StopLive(false);

                    ConfigureSettings(
                        doc,
                        settings);

                    continue;
                }
            }
        }
    }
}
