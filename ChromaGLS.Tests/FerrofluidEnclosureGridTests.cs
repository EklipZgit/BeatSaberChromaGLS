using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests;

[TestFixture]
internal sealed class FerrofluidEnclosureGridTests
{
    private static readonly Type GridType = GetPluginType("ChromaGLS.Settings.FerrofluidEnclosureGrid");
    private static readonly Type EnclosureType = GetPluginType("ChromaGLS.Settings.FerrofluidGrabEnclosure");
    private static readonly Type ResourcesType = GetPluginType("ChromaGLS.Settings.FerrofluidGpuResources");

    [Test]
    public void PureCylinderOutlineStartsAndEndsAtRearCenter()
    {
        object enclosure = CreateEnclosure(3f, new Vector3(0f, 0f, -3f), 0f);
        BuildPerimeterOutline(enclosure, out Vector2[] points, out float[] arcLengths, out float totalPerimeter);

        AssertVector2(points[0], new Vector2(0f, -3f), 0.0001f, "outline starts at rear center");
        AssertVector2(points[points.Length - 1], new Vector2(0f, -3f), 0.0001f, "outline ends at rear center");
        Assert.That(totalPerimeter, Is.EqualTo(2f * Mathf.PI * 3f).Within(0.01f), "chord perimeter approximates the circle");
    }

    [Test]
    public void PureCylinderOutlinePlacesFrontCenterAtZeroArcLength()
    {
        object enclosure = CreateEnclosure(3f, new Vector3(0f, 0f, -3f), 0f);
        BuildPerimeterOutline(enclosure, out Vector2[] points, out float[] arcLengths, out float totalPerimeter);

        int frontIndex = FindPoint(points, new Vector2(0f, 3f), 0.0001f);
        Assert.That(frontIndex, Is.GreaterThanOrEqualTo(0), "front center must be an exact outline vertex");
        Assert.That(arcLengths[frontIndex], Is.EqualTo(0f).Within(0.0001f), "front center sits at s = 0");
        Assert.That(arcLengths[0], Is.EqualTo(-totalPerimeter * 0.5f).Within(0.0001f));
        Assert.That(arcLengths[arcLengths.Length - 1], Is.EqualTo(totalPerimeter * 0.5f).Within(0.0001f));
        AssertMonotonic(arcLengths);
    }

    [Test]
    public void StadiumOutlineIncludesStraightWallsAndRearArc()
    {
        object enclosure = CreateEnclosure(3f, new Vector3(0f, 0f, -5f), 2f);
        BuildPerimeterOutline(enclosure, out Vector2[] points, out float[] arcLengths, out float totalPerimeter);

        AssertVector2(points[0], new Vector2(0f, -5f), 0.0001f, "stadium rear center is one radius behind the rear extension");
        AssertVector2(points[points.Length - 1], new Vector2(0f, -5f), 0.0001f, "stadium outline ends at rear center");
        Assert.That(FindPoint(points, new Vector2(-3f, 0f), 0.0001f), Is.GreaterThanOrEqualTo(0), "left front tangent");
        Assert.That(FindPoint(points, new Vector2(3f, 0f), 0.0001f), Is.GreaterThanOrEqualTo(0), "right front tangent");
        Assert.That(FindPoint(points, new Vector2(-3f, -2f), 0.0001f), Is.GreaterThanOrEqualTo(0), "left rear tangent");
        Assert.That(FindPoint(points, new Vector2(3f, -2f), 0.0001f), Is.GreaterThanOrEqualTo(0), "right rear tangent");
        Assert.That(FindPoint(points, new Vector2(0f, 3f), 0.0001f), Is.GreaterThanOrEqualTo(0), "front center");
        Assert.That(totalPerimeter, Is.EqualTo((2f * Mathf.PI * 3f) + 4f).Within(0.01f), "stadium perimeter adds both straight walls");

        // The straight wall vertices must be exactly straight: every outline vertex between the
        // left tangents sits on x == -radius.
        int leftRear = FindPoint(points, new Vector2(-3f, -2f), 0.0001f);
        int leftFront = FindPoint(points, new Vector2(-3f, 0f), 0.0001f);
        Assert.That(leftFront, Is.EqualTo(leftRear + 1), "the straight wall is a single exact segment");
        AssertMonotonic(arcLengths);
    }

