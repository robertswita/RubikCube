#include "Variables.glsl"

#define MASK_SET(m, idx)        ((m) |= (1u << (idx)))
#define MASK_TEST(m, idx)        (((m) & (1u << (idx))) != 0)
#define ARR_MASK_SET(a, idx)    MASK_SET((a)[(idx) >> 5u], (idx) & 31u)
#define ARR_MASK_TEST(a, idx)    MASK_TEST((a)[(idx) >> 5u], (idx) & 31u)
// 4-bit saturating counters, 8 per uint word. The caller guarantees the value stays <= 15 (no carry into the neighbour).
#define ARR4_SHIFT(i)    (((i) & 7u) << 2u)
#define ARR4_GET(a, i)   (((a)[(i) >> 3u] >> ARR4_SHIFT(i)) & 15u)
#define ARR4_INC(a, i)   ((a)[(i) >> 3u] += (1u << ARR4_SHIFT(i)))
// 2-bit saturating counters, 16 per uint word. The caller guarantees the value stays <= 3 (no carry into the neighbour).
#define ARR2_SHIFT(i)    (((i) & 15u) << 1u)
#define ARR2_GET(a, i)   (((a)[(i) >> 4u] >> ARR2_SHIFT(i)) & 3u)
#define ARR2_INC(a, i)   ((a)[(i) >> 4u] += (1u << ARR2_SHIFT(i)))

struct Specimen
{
    uint Fitness; // floatBitsToUint(fitness_float)
    uint MovesCount;
    uint Moves[GENES_COUNT];
    // DIAGNOSTIC (appended LAST so no existing offset shifts): the coherence piece-size histogram of the state at
    // the best step. 5 bits per bucket, bucket b = pieces with agreeAxes = b+1, i.e. of size 2^(N-1-b); counts
    // clamped at 31. 0 = not decomposed (no coherence / above the gateway). Host decodes it into "4+2" etc.
    //uint Structure;
    // The INTEGER structure value the coherence accept compares -- the metric's integer term (currently
    // 2*(P2+N*S)) at the best step. The host reads THIS instead of re-deriving it, so changing the metric
    // lives entirely in EvaluateMicro (one line) and never needs a matching edit on the C# side.
    //uint Ladder;
    //uint SeedLen;
};

struct Move
{
    uint Axis;
    uint Slice;
    uint Plane;
    uint Angle;
};

Move moveGet(uint code)
{
    uint angle = code & 3u;
    uint plane = (code >> 2u) & 31u;
    uint axis = (code >> 7u) & 7u;
    uint slice = code >> 10u;
    return Move(axis, slice, plane, angle);
}

uint moveSet(uint axis, uint slice, uint planeA1, uint planeA2, uint angle)
{
    uint plane = planeA2 * (planeA2 - 1u) / 2u + planeA1;
    return angle | (plane << 2u) | (axis << 7u) | (slice << 10u);
}

// Inverse move: keep axis/plane/slice, negate the angle in quarter-turns (1<->3, 2 and 0 stay).
// Matches TMove.GetRevCode. Shared by Init (commutator [S,R]) and SelCrossover (commutator [M,D]).
uint moveReversed(uint code)
{
    return (code & ~3u) | (4u - (code & 3u));
}

// 2. Central buffer registry
layout(std430, binding = 0) buffer PopulationBuffer { Specimen Population[]; };
layout(std430, binding = 1) buffer ChildrenBuffer { Specimen Children[]; }; // Crossover output (ping-pong with Population)
layout(std430, binding = 2) buffer ActiveTransformsBuffer { uint ActiveTransforms[]; };
layout(std430, binding = 3) buffer ActiveMovesBuffer { uint ActiveMoves[]; };
layout(std430, binding = 4) buffer SolvedPosBuffer { uint SolvedPos[]; };
layout(std430, binding = 5) buffer ActivePosBuffer { uint ActivePos[]; };
layout(std140, binding = 6) uniform PlanesBuffer { ivec2 Planes[PLANES_COUNT]; };
layout(std430, binding = 11) buffer DebugBuffer { uint Debug[]; };

