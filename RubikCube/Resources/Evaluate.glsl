#version 430
#include "Setup.glsl"

// 1 thread = 1 specimen. A block of 64 threads processes 64 specimens at once.
layout(local_size_x = 64) in;



void main()
{
    uint specimenID = gl_GlobalInvocationID.x;
    if (specimenID >= Population.length())
        return;
    uint solvedBroken[(GENES_COUNT + 7) / 8];
    for (int w = 0; w < solvedBroken.length(); w++)
        solvedBroken[w] = 0u;
    uint saturated = 0u;
    for (uint s = 0u; s < countSolved && saturated < GENES_COUNT; s++)
    {
        uint Q = IDENTITY;
        for (uint g = 0u; g < GENES_COUNT; g++)
        {
            Q = cubieTurn(SolvedPos[s], Q, moveGet(Population[specimenID].Moves[g]));
            if (Q == IDENTITY) continue;
            uint c = ARR4_GET(solvedBroken, g);
            if (c < BROKEN_CAP)
            {
                ARR4_INC(solvedBroken, g);
                if (++c == BROKEN_CAP) saturated++;
            }
        }
    }
    float bestFitness = float(BROKEN_CAP + 1u);
    uint lastGene = GENES_COUNT;
    for (uint g = 0u; g < GENES_COUNT; g++)
    {
        float broken = float(ARR4_GET(solvedBroken, g));
        if (broken < bestFitness)
        {
            bestFitness = broken + 1.0;
            lastGene = g;
        }
    }

    uint countActive = ActiveTransforms.length();
    uint bestScrambled = countActive + 1u;
    uint bestMovesCount = 0u;
    // CUBE IN REGISTERS: thread-private array mapped to ultra-fast ALU registers.
    // Cubies holds the shared read-only starting state; each thread copies it into its private
    // working array and mutates only that copy, so the single shared buffer is race-free. 
    uint local_active[MAX_ORBIT]; // ONLY the active cluster in registers (not the whole cube) -> cube-size-independent           
    for (uint i = 0; i < countActive; i++)
        local_active[i] = ActiveTransforms[i];
    bool isZeroOp = true;
    for (uint m = 0; m <= lastGene; m++)
    {
        bool isNoOp = true;
        Move move = moveGet(Population[specimenID].Moves[m]);
        uint scrambled = 0u;
        // CUBE ROTATION: the thread modifies only its own private registers 
        for (uint i = 0; i < countActive; i++)
        {
            local_active[i] = cubieTurn(ActivePos[i], local_active[i], move);
            if (local_active[i] != IDENTITY)
                scrambled++;
            if (isNoOp && local_active[i] != ActiveTransforms[i])
                isNoOp = false; // did this prefix move the active cluster?
        }
        isZeroOp = isZeroOp && isNoOp;
        if (isNoOp && !isZeroOp) continue;
        float broken = float(ARR4_GET(solvedBroken, m));
        if (broken >= bestFitness || scrambled > bestScrambled) continue;

        float errOrient = 0.0;
        float errSpread = 0.0;
        uint maxSpread = 2u * N;
        uint refSlices[N];
        for (uint i = 0u; i < countActive; i++)
        {
            if (local_active[i] == IDENTITY) continue;
            uint posI = ActivePos[i];
            if (errOrient == 0.0)
                for (int k = 0; k < N; k++)
                    refSlices[k] = cubieHomeSliceIndex(posI, k);
            else
                for (int k = 0; k < N; k++)
                {
                    uint slice = cubieHomeSliceIndex(posI, k);
                    uint refK = refSlices[k];
                    if (slice != refK)
                        errSpread += (slice == (SIZE - 1u) - refK) ? 1.0 : 2.0;
                }
            errOrient += cubieOrientError(local_active[i]);
        }
        if (scrambled == 1u)
        {
            scrambled = 2u; // to avoid mono-twist, single cubie is evaluated as 2 cubies with max spread
            errOrient *= 2.0;
            errSpread = float(maxSpread);
        }
        errSpread = normalize(errSpread, maxSpread);
        float avgErr = normalize(0.5 * (errOrient + errSpread), scrambled); // tightly < 1.0
        float fitness = normalize(float(scrambled) + avgErr, countActive);
        fitness += float(broken);
        if (fitness < bestFitness)
        {
            bestFitness = fitness;
            bestMovesCount = m + 1u;
            bestScrambled = scrambled;
        }
    }
    Population[specimenID].Fitness = floatBitsToUint(bestFitness);
    Population[specimenID].MovesCount = bestMovesCount;
}
