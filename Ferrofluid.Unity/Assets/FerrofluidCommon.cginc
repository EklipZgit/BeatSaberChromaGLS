#ifndef CHROMAGLS_FERROFLUID_COMMON_INCLUDED
#define CHROMAGLS_FERROFLUID_COMMON_INCLUDED

// frac wraps negative offsets correctly. fmod would leave negative remainders.
float2 WrapFerrofluidDelta(float2 delta)
{
    return frac((delta + 1.0) * 0.5) * 2.0 - 1.0;
}

int _ParticleTextureSize;

float2 FerrofluidParticleUv(int index)
{
    uint textureSize = (uint)_ParticleTextureSize;
    uint particleIndex = (uint)index;
    uint y = particleIndex / textureSize;
    uint x = particleIndex - (y * textureSize);
    return (float2(x, y) + 0.5) / _ParticleTextureSize;
}

int FerrofluidParticleId(float2 uv)
{
    int2 pixel = min((int2)floor(saturate(uv) * _ParticleTextureSize), _ParticleTextureSize - 1);
    return pixel.x + (pixel.y * _ParticleTextureSize);
}

// Inigo Quilez's almost-identity curve rounds only the cone tip.
float FerrofluidAlmostIdentity(float x, float m, float n)
{
    if (x > m)
    {
        return x;
    }

    float a = (2.0 * n) - m;
    float b = (2.0 * m) - (3.0 * n);
    float t = x / m;
    return ((a * t) + b) * t * t + n;
}

float3 FerrofluidPrimitiveSphereDirection(float2 uv, float2 yawCosSin)
{
    // Clamp rather than wrap: primitive UV edges meet at mirrored coordinates, not opposite edges.
    float2 p = saturate(uv) * 2.0 - 1.0;
    float3 direction = float3(p.x, 1.0 - abs(p.x) - abs(p.y), p.y);
    float fold = saturate(-direction.y);
    direction.xz += direction.xz >= 0.0 ? -fold : fold;
    float3 normalized = normalize(direction);
    return float3(
        (normalized.x * yawCosSin.x) + (normalized.z * yawCosSin.y),
        normalized.y,
        (normalized.z * yawCosSin.x) - (normalized.x * yawCosSin.y));
}

float3 FerrofluidProjectPrimitive(float3 direction, float shapeMode, float roundness)
{
    if (shapeMode > 1.5)
        return normalize(direction) * 0.5;

    // The cube is a superellipsoid. Radial scaling puts the point on its implicit surface.
    // See Barr, Superquadrics and Angle-Preserving Transformations.
    // https://authors.library.caltech.edu/records/rtr62-f2882
    float exponent = lerp(8.0, 2.0, saturate(roundness));
    float3 poweredDirection = pow(abs(direction), exponent);
    float radialNorm = pow(
        poweredDirection.x + poweredDirection.y + poweredDirection.z,
        1.0 / exponent);
    return (direction / max(radialNorm, 0.000001)) * 0.5;
}

float3 FerrofluidPrimitiveBasePosition(float2 uv, float shapeMode, float roundness, float2 yawCosSin)
{
    float3 direction = FerrofluidPrimitiveSphereDirection(uv, yawCosSin);
    return shapeMode > 1.5 ? direction * 0.5 : FerrofluidProjectPrimitive(direction, shapeMode, roundness);
}

float2 FerrofluidPrimitiveSurfaceUv(float3 world, float2 yawCosSin)
{
    float3 direction = float3(
        (world.x * yawCosSin.x) - (world.z * yawCosSin.y),
        world.y,
        (world.x * yawCosSin.y) + (world.z * yawCosSin.x));
    float inverseL1 = 1.0 / max(abs(direction.x) + abs(direction.y) + abs(direction.z), 0.000001);
    float2 p = direction.xz * inverseL1;
    if (direction.y < 0.0)
    {
        p = (1.0 - abs(p.yx)) * (p >= 0.0 ? 1.0 : -1.0);
    }

    return (p * 0.5) + 0.5;
}

// Two overlapping Lambert azimuthal equal-area charts sample radial directions for both
// primitives. The extra border covers the full spline footprint throughout the equator blend.
// Snyder, Map Projections, section 24. https://pubs.usgs.gov/pp/1395/report.pdf#page=197
static const float FerrofluidSphereAtlasHalfSpan = 1.32;
static const float FerrofluidSphereAtlasOverlap = 0.08;