// 3. Uniform location registry
layout(location = 0) uniform uint TimeSeed;
// Cluster sizes come from the host, not buffer .length(): a first cluster has an empty SolvedCubies
// buffer, and .length() on a zero-size SSBO is unreliable across drivers.
layout(location = 4) uniform uint countSolved;
//layout(location = 5) uniform uint countActive;
layout(location = 2) uniform uint u_Stage;
layout(location = 3) uniform uint u_PassModStage;
layout(location = 6) uniform uint numSeeds; // Init: number of specimens pre-seeded from SeedMoves
// Coherence LATCH THRESHOLD, reused as the endgame NORMALIZER base. A uniform (single source of truth =
// Gpu.Floor), so the host and the evaluator can never disagree. It no longer WALKS -- it is the fixed floor
// (FloorStart) that (a) the host uses to trip Coherent 0->1 and (b) the factor divides by, as FLOOR * N, to
// pin the scattered floor state to fitness 1.0.
//layout(location = 7) uniform uint FLOOR;
// Coherence LATCH (0/1). A uniform, not a #define, so the phase switch costs no shader rebuild: the host keeps it
// 0 through the count-peel descent and sets it to 1 once the active cluster's residual reaches the floor. When 0
// the evaluator is the bare per-cubie count; when 1 the endgame coherence discount applies (scrambled <= gateway).
//layout(location = 8) uniform uint COHERENT;

// Per-invocation counter (incremented each call to rand())
uint RngState = 0u;
uint RngInc = 0u;
bool RngInitialized = false;
uint hash32(uint x)
{
    x = ((x >> 16) ^ x) * 0x45d9f3bu;
    x = ((x >> 16) ^ x) * 0x45d9f3bu;
    x = (x >> 16) ^ x;
    return x;
}
// Return next 32-bit unsigned random
uint randNext(uint max)
{
    //RngStep++;
    //uint x = (gl_GlobalInvocationID.x ^ TimeSeed) + RngStep;
    //x = ((x >> 16) ^ x) * 0x45d9f3bu;
    //x = ((x >> 16) ^ x) * 0x45d9f3bu;
    //x = (x >> 16) ^ x;
    //return x % max;
    if (max <= 1u) return 0u;
    if (!RngInitialized)
    {
        RngState = hash32(gl_GlobalInvocationID.x + hash32(TimeSeed));
        RngInc = hash32(gl_GlobalInvocationID.x ^ 0x68bc21ebu) | 1u;     // per-thread odd step
        //RngState = hash32(gl_GlobalInvocationID.x ^ TimeSeed);
        RngInitialized = true;
    }
    RngState += RngInc;// 0x9e3779b9u;
    uint r = hash32(RngState);
    uint high, low;
    umulExtended(r, max, high, low);
    return high;
}

uint matGetRow(uint Q, uint rowIdx)
{
    return (Q >> (rowIdx * BITS_PER_ROW)) & BITS_PER_ROW_MASK;
}

void matSetRow(inout uint Q, uint rowIdx, uint row)
{
    uint shift = rowIdx * BITS_PER_ROW;
    Q &= ~(BITS_PER_ROW_MASK << shift);
    Q |= row << shift;
}

// SEMANTIC ORIENTATION ACCESSORS -- the interface the rest of the code uses. Only these and matRotate know
// the packed (col<<1)|sign encoding behind matGetRow. matGetElem = signed matrix element, axisInRow = permutation image.

// The axis currently sitting in row i (the permutation image) -- the one decode matGetElem cannot give in O(1).
//uint axisInRow(uint Q, uint i) { return matGetRow(Q, i) >> 1u; }
uint rowPermuteAxis(uint row)
{
    return row >> 1u;
}