    [Test]
    public void CroppedRearOutlineOpensAtRearPlaneMidpoint()
    {
        object enclosure = CreateEnclosure(3f, new Vector3(0f, 0f, -1f), 0f);
        BuildPerimeterOutline(enclosure, out Vector2[] points, out float[] arcLengths, out float totalPerimeter);

        AssertVector2(points[0], new Vector2(0f, -1f), 0.0001f, "cropped outline starts at the rear plane midpoint");
        AssertVector2(points[points.Length - 1], new Vector2(0f, -1f), 0.0001f, "cropped outline ends at the rear plane midpoint");
        Assert.That(FindPoint(points, new Vector2(0f, 3f), 0.0001f), Is.GreaterThanOrEqualTo(0), "front center survives cropping");

        int frontIndex = FindPoint(points, new Vector2(0f, 3f), 0.0001f);
        Assert.That(arcLengths[frontIndex], Is.EqualTo(0f).Within(0.0001f), "front center stays at s = 0");
        Assert.That(arcLengths[0], Is.EqualTo(-totalPerimeter * 0.5f).Within(0.0001f));
        Assert.That(arcLengths[arcLengths.Length - 1], Is.EqualTo(totalPerimeter * 0.5f).Within(0.0001f));
        Assert.That(points[1].x, Is.LessThan(0f), "the first step leaves the seam towards the left");
        Assert.That(points[points.Length - 2].x, Is.GreaterThan(0f), "the last step arrives from the right");
        Assert.That(points[1].y, Is.EqualTo(-1f).Within(0.0001f), "the first step follows the rear plane");
        Assert.That(points[points.Length - 2].y, Is.EqualTo(-1f).Within(0.0001f));
        AssertMonotonic(arcLengths);

        foreach (Vector2 point in points)
            Assert.That(point.y, Is.GreaterThanOrEqualTo(-1f - 0.0001f), "no vertex may cross the rear plane");
    }

    [Test]
    public void CroppedRearOutlineRejectsPlaneRemovingTheWall()
    {
        object enclosure = CreateEnclosure(3f, new Vector3(0f, 0f, 4f), 0f);
        MethodInfo method = GetGridMethod("BuildPerimeterOutline");
        object[] arguments = [enclosure, null!, null!, 0f];
        TargetInvocationException? exception = Assert.Throws<TargetInvocationException>(
            () => method.Invoke(null, arguments));
        Assert.That(exception!.InnerException, Is.TypeOf<InvalidOperationException>());
    }

    [Test]
    public void HorizontalSpacingSnapsToEvenIntegerCellCount()
    {
        MethodInfo method = GetGridMethod("EvaluateHorizontalSpacing");
        for (float perimeter = 6f; perimeter < 40f; perimeter += 1.37f)
        {
            float spacing = (float)method.Invoke(null, [perimeter, 0.075f])!;
            float cells = perimeter / spacing;
            Assert.That(cells, Is.EqualTo(Mathf.Round(cells)).Within(0.001f), $"perimeter {perimeter:F2} must split into a whole cell count");
            Assert.That(Mathf.RoundToInt(cells) % 2, Is.EqualTo(0), "the rounded cell count is an even integer");
            Assert.That(spacing, Is.EqualTo(0.075f).Within(0.0015f), $"spacing {spacing:F4} stays within 2% of 7.5 cm");
        }
    }

