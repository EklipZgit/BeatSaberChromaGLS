#ifndef CHROMAGLS_FERROFLUID_NEIGHBOR_SLABS_INCLUDED
#define CHROMAGLS_FERROFLUID_NEIGHBOR_SLABS_INCLUDED
#define FERROFLUID_SLAB_COUNT 16
#define FERROFLUID_SLABS_PER_WORD (3 * FERROFLUID_SLAB_COUNT)
struct FerrofluidPrimitiveCandidateTile
{
    uint4 packedIds0;
    uint4 packedIds1;
    float2 bounds;
};
float _NeighborHalfKernelScale;
uint3 FerrofluidSlabIndex(float3 position)
{
    return min((uint3)(saturate(position + 0.5) * FERROFLUID_SLAB_COUNT), (uint)(FERROFLUID_SLAB_COUNT - 1));
}
void FerrofluidSlabRange(float4 site, out uint3 first, out uint3 last)
{
    // Half of the pair radius per site, conservatively inflated across FP and bin boundaries.
    float radius = _NeighborHalfKernelScale * max(site.w, 0.0001) + 0.00001;
    first = FerrofluidSlabIndex(site.xyz - radius);
    last = FerrofluidSlabIndex(site.xyz + radius);
}
#endif