bool rowPermutePlus(uint row)
{
    return (row & 1u) == 0u;
}

// Signed (i,j) entry of orientation Q: +1 / -1 if row i holds axis j (reflection bit 0 / 1), else 0. A signed
// permutation matrix has ONE non-zero per row, so this is 0 for all but one j. No +0/-0 collision: 0 means
// "no entry at (i,j)"; the +-1 is only returned once the column matches. matGetElem(Q,i,i) is the diagonal.
int matGetElem(uint Q, uint i, uint j)
{
    uint row = matGetRow(Q, i);
    if (rowPermuteAxis(row) != j)
        return 0;
    return rowPermutePlus(row) ? 1 : -1;
}

void matRotate(inout uint Q, uint axis1, uint axis2, uint angleStep)
{
		// Extract only the two rows we care about, which form the rotation plane
    uint rowM = matGetRow(Q, axis1); // Q_k[m, :]
    uint rowN = matGetRow(Q, axis2); // Q_k[n, :]
    // angleStep is the number of quarter-turns: 0 = identity (no rotation), 1/2/3 = 90/180/270.
    if (angleStep == 1)      // 90 degrees left
    {
        matSetRow(Q, axis1, rowN ^ 1u);
        matSetRow(Q, axis2, rowM);
    }
    else if (angleStep == 2) // 180 degrees
    {
        matSetRow(Q, axis1, rowM ^ 1u);
        matSetRow(Q, axis2, rowN ^ 1u);
    }
    else if (angleStep == 3) // 270 degrees (90 degrees right)
    {
        matSetRow(Q, axis1, rowN);
        matSetRow(Q, axis2, rowM ^ 1u);
    }
}

uint matMul(uint a, uint b)
{
    uint m = 0u;
    for (uint r = 0u; r < N; r++)
    {
        uint ra = matGetRow(a, r);                       // (col<<1)|sign
        matSetRow(m, r, matGetRow(b, ra >> 1u) ^ (ra & 1u));  // XOR conditionally flips the sign bit
    }
    return m;
}

float normalize(float c, uint maxC) { return c / (float(maxC) + 1.0); }

float cubieOrientError(uint Q)
{
    uint dist = Q;
    uint diags = 0u;
    for (uint k = 0u; k < N; k++)
    {
        uint row = matGetRow(dist, k);
        uint pos = rowPermuteAxis(row);
        pos += N - k; if (pos >= N) pos -= N;
        row = pos << 1u | row & 1u;
        matSetRow(dist, k, row);
        if (row != 0) diags++;
    }
    float e = normalize(float(dist), MAX_CUBIE_STATE);
    return normalize(float(diags) + e, N);
}

uint cubieHomeSliceIndex(uint cubieID, uint homeAxis)
{
    uint shift = homeAxis * BITSIZE;
    return (cubieID >> shift) & BITSIZE_MASK;
}

// Current slice index of a cubie along a given axis - the layer index a move on that axis addresses.
// Mirrors the currentLayer computation in TurnSingleCubie: the axis row picks a column, its home
// slice index along that column, flipped when the axis is reflected. Two cubies sharing this value on
// SOME axis lie in a common layer, so one turn of that layer moves them together.
uint cubieSliceIndex(uint cubieID, uint Q, uint axis)
{
    uint row = matGetRow(Q, axis);
    uint slice = cubieHomeSliceIndex(cubieID, rowPermuteAxis(row));
    return rowPermutePlus(row) ? slice : (SIZE - 1u) - slice;
}

uint cubieTurn(uint cubieID, uint cubieMatrix, Move move)
{
    uint slice = cubieSliceIndex(cubieID, cubieMatrix, move.Axis);
    if (slice == move.Slice)
    {
        uint axis1 = Planes[move.Plane].x;
        uint axis2 = Planes[move.Plane].y;
        matRotate(cubieMatrix, axis1, axis2, move.Angle);
    }
    return cubieMatrix;
}