float3 FerrofluidSphereAtlasPosition(float2 atlasUv)
{
    float hemisphere = atlasUv.x < 0.5 ? 1.0 : -1.0;
    float2 p = (float2(frac(atlasUv.x * 2.0), atlasUv.y) * 2.0 - 1.0) * FerrofluidSphereAtlasHalfSpan;
    float radiusSquared = dot(p, p);
    float2 xz = p * sqrt(max(2.0 - radiusSquared, 0.0));
    return 0.5 * float3(xz.x, hemisphere * (1.0 - radiusSquared), xz.y);
}

float3 FerrofluidPrimitiveVelocityKick(float3 position, float3 linearKick, float3 angularKick)
{
    return linearKick + cross(angularKick, position);
}

#ifndef FERROFLUID_COMPUTE
float4 LoadFerrofluidTexel(sampler2D textureSampler, int index)
{
    return tex2Dlod(textureSampler, float4(FerrofluidParticleUv(index), 0.0, 0.0));
}
#endif

// Analytic octahedral chart frame shared by the simulation and surface passes: position,
// surface normal, and the Jacobian columns that map chart velocity to physical tangent
// velocity (and back through the Gram inverse in the simulation shader).
void FerrofluidPrimitiveFrame(
    float2 chart,
    float shapeMode,
    float roundness,
    float2 yawCosSin,
    out float3 position,
    out float3 normal,
    out float3 jx,
    out float3 jy)
{
    float2 p = saturate((chart * 0.5) + 0.5) * 2.0 - 1.0;
    float sx = p.x >= 0.0 ? 1.0 : -1.0;
    float sy = p.y >= 0.0 ? 1.0 : -1.0;
    float ax = abs(p.x);
    float ay = abs(p.y);
    float3 q;
    float3 qx;
    float3 qy;
    if (1.0 - ax - ay >= 0.0)
    {
        q = float3(p.x, 1.0 - ax - ay, p.y);
        qx = float3(1.0, -sx, 0.0);
        qy = float3(0.0, -sy, 1.0);
    }
    else
    {
        q = float3((1.0 - ay) * sx, 1.0 - ax - ay, (1.0 - ax) * sy);
        qx = float3(0.0, -sx, -sx * sy);
        qy = float3(-sx * sy, -sy, 0.0);
    }

    q = float3((q.x * yawCosSin.x) + (q.z * yawCosSin.y), q.y, (q.z * yawCosSin.x) - (q.x * yawCosSin.y));
    qx = float3((qx.x * yawCosSin.x) + (qx.z * yawCosSin.y), qx.y, (qx.z * yawCosSin.x) - (qx.x * yawCosSin.y));
    qy = float3((qy.x * yawCosSin.x) + (qy.z * yawCosSin.y), qy.y, (qy.z * yawCosSin.x) - (qy.x * yawCosSin.y));
    position = FerrofluidPrimitiveBasePosition((chart * 0.5) + 0.5, shapeMode, roundness, yawCosSin);
    normal = shapeMode > 1.5
        ? normalize(position)
        : normalize(sign(position) * pow(abs(position), lerp(8.0, 2.0, saturate(roundness)) - 1.0));
    float scale = dot(position, q) / max(dot(q, q), 0.000001);
    float normalQ = max(dot(normal, q), 0.000001);
    jx = scale * (qx - (q * (dot(normal, qx) / normalQ)));
    jy = scale * (qy - (q * (dot(normal, qy) / normalQ)));
}

// Subtract the normal acceleration required by relative surface flow to find the outward load.
// On a sphere, world-stationary fluid moves opposite the body's surface velocity, so its
// curvature term cancels the rotating-frame terms instead of inventing a normal force.
float FerrofluidPrimitiveNormalInertialAcceleration(
    float3 position,
    float3 normal,
    float3 relativeVelocity,
    float3 linearAcceleration,
    float3 angularVelocity,
    float3 angularAcceleration,
    float shapeMode,
    float roundness)
{
    // Neil's Classical Mechanics notes derive the rotating-frame acceleration terms.
    // https://etneil.github.io/class_mech_notes/part2/non_inertial.html
    float3 a = -linearAcceleration
        - cross(angularAcceleration, position)
        - cross(angularVelocity, cross(angularVelocity, position))
        - (2.0 * cross(angularVelocity, relativeVelocity));

    float p = shapeMode > 1.5 ? 2.0 : lerp(8.0, 2.0, saturate(roundness));
    float curvature;
    if (p <= 2.0)
    {
        // The sphere and fully rounded cube use speed squared divided by radius.
        curvature = dot(relativeVelocity, relativeVelocity) / length(position);
    }
    else
    {
        // The implicit surface's gradient gives its curvature along the relative flow.
        float3 gradient = pow(abs(position), p - 1.0);
        curvature = (p - 1.0)
            * dot(pow(abs(position), p - 2.0), relativeVelocity * relativeVelocity)
            / length(gradient);
    }

    return dot(a, normal) + curvature;
}

