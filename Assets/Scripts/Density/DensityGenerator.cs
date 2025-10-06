using System.Collections.Generic;
using UnityEngine;

public abstract class DensityGenerator : MonoBehaviour
{
    private const int ThreadGroupSize = 8;
    public ComputeShader densityShader;

    protected List<ComputeBuffer> buffersToRelease;

    protected const long MaxBufferSize = 2L * 1024 * 1024 * 1024;

    void OnValidate()
    {
        if (!Application.isPlaying)
            return;

        Chunk chunk = FindAnyObjectByType<Chunk>();
        if (chunk != null && chunk.isActiveAndEnabled)
        {
            try
            {
                chunk.GenerateMesh();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("Error during mesh generation: " + e.Message);
            }
        }
    }

    public virtual ComputeBuffer Generate(ComputeBuffer pointsBuffer, int numPointsPerAxis, float boundsSize,
        Vector3 worldBounds, Vector3 centre, Vector3 offset, float spacing)
    {
        int numPoints = numPointsPerAxis * numPointsPerAxis * numPointsPerAxis;
        int numThreadsPerAxis = Mathf.CeilToInt(numPointsPerAxis / (float)ThreadGroupSize);

        long requiredBufferSize = (long)numPoints * sizeof(float) * 4;
        if (requiredBufferSize > MaxBufferSize)
        {
            Debug.LogError($"Buffer size of {requiredBufferSize} bytes exceeds Unity's 2GB limit. Reduce resolution.");
            
            return pointsBuffer;
        }

        if (densityShader == null)
        {
            Debug.LogError("Density shader is null on " + gameObject.name);
            return pointsBuffer;
        }

        if (pointsBuffer == null)
        {
            pointsBuffer = new ComputeBuffer(numPoints, sizeof(float) * 4);
        }

        densityShader.SetBuffer(0, "points", pointsBuffer);
        densityShader.SetInt("numPointsPerAxis", numPointsPerAxis);
        densityShader.SetFloat("boundsSize", boundsSize);
        densityShader.SetVector("centre", new Vector4(centre.x, centre.y, centre.z));
        densityShader.SetVector("offset", new Vector4(offset.x, offset.y, offset.z));
        densityShader.SetFloat("spacing", spacing);
        densityShader.SetVector("worldSize", worldBounds);

        densityShader.Dispatch(0, numThreadsPerAxis, numThreadsPerAxis, numThreadsPerAxis);

        if (buffersToRelease != null)
        {
            foreach (var b in buffersToRelease)
            {
                if (b != null)
                {
                    b.Release();
                }
            }
        }

        return pointsBuffer;
    }
}