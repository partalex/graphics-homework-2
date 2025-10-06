using System.Collections.Generic;
using UnityEngine;

public abstract class DensityGenerator : MonoBehaviour {

    private const int ThreadGroupSize = 8;
    public ComputeShader densityShader;

    protected List<ComputeBuffer> buffersToRelease;
    
    // Max buffer size in Unity is 2GB
    protected const long MaxBufferSize = 2L * 1024 * 1024 * 1024;

    void OnValidate() {
        // Only update the mesh in Play mode
        if (!Application.isPlaying) {
            return;
        }
        
        // Add a null check to prevent errors when a component references are missing
        Chunk chunk = FindAnyObjectByType<Chunk>();
        if (chunk != null && chunk.isActiveAndEnabled) {
            try {
                chunk.GenerateMesh();
            } catch (System.Exception e) {
                Debug.LogWarning("Error during mesh generation: " + e.Message);
            }
        }
    }

    public virtual ComputeBuffer Generate(ComputeBuffer pointsBuffer, int numPointsPerAxis, float boundsSize, Vector3 worldBounds, Vector3 centre, Vector3 offset, float spacing) {
        int numPoints = numPointsPerAxis * numPointsPerAxis * numPointsPerAxis;
        int numThreadsPerAxis = Mathf.CeilToInt(numPointsPerAxis / (float)ThreadGroupSize);
        
        // Check buffer size limits
        long requiredBufferSize = (long)numPoints * sizeof(float) * 4;
        if (requiredBufferSize > MaxBufferSize) {
            Debug.LogError($"Buffer size of {requiredBufferSize} bytes exceeds Unity's 2GB limit. Reduce resolution.");
            // Return the existing buffer without changes
            return pointsBuffer;
        }
        
        // Ensure we have a valid compute shader
        if (densityShader == null) {
            Debug.LogError("Density shader is null on " + gameObject.name);
            return pointsBuffer;
        }
        
        // Points buffer is populated inside shader with pos (xyz) + density (w).
        // Ensure we have a valid points buffer
        if (pointsBuffer == null) {
            pointsBuffer = new ComputeBuffer(numPoints, sizeof(float) * 4);
        }
        
        // Set shader parameters
        densityShader.SetBuffer(0, "points", pointsBuffer);
        densityShader.SetInt("numPointsPerAxis", numPointsPerAxis);
        densityShader.SetFloat("boundsSize", boundsSize);
        densityShader.SetVector("centre", new Vector4(centre.x, centre.y, centre.z));
        densityShader.SetVector("offset", new Vector4(offset.x, offset.y, offset.z));
        densityShader.SetFloat("spacing", spacing);
        densityShader.SetVector("worldSize", worldBounds);

        // Dispatch shader
        densityShader.Dispatch(0, numThreadsPerAxis, numThreadsPerAxis, numThreadsPerAxis);

        // Clean up any temporary buffers
        if (buffersToRelease != null) {
            foreach (var b in buffersToRelease) {
                if (b != null) {
                    b.Release();
                }
            }
        }

        // Return voxel data buffer so it can be used to generate mesh
        return pointsBuffer;
    }
}