    [Test]
    public void DefaultFadeRadiusIsOnePointFourMeters()
    {
        FieldInfo field = GridType.GetField("DefaultFadeRadius", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new AssertionException("Missing DefaultFadeRadius constant");
        Assert.That((float)field.GetRawConstantValue()!, Is.EqualTo(1.4f), "the fade radius stays tight enough that home-position toys never light the walls");
    }

    [Test]
    public void TargetGridSpacingIs75Millimeters()
    {
        FieldInfo field = GridType.GetField("TargetGridSpacing", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new AssertionException("Missing TargetGridSpacing constant");
        Assert.That((float)field.GetRawConstantValue()!, Is.EqualTo(0.075f), "grid lines render 50% sparser than the original 5 cm spacing");
    }

    [Test]
    public void ProximityFadesFromInnerRadiusToFadeRadius()
    {
        MethodInfo method = GetGridMethod("EvaluateProximity");
        float Proximity(float distance) => (float)method.Invoke(null, [distance, 0.275f, 1.4f, 3f])!;

        Assert.That(Proximity(0f), Is.EqualTo(1f));
        Assert.That(Proximity(0.275f), Is.EqualTo(1f));
        Assert.That(Proximity(1f), Is.GreaterThan(0f), "proximity reaches well past one meter with the 1.4 m fade");
        Assert.That(Proximity(1.4f), Is.EqualTo(0f).Within(0.0001f));
        Assert.That(Proximity(2f), Is.EqualTo(0f).Within(0.0001f));

        float previous = 1f;
        for (float distance = 0.3f; distance < 1.4f; distance += 0.05f)
        {
            float value = Proximity(distance);
            Assert.That(value, Is.LessThan(previous), $"proximity strictly decreases at {distance:F2} m");
            Assert.That(value, Is.GreaterThan(0f));
            previous = value;
        }
    }

    [Test]
    public void WallGapMeasuresSurfaceDistanceToCylinderWall()
    {
        object enclosure = CreateEnclosure(3f, new Vector3(0f, 0f, -3f), 0f);
        MethodInfo method = GetGridMethod("EvaluateWallGap");

        float resting = (float)method.Invoke(null, [enclosure, new Vector3(0f, 0.275f, 3f - 0.275f), 0.275f])!;
        Assert.That(resting, Is.EqualTo(0f).Within(0.0001f), "a toy resting against the front wall has zero gap");
        float centered = (float)method.Invoke(null, [enclosure, new Vector3(0f, 0.275f, 0f), 0.275f])!;
        Assert.That(centered, Is.EqualTo(3f - 0.275f).Within(0.0001f));
    }

    [Test]
    public void VisibilityRejectsZeroToysAndDistantToys()
    {
        object enclosure = CreateEnclosure(3f, new Vector3(0f, 0f, -3f), 0f);
        MethodInfo method = GetGridMethod("EvaluateVisibility");

        object[] empty = [enclosure, new Vector4[4], 0, 1.4f, 0f];
        Assert.That((bool)method.Invoke(null, empty)!, Is.False, "zero toys stay invisible");

        Vector4[] far = [new Vector4(0f, 1f, -10f, 0.275f)];
        object[] distant = [enclosure, far, 1, 1.4f, 0f];
        Assert.That((bool)method.Invoke(null, distant)!, Is.False, "a toy more than 1.4 m from every wall stays invisible");
    }

    [Test]
    public void VisibilityRejectsHomePositionToy()
    {
        object enclosure = CreateEnclosure(3f, new Vector3(0f, 0f, -3f), 0f);
        MethodInfo method = GetGridMethod("EvaluateVisibility");

        Vector4[] home = [new Vector4(-1f, 0.275f, 1f, 0.275f)];
        object[] arguments = [enclosure, home, 1, 1.4f, 0f];
        Assert.That((bool)method.Invoke(null, arguments)!, Is.False, "a toy resting at its home position about 1.6 m from the wall must never light the grid");
    }

    [Test]
    public void VisibilityBoundaryMatchesShaderCenterDistanceCutoff()
    {
        object enclosure = CreateEnclosure(3f, new Vector3(0f, 0f, -3f), 0f);
        MethodInfo method = GetGridMethod("EvaluateVisibility");

        bool Visible(float z)
        {
            Vector4[] toys = [new Vector4(0f, 0.275f, z, 0.275f)];
            object[] arguments = [enclosure, toys, 1, 1.4f, 0f];
            return (bool)method.Invoke(null, arguments)!;
        }

        // Center distance to the front wall is 3 - z; the shader reaches zero proximity at
        // exactly 1.4 meters, so the cull boundary must align with it.
        Assert.That(Visible(1.61f), Is.True, "center distance 1.39 m stays visible");
        Assert.That(Visible(1.60f), Is.False, "center distance exactly 1.4 m culls like the shader cutoff");
        Assert.That(Visible(1.59f), Is.False, "center distance 1.41 m culls");
    }

    [Test]
    public void VisibilityScalesWallHeightWithToyAltitude()
    {
        object enclosure = CreateEnclosure(3f, new Vector3(0f, 0f, -3f), 0f);
        MethodInfo method = GetGridMethod("EvaluateVisibility");

        Vector4[] low = [new Vector4(0f, 0.5f, 3f - 0.275f, 0.275f)];
        object[] lowArguments = [enclosure, low, 1, 1.4f, 0f];
        Assert.That((bool)method.Invoke(null, lowArguments)!, Is.True);
        float lowHeight = (float)lowArguments[4];
        Assert.That(lowHeight, Is.EqualTo(0.5f + 1.4f + 0.05f).Within(0.0001f));

        Vector4[] high = [new Vector4(0f, 2f, 3f - 0.275f, 0.275f)];
        object[] highArguments = [enclosure, high, 1, 1.4f, 0f];
        Assert.That((bool)method.Invoke(null, highArguments)!, Is.True);
        float highHeight = (float)highArguments[4];
        Assert.That(highHeight, Is.GreaterThan(lowHeight), "a higher toy raises the wall");

        Vector4[] inactive = [new Vector4(0f, 0f, 0f, -1f)];
        object[] inactiveArguments = [enclosure, inactive, 1, 1.4f, 0f];
        Assert.That((bool)method.Invoke(null, inactiveArguments)!, Is.False, "inactive slots never illuminate the wall");
    }

    [Test]
    public void MeshDataProducesUnitHeightStripWithInwardFacingTriangles()
    {
        object enclosure = CreateEnclosure(3f, new Vector3(0f, 0f, -5f), 2f);
        MethodInfo method = GetGridMethod("BuildMeshData");
        object[] arguments = [enclosure, null!, null!, null!, 0f];
        method.Invoke(null, arguments);
        Vector3[] vertices = (Vector3[])arguments[1];
        Vector2[] uvs = (Vector2[])arguments[2];
        int[] triangles = (int[])arguments[3];
        float horizontalSpacing = (float)arguments[4];

        int count = vertices.Length / 2;
        Assert.That(vertices.Length % 2, Is.EqualTo(0));
        for (int i = 0; i < count; i++)
        {
            Assert.That(vertices[i * 2].y, Is.EqualTo(0f), "lower ring at y = 0");
            Assert.That(vertices[(i * 2) + 1].y, Is.EqualTo(1f), "upper ring at y = 1");
            Assert.That(vertices[i * 2].x, Is.EqualTo(vertices[(i * 2) + 1].x).Within(0.0000001f));
            Assert.That(vertices[i * 2].z, Is.EqualTo(vertices[(i * 2) + 1].z).Within(0.0000001f));
            Assert.That(uvs[i * 2].y, Is.EqualTo(0f));
            Assert.That(uvs[(i * 2) + 1].y, Is.EqualTo(1f));
            Assert.That(uvs[i * 2].x, Is.EqualTo(uvs[(i * 2) + 1].x).Within(0.0000001f), "both rings share the perimeter arc length");
        }

        Assert.That(horizontalSpacing, Is.EqualTo(0.075f).Within(0.0015f));
        Assert.That(triangles.Length, Is.EqualTo((count - 1) * 6));
        for (int t = 0; t < triangles.Length; t += 3)
        {
            Vector3 v0 = vertices[triangles[t]];
            Vector3 v1 = vertices[triangles[t + 1]];
            Vector3 v2 = vertices[triangles[t + 2]];
            Vector3 normal = Vector3.Cross(v1 - v0, v2 - v0);
            Assert.That(normal.sqrMagnitude, Is.GreaterThan(0f), $"triangle {t / 3} must not be degenerate");
            Vector3 center = (v0 + v1 + v2) / 3f;
            Vector3 inward = new Vector3(-center.x, 0f, -center.z).normalized;
            Assert.That(Vector3.Dot(normal, inward), Is.GreaterThan(0f), $"triangle {t / 3} must face the enclosure interior");
        }
    }

    [Test]
    public void MeshDataNeverSpansTheRearCenterSeam()
    {
        object enclosure = CreateEnclosure(3f, new Vector3(0f, 0f, -5f), 2f);
        MethodInfo method = GetGridMethod("BuildMeshData");
        object[] arguments = [enclosure, null!, null!, null!, 0f];
        method.Invoke(null, arguments);
        Vector3[] vertices = (Vector3[])arguments[1];
        int[] triangles = (int[])arguments[3];

        int firstPair = 0;
        int lastPair = vertices.Length - 1;
        for (int t = 0; t < triangles.Length; t += 3)
        {
            int minimum = Mathf.Min(triangles[t], Mathf.Min(triangles[t + 1], triangles[t + 2]));
            int maximum = Mathf.Max(triangles[t], Mathf.Max(triangles[t + 1], triangles[t + 2]));
            bool touchesFirst = minimum <= firstPair + 1;
            bool touchesLast = maximum >= lastPair - 1;
            Assert.That(touchesFirst && touchesLast, Is.False, $"triangle {t / 3} spans the rear seam");
            Assert.That(maximum - minimum, Is.LessThanOrEqualTo(3), $"triangle {t / 3} only ever bridges adjacent outline vertices");
        }
    }

    [Test]
    public void MeshDataUvArcLengthMatchesSeamSpacingExactly()
    {
        object enclosure = CreateEnclosure(3f, new Vector3(0f, 0f, -5f), 2f);
        MethodInfo method = GetGridMethod("BuildMeshData");
        object[] arguments = [enclosure, null!, null!, null!, 0f];
        method.Invoke(null, arguments);
        Vector2[] uvs = (Vector2[])arguments[2];
        float horizontalSpacing = (float)arguments[4];

        float first = uvs[0].x;
        float last = uvs[uvs.Length - 2].x;
        Assert.That(first, Is.EqualTo(-last).Within(0.0001f), "the seam arc lengths mirror around the front center");
        float cells = last / horizontalSpacing;
        Assert.That(Mathf.Abs(cells - Mathf.Round(cells)), Is.LessThan(0.001f), "the rear seam lands exactly on a vertical grid line");
    }

    [Test]
    public void GpuResourcesExposeEnclosureGridShader()
    {
        PropertyInfo? property = ResourcesType.GetProperty("EnclosureGridShader", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Assert.That(property, Is.Not.Null, "FerrofluidGpuResources must expose EnclosureGridShader");
        Assert.That(property!.PropertyType.FullName, Is.EqualTo("UnityEngine.Shader"));
    }

    private static object CreateEnclosure(float radius, Vector3 rearPoint, float rearExtension)
    {
        ConstructorInfo constructor = EnclosureType.GetConstructor(
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null,
            [typeof(Vector3), typeof(float), typeof(Vector3), typeof(Vector3), typeof(float), typeof(float)],
            null)
            ?? throw new AssertionException("Missing six-argument enclosure constructor");
        return constructor.Invoke([Vector3.zero, radius, rearPoint, Vector3.forward, 0f, rearExtension]);
    }

    private static void BuildPerimeterOutline(object enclosure, out Vector2[] points, out float[] arcLengths, out float totalPerimeter)
    {
        object[] arguments = [enclosure, null!, null!, 0f];
        GetGridMethod("BuildPerimeterOutline").Invoke(null, arguments);
        points = (Vector2[])arguments[1];
        arcLengths = (float[])arguments[2];
        totalPerimeter = (float)arguments[3];
    }

    private static int FindPoint(Vector2[] points, Vector2 expected, float tolerance)
    {
        for (int i = 0; i < points.Length; i++)
        {
            if (Vector2.Distance(points[i], expected) <= tolerance)
                return i;
        }

        return -1;
    }

    private static void AssertMonotonic(float[] arcLengths)
    {
        for (int i = 1; i < arcLengths.Length; i++)
            Assert.That(arcLengths[i], Is.GreaterThan(arcLengths[i - 1]), $"arc length must increase at vertex {i}");
    }

    private static void AssertVector2(Vector2 actual, Vector2 expected, float tolerance, string message)
    {
        Assert.That(actual.x, Is.EqualTo(expected.x).Within(tolerance), message);
        Assert.That(actual.y, Is.EqualTo(expected.y).Within(tolerance), message);
    }

    private static MethodInfo GetGridMethod(string name)
        => GridType.GetMethod(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new AssertionException($"Missing grid method: {name}");

    private static Type GetPluginType(string typeName)
        => Assembly.Load("ChromaGLS").GetType(typeName, throwOnError: false)
            ?? throw new AssertionException($"Missing plugin type: {typeName}");
}