float FerrofluidSolveProgressiveSpring(float load, float linearCoefficient, float nonlinear, bool quadraticExtension)
{
    if (load <= 0.0)
        return load / linearCoefficient;

    if (quadraticExtension)
        return (2.0 * load) / (linearCoefficient + sqrt((linearCoefficient * linearCoefficient) + (4.0 * nonlinear * load)));

    // A*x + B*x^3 = C is monotone for positive C.
    float next = min(load / linearCoefficient, pow(load / nonlinear, 1.0 / 3.0));
    [unroll]
    for (int iteration = 0; iteration < 4; iteration++)
    {
        next -= ((linearCoefficient * next) + (nonlinear * next * next * next) - load)
            / (linearCoefficient + (3.0 * nonlinear * next * next));
    }

    return next;
}

// Progressive inertial material: compression is softer than extension, which stiffens without
// clipping height differences (cube 200k*x^2 for a visible spin gradient, sphere 400k*x^3
// calibration). Keep outward recovery from compression viscous even under curvature loads, but
// let inward impacts act quickly. The step is implicit because the stiff nonlinear term needs
// stable handling at high spin without extra substeps.
// For the implicit spring-damper step, see Catto, Soft Constraints.
// https://box2d.org/files/ErinCatto_SoftConstraints_GDC2011.pdf
// Returns the next inertial offset and its velocity in spring units.
float2 FerrofluidPrimitiveInertialSpringStep(
    float offset,
    float velocity,
    float normalLoad,
    float heightPerSpringUnit,
    float springStrength,
    float springDamping,
    float deltaTimeMilliseconds,
    bool quadraticExtension)
{
    float deltaTime = deltaTimeMilliseconds * 0.001;
    float external = 0.5 * normalLoad / max(heightPerSpringUnit, 0.000001);
    float positive = max(offset, 0.0);
    float oldLinear = (offset < 0.0 ? 2.0 : 20.0) * springStrength;
    float restoring = (oldLinear * offset)
        + ((quadraticExtension ? 200.0 : 400.0) * springStrength
            * positive * positive * (quadraticExtension ? 1.0 : positive));
    float slope = oldLinear + (quadraticExtension
        ? 400.0 * springStrength * positive
        : 1200.0 * springStrength * positive * positive);
    float damping = springDamping;
    if ((offset * (external - restoring) < 0.0) && ((offset < 0.0) || (external >= 0.0)))
        damping *= 1.0 + (0.05 * slope);
    float constant = ((1.0 + (damping * deltaTime)) * offset)
        + (velocity * deltaTime)
        + (external * deltaTime * deltaTime);
    float linearCoefficient = 1.0 + (damping * deltaTime)
        + ((constant <= 0.0 ? 2.0 : 20.0) * springStrength * deltaTime * deltaTime);
    float nonlinear = (quadraticExtension ? 200.0 : 400.0) * springStrength * deltaTime * deltaTime;
    float next = FerrofluidSolveProgressiveSpring(constant, linearCoefficient, nonlinear, quadraticExtension);
    return float2(next, (next - offset) / deltaTime);
}

// Exact critically-damped barrier step for the nonlinear home spring (extraElasticity > 0).
// Separates average step-transport velocity (stepVelocity) from end-of-step velocity
// (postVelocity) using the cancellation-free phi2(tau) form (no division by extraElasticity)
// so sites crossing the soft-range boundary never suffer float32 cancellation warps.
void FerrofluidIntegrateBarrierSpring(
    float3 initialVelocity,
    float3 externalAcceleration,
    float3 homePull,
    float extraElasticity,
    float deltaTime,
    out float3 stepVelocity,
    out float3 postVelocity)
{
    if (extraElasticity <= 0.0)
    {
        stepVelocity = initialVelocity + (externalAcceleration * deltaTime);
        postVelocity = stepVelocity;
        return;
    }

    float omega = sqrt(extraElasticity);
    float tau = omega * deltaTime;
    float decay = exp(-tau);
    float phi2 = tau < 0.05
        ? (0.5 + (tau * ((-1.0 / 3.0) + (tau * (0.125 - (tau * (1.0 / 30.0)))))))
        : ((1.0 - (decay * (1.0 + tau))) / (tau * tau));
    stepVelocity = ((phi2 * extraElasticity * deltaTime) * homePull)
        + (phi2 * (externalAcceleration * deltaTime))
        + (decay * initialVelocity);
    postVelocity = ((decay * (1.0 - tau)) * initialVelocity)
        + ((decay * extraElasticity * deltaTime) * homePull)
        + ((decay * deltaTime) * externalAcceleration);
}

#endif
