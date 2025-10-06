using System.Collections.Generic;
using UnityEngine;

public class NoiseDensity : DensityGenerator
{
    [Header("Noise Settings")] public int seed;
    [Range(1, 8)] public int octaves = 5;
    public float noiseScale = 1;
    [Range(0, 5)] public float noiseWeight = 1;
    [Range(1, 4)] public float lacunarity = 2;
    [Range(0, 1)] public float persistence = 0.5f;
    public float floorOffset = 0;
    public float weightMultiplier = 0.8f;
    public bool closeEdges = false;
    public float hardFloor = -5;
    public float hardFloorWeight = 0;

    private Vector3[] offsets;
    private ComputeBuffer offsetsBuffer;

    private void OnEnable()
    {
        CreateOffsets();
    }

    private void OnDisable()
    {
        ReleaseOffsetBuffer();
    }

    private void OnDestroy()
    {
        ReleaseOffsetBuffer();
    }

    private void ReleaseOffsetBuffer()
    {
        if (offsetsBuffer != null)
        {
            try
            {
                offsetsBuffer.Release();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"Error releasing offset buffer: {e.Message}");
            }
            finally
            {
                offsetsBuffer = null;
            }
        }
    }

    private void CreateOffsets()
    {
        try
        {
            ReleaseOffsetBuffer();

            Random.InitState(seed);
            offsets = new Vector3[octaves];

            for (int i = 0; i < octaves; i++)
            {
                float x = Random.Range(-100000, 100000);
                float y = Random.Range(-100000, 100000);
                float z = Random.Range(-100000, 100000);
                offsets[i] = new Vector3(x, y, z);
            }

            offsetsBuffer = new ComputeBuffer(octaves, sizeof(float) * 3);
            offsetsBuffer.SetData(offsets);
        }
        catch (System.Exception e)
        {
            Debug.LogError($"Error creating offsets: {e.Message}");
            offsetsBuffer = null;
        }
    }

    public override ComputeBuffer Generate(ComputeBuffer pointsBuffer, int numPointsPerAxis, float boundsSize,
        Vector3 worldBounds, Vector3 centre, Vector3 offset, float spacing)
    {
        if (densityShader == null)
        {
            Debug.LogError("Density shader is not assigned!");
            return pointsBuffer;
        }

        CreateOffsets();

        if (offsetsBuffer == null)
        {
            Debug.LogError("Failed to create offset buffer");
            return pointsBuffer;
        }

        if (buffersToRelease == null)
        {
            buffersToRelease = new List<ComputeBuffer>();
        }

        buffersToRelease.Add(offsetsBuffer);

        try
        {
            densityShader.SetBuffer(0, "offsets", offsetsBuffer);
            densityShader.SetInt("octaves", octaves);
            densityShader.SetFloat("lacunarity", lacunarity);
            densityShader.SetFloat("persistence", persistence);
            densityShader.SetFloat("noiseScale", noiseScale);
            densityShader.SetFloat("noiseWeight", noiseWeight);
            densityShader.SetFloat("floorOffset", floorOffset);
            densityShader.SetFloat("weightMultiplier", weightMultiplier);
            densityShader.SetBool("closeEdges", closeEdges);
            densityShader.SetFloat("hardFloor", hardFloor);
            densityShader.SetFloat("hardFloorWeight", hardFloorWeight);
        }
        catch (System.Exception e)
        {
            Debug.LogError($"Error setting shader parameters: {e.Message}");
            return pointsBuffer;
        }

        return base.Generate(pointsBuffer, numPointsPerAxis, boundsSize, worldBounds, centre, offset, spacing);
    }
}